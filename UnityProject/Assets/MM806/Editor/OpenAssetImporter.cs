// MM806 > 5. Download Open Assets (CC0): fetches CC0-licensed assets on this Mac and imports them.
//   Kenney Furniture Kit + Particle Pack (kenney.nl, CC0) and ambientCG 1K PBR textures (ambientcg.com, CC0).
// Raw zips go to <repo>/_downloads (git-ignored); the files the project uses are copied under
// Assets/ThirdParty/ with their licence files, and Assets/ThirdParty/LICENSES.md lists every source.
// Then builds Resources/MM806_AssetCatalog.asset, which HouseBuilder uses when present
// (primitives remain the fallback, so the project still runs without the download).
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using MM806.Runtime;
using UnityEditor;
using UnityEngine;

namespace MM806.EditorTools
{
    public static class OpenAssetImporter
    {
        static readonly string[] KenneyPacks = { "furniture-kit", "particle-pack" };
        // ambientCG id -> purpose (2K JPG: colour, normal, roughness, ambient occlusion)
        static readonly Dictionary<string, string> Textures = new Dictionary<string, string>
        {
            { "WoodFloor041", "wood floor" }, { "Tiles101", "kitchen and bathroom tiles" }, { "PaintedPlaster017", "interior walls" },
            { "Bricks076C", "brick (neighbour house, chimney)" }, { "Grass004", "lawn" }, { "Asphalt025C", "street and driveway" },
            { "PavingStones092", "paths" }, { "Fabric026", "sofa and bed fabric" },
            { "Wood049", "door leaves" }, { "PaintedWood005", "skirting, door and window frames, cabinets" },
            { "Marble012", "kitchen counter top" }, { "Carpet016", "rugs" }, { "WoodSiding008", "exterior siding" },
            { "RoofingTiles013A", "roof" }, { "Concrete034", "sidewalk, porch, curb" },
        };
        const string Res = "2K";

        // Unity Labs VFX image sequences (CC0, https://unity.com/blog/engine-platform/free-vfx-image-sequences-flipbooks)
        static readonly string[] Flipbooks = { "Flame02", "WispySmoke01" };
        const string HdriId = "street_lamp";   // Poly Haven HDRI (CC0): suburban street at night

        static string Repo { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")); } }
        static string DownloadDir { get { return Path.Combine(Repo, "_downloads"); } }
        const string ThirdParty = "Assets/ThirdParty";

        [MenuItem("MM806/5. Download Open Assets (CC0)", priority = 5)]
        public static void DownloadAndImport()
        {
            var log = new StringBuilder();
            try
            {
                Directory.CreateDirectory(DownloadDir);
                var jobs = new List<KeyValuePair<string, string>>();   // (zip file name, url or kenney:<pack>)
                foreach (var k in KenneyPacks) jobs.Add(new KeyValuePair<string, string>("kenney_" + k + ".zip", "kenney:" + k));
                foreach (var t in Textures.Keys) jobs.Add(new KeyValuePair<string, string>(t + "_" + Res + "-JPG.zip", "https://ambientcg.com/get?file=" + t + "_" + Res + "-JPG.zip"));
                foreach (var f in Flipbooks) jobs.Add(new KeyValuePair<string, string>("unitylabs_" + f + ".zip", "https://unity3d.com/files/labs/downloads/vfx/assets01/" + f + "/" + f + "-flipbooks.zip"));
                jobs.Add(new KeyValuePair<string, string>(HdriId + "_1k.hdr", "https://dl.polyhaven.org/file/ph-assets/HDRIs/hdr/1k/" + HdriId + "_1k.hdr"));

                Task.Run(() => DownloadAll(jobs, log)).Wait();

                ExtractKenney("furniture-kit", "Kenney/FurnitureKit", e => e.Contains("FBX") && e.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase), log);
                ExtractKenney("particle-pack", "Kenney/ParticlePack", e => e.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && !e.Contains("Preview") && !e.Contains("Sample"), log);
                foreach (var t in Textures.Keys) ExtractTexture(t, log);
                foreach (var f in Flipbooks) ExtractFlipbook(f, log);
                CopyHdri(log);
                WriteLicenses();
                AssetDatabase.Refresh();
                BakeGlossMaps(log);
                AssetDatabase.Refresh();
                ConfigureImporters();
                AssetDatabase.Refresh();
                BuildCatalog(log);
            }
            catch (Exception ex)
            {
                log.AppendLine("ERROR " + ex);
                Debug.LogError("[MM806] asset import failed: " + ex);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
                Directory.CreateDirectory(Path.Combine(Repo, "data"));
                File.WriteAllText(Path.Combine(Repo, "data", "asset_import_report.txt"), log.ToString());
                Debug.Log("[MM806] asset import report written to data/asset_import_report.txt");
            }
        }

        static string Hex(string s) { return string.Concat(Encoding.ASCII.GetBytes(s).Select(b => b.ToString("x2"))); }

        // ambientCG publishes direct download links for scripted use. Kenney packs are downloaded by a person
        // in a browser (the site refuses scripted downloads); put kenney_furniture-kit.zip and
        // kenney_particle-pack.zip into <repo>/_downloads and run this menu again.
        static void DownloadAll(List<KeyValuePair<string, string>> jobs, StringBuilder log)
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("MM806-course-project/1.0 (University of Alberta student project)");
                foreach (var j in jobs)
                {
                    var dst = Path.Combine(DownloadDir, j.Key);
                    if (File.Exists(dst) && new FileInfo(dst).Length > 1000) { log.AppendLine("cached " + j.Key); continue; }
                    if (j.Value.StartsWith("kenney:")) { log.AppendLine("MISSING " + j.Key + ": download it from https://kenney.nl/assets/" + j.Value.Substring(7) + " in a browser and place it in _downloads/"); continue; }
                    try
                    {
                        File.WriteAllBytes(dst, http.GetByteArrayAsync(j.Value).Result);
                        log.AppendLine("downloaded " + j.Key + " (" + new FileInfo(dst).Length / 1024 + " KB) from " + j.Value);
                    }
                    catch (Exception ex)
                    {
                        log.AppendLine("FAILED " + j.Key + ": " + (ex.InnerException ?? ex).Message);
                    }
                }
            }
        }

        static void ExtractKenney(string pack, string target, Func<string, bool> want, StringBuilder log)
        {
            var dir = Path.Combine(Application.dataPath, "ThirdParty", target);
            Directory.CreateDirectory(dir);
            var zipPath = Path.Combine(DownloadDir, "kenney_" + pack + ".zip");
            if (!File.Exists(zipPath)) { log.AppendLine("skip kenney " + pack + " (zip not in _downloads)"); return; }
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                int n = 0;
                foreach (var e in zip.Entries)
                {
                    if (e.Length == 0) continue;
                    var name = e.FullName.Replace('\\', '/');
                    bool lic = Path.GetFileName(name).StartsWith("License", StringComparison.OrdinalIgnoreCase);
                    if (!lic && !want(name)) continue;
                    var outPath = Path.Combine(dir, Path.GetFileName(name));
                    e.ExtractToFile(outPath, true);
                    if (!lic) n++;
                }
                log.AppendLine("kenney " + pack + ": " + n + " files -> " + target);
                foreach (var f in Directory.GetFiles(dir).Where(f => !f.EndsWith(".meta")).Select(Path.GetFileName).OrderBy(f => f))
                    log.AppendLine("  " + f);
            }
        }

        static void ExtractTexture(string id, StringBuilder log)
        {
            var dir = Path.Combine(Application.dataPath, "ThirdParty", "ambientCG", id);
            Directory.CreateDirectory(dir);
            var zipPath = Path.Combine(DownloadDir, id + "_" + Res + "-JPG.zip");
            if (!File.Exists(zipPath)) { log.AppendLine("skip ambientCG " + id + " (not downloaded)"); return; }
            // the 1K files of the previous import are replaced by the 2K set
            foreach (var old in Directory.GetFiles(dir, "*_1K-JPG_*")) File.Delete(old);
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var e in zip.Entries)
                {
                    var n = e.Name;
                    if (n.EndsWith("_Color.jpg") || n.EndsWith("_NormalGL.jpg") || n.EndsWith("_Roughness.jpg") || n.EndsWith("_AmbientOcclusion.jpg"))
                        e.ExtractToFile(Path.Combine(dir, n), true);
                }
            }
            log.AppendLine("ambientCG " + id + " (" + Textures[id] + ")");
        }

        static void ExtractFlipbook(string id, StringBuilder log)
        {
            var zipPath = Path.Combine(DownloadDir, "unitylabs_" + id + ".zip");
            if (!File.Exists(zipPath)) { log.AppendLine("skip flipbook " + id); return; }
            var dir = Path.Combine(Application.dataPath, "ThirdParty", "UnityLabsVFX");
            Directory.CreateDirectory(dir);
            using (var zip = ZipFile.OpenRead(zipPath))
                foreach (var e in zip.Entries)
                    if (e.Name.EndsWith(".tga", StringComparison.OrdinalIgnoreCase)) { e.ExtractToFile(Path.Combine(dir, e.Name), true); log.AppendLine("flipbook " + e.Name); }
        }

        static void CopyHdri(StringBuilder log)
        {
            var src = Path.Combine(DownloadDir, HdriId + "_1k.hdr");
            if (!File.Exists(src)) { log.AppendLine("skip HDRI " + HdriId); return; }
            var dir = Path.Combine(Application.dataPath, "ThirdParty", "PolyHaven", "HDRI");
            Directory.CreateDirectory(dir);
            File.Copy(src, Path.Combine(dir, HdriId + "_1k.hdr"), true);
            log.AppendLine("HDRI " + HdriId + "_1k.hdr");
        }

        /// <summary>
        /// Standard shader reads smoothness from the alpha of its metallic map. ambientCG ships roughness, so each
        /// set gets a baked <id>_MetalGloss.png (R = 0 metallic, A = 1 - roughness).
        /// </summary>
        static void BakeGlossMaps(StringBuilder log)
        {
            foreach (var id in Textures.Keys)
            {
                var dir = Path.Combine(Application.dataPath, "ThirdParty", "ambientCG", id);
                var rough = Path.Combine(dir, id + "_" + Res + "-JPG_Roughness.jpg");
                var outPath = Path.Combine(dir, id + "_MetalGloss.png");
                if (!File.Exists(rough) || File.Exists(outPath)) continue;
                var t = new Texture2D(2, 2, TextureFormat.RGBA32, false, true);
                t.LoadImage(File.ReadAllBytes(rough));
                var px = t.GetPixels32();
                for (int i = 0; i < px.Length; i++) px[i] = new Color32(0, 0, 0, (byte)(255 - px[i].r));
                var o = new Texture2D(t.width, t.height, TextureFormat.RGBA32, false, true);
                o.SetPixels32(px);
                File.WriteAllBytes(outPath, o.EncodeToPNG());
                UnityEngine.Object.DestroyImmediate(t); UnityEngine.Object.DestroyImmediate(o);
                log.AppendLine("baked gloss map " + id);
            }
        }

        static void ApplyIosOverride(TextureImporter ti, int max)
        {
            var ios = ti.GetPlatformTextureSettings("iPhone");
            ios.overridden = true;
            ios.maxTextureSize = max;
            ios.format = TextureImporterFormat.ASTC_6x6;
            ti.SetPlatformTextureSettings(ios);
        }

        static void WriteLicenses()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Third-party assets (all CC0 1.0 Universal, public domain dedication)");
            sb.AppendLine();
            sb.AppendLine("Downloaded by `MM806 > 5. Download Open Assets (CC0)` on " + DateTime.Now.ToString("yyyy-MM-dd") + ".");
            sb.AppendLine("CC0 needs no attribution; the sources are listed so the report can credit them.");
            sb.AppendLine();
            sb.AppendLine("| asset | source | licence | used for |");
            sb.AppendLine("| --- | --- | --- | --- |");
            sb.AppendLine("| Furniture Kit (FBX models) | Kenney, https://kenney.nl/assets/furniture-kit | CC0 (see Kenney/FurnitureKit/License.txt) | furniture |");
            sb.AppendLine("| Particle Pack (PNG sprites) | Kenney, https://kenney.nl/assets/particle-pack | CC0 (see Kenney/ParticlePack/License.txt) | flame and smoke sprites |");
            foreach (var kv in Textures)
                sb.AppendLine("| " + kv.Key + " (2K JPG: colour, normal, roughness, AO) | ambientCG, https://ambientcg.com/view?id=" + kv.Key + " | CC0 | " + kv.Value + " |");
            foreach (var f in Flipbooks)
                sb.AppendLine("| " + f + " flipbook (TGA sheet) | Unity Labs VFX image sequences, https://unity.com/blog/engine-platform/free-vfx-image-sequences-flipbooks | CC0 | " + (f.StartsWith("Flame") ? "fire" : "smoke") + " particles |");
            sb.AppendLine("| " + HdriId + " HDRI (1K) | Poly Haven, https://polyhaven.com/a/" + HdriId + " | CC0 | night sky and ambient light |");
            sb.AppendLine("| Poly Haven models | https://polyhaven.com (list in PolyHaven/LICENSE.md) | CC0 | furniture, props, exterior |");
            sb.AppendLine();
            sb.AppendLine("Everything else in the project (house layout, alarm and fire sounds, shaders, code) is original work of the team.");
            File.WriteAllText(Path.Combine(Application.dataPath, "ThirdParty", "LICENSES.md"), sb.ToString());
        }

        static void ConfigureImporters()
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ThirdParty + "/ambientCG" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                bool normal = path.EndsWith("_NormalGL.jpg");
                bool linear = path.EndsWith("_MetalGloss.png") || path.EndsWith("_AmbientOcclusion.jpg") || path.EndsWith("_Roughness.jpg");
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = !normal && !linear;
                ti.maxTextureSize = 2048;
                ti.wrapMode = TextureWrapMode.Repeat;
                ti.anisoLevel = 4;
                ApplyIosOverride(ti, 2048);
                ti.SaveAndReimport();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ThirdParty + "/UnityLabsVFX" }))
            {
                var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
                if (ti == null) continue;
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 2048;
                ApplyIosOverride(ti, 2048);
                ti.SaveAndReimport();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Texture", new[] { ThirdParty + "/PolyHaven/HDRI" }))
            {
                var ti = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(guid)) as TextureImporter;
                if (ti == null) continue;
                ti.textureShape = TextureImporterShape.TextureCube;
                ti.generateCubemap = TextureImporterGenerateCubemap.AutoCubemap;
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { ThirdParty + "/Kenney/ParticlePack" }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                ti.textureType = TextureImporterType.Default;
                ti.alphaIsTransparency = true;
                ti.wrapMode = TextureWrapMode.Clamp;
                ti.maxTextureSize = 512;
                ti.SaveAndReimport();
            }
        }

        static Material TexturedMaterial(string id, float smoothness)
        {
            var dir = ThirdParty + "/ambientCG/" + id;
            var path = dir + "/M_" + id + ".mat";
            if (AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + id + "_" + Res + "-JPG_Color.jpg") == null) return null;
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(MaterialLibrary.FindFirst(MaterialLibrary.LitShaders));
                AssetDatabase.CreateAsset(m, path);
            }
            string stem = dir + "/" + id + "_" + Res + "-JPG_";
            var col = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + "Color.jpg");
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + "NormalGL.jpg");
            var ao = AssetDatabase.LoadAssetAtPath<Texture2D>(stem + "AmbientOcclusion.jpg");
            var gloss = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + id + "_MetalGloss.png");
            if (col == null) return null;
            m.mainTexture = col; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", col);
            if (nrm != null && m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            if (ao != null && m.HasProperty("_OcclusionMap")) { m.SetTexture("_OcclusionMap", ao); m.SetFloat("_OcclusionStrength", 0.8f); }
            if (gloss != null && m.HasProperty("_MetallicGlossMap"))
            {
                // smoothness = (1 - roughness) * scale; the scale keeps matte surfaces matte
                m.SetTexture("_MetallicGlossMap", gloss);
                m.EnableKeyword("_METALLICGLOSSMAP");
                m.SetFloat("_GlossMapScale", Mathf.Clamp01(smoothness * 2f + 0.2f));
                m.SetFloat("_SmoothnessTextureChannel", 0f);
            }
            else
            {
                m.DisableKeyword("_METALLICGLOSSMAP");
                if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
            }
            m.enableInstancing = true;
            EditorUtility.SetDirty(m);
            return m;
        }

        public static void BuildCatalog(StringBuilder log)
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "MM806", "Resources"));
            const string catPath = "Assets/MM806/Resources/MM806_AssetCatalog.asset";
            var cat = AssetDatabase.LoadAssetAtPath<AssetCatalog>(catPath);
            if (cat == null) { cat = ScriptableObject.CreateInstance<AssetCatalog>(); AssetDatabase.CreateAsset(cat, catPath); }

            cat.floorWood = TexturedMaterial("WoodFloor041", 0.25f);
            cat.floorTile = TexturedMaterial("Tiles101", 0.35f);
            cat.wallInterior = TexturedMaterial("PaintedPlaster017", 0.05f);
            cat.wallExterior = TexturedMaterial("Bricks076C", 0.05f);
            cat.grass = TexturedMaterial("Grass004", 0.0f);
            cat.asphalt = TexturedMaterial("Asphalt025C", 0.1f);
            cat.paving = TexturedMaterial("PavingStones092", 0.1f);
            cat.fabric = TexturedMaterial("Fabric026", 0.0f);
            cat.door = TexturedMaterial("Wood049", 0.3f);
            cat.paintedWood = TexturedMaterial("PaintedWood005", 0.3f);
            cat.counterStone = TexturedMaterial("Marble012", 0.6f);
            cat.carpet = TexturedMaterial("Carpet016", 0.0f);
            cat.siding = TexturedMaterial("WoodSiding008", 0.15f);
            cat.roof = TexturedMaterial("RoofingTiles013A", 0.15f);
            cat.concrete = TexturedMaterial("Concrete034", 0.1f);
            cat.flameSheet = AssetDatabase.LoadAssetAtPath<Texture2D>(ThirdParty + "/UnityLabsVFX/Flame02_16x4.tga");
            cat.smokeSheet = AssetDatabase.LoadAssetAtPath<Texture2D>(ThirdParty + "/UnityLabsVFX/WispySmoke01_8x8.tga");
            cat.skyHdri = AssetDatabase.LoadAssetAtPath<Cubemap>(ThirdParty + "/PolyHaven/HDRI/" + HdriId + "_1k.hdr");

            var models = new List<AssetCatalog.ModelEntry>();
            foreach (var folder in new[] { ThirdParty + "/Kenney/FurnitureKit", ThirdParty + "/PolyHaven" })
            {
                if (!AssetDatabase.IsValidFolder(folder)) continue;
                foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { folder }))
                {
                    var path = AssetDatabase.GUIDToAssetPath(guid);
                    var go = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                    if (go == null) continue;
                    var key = Path.GetFileNameWithoutExtension(path).Replace("_1k", "");
                    models.Add(new AssetCatalog.ModelEntry { key = key, prefab = go, material = PolyHavenImporter.MaterialFor(key), materials = PolyHavenImporter.MaterialsFor(key) });
                }
            }
            cat.models = models.OrderBy(m => m.key).ToArray();

            var sprites = AssetDatabase.FindAssets("t:Texture2D", new[] { ThirdParty + "/Kenney/ParticlePack" })
                .Select(AssetDatabase.GUIDToAssetPath).ToList();
            Texture2D Pick(params string[] names)
            {
                foreach (var n in names)
                {
                    var p = sprites.FirstOrDefault(s => Path.GetFileNameWithoutExtension(s).Equals(n, StringComparison.OrdinalIgnoreCase));
                    if (p != null) return AssetDatabase.LoadAssetAtPath<Texture2D>(p);
                }
                return null;
            }
            cat.flameSprite = Pick("fire_01", "flame_01", "fire_02", "flame_02");
            cat.flameSprite2 = Pick("fire_02", "flame_03", "flame_04");
            cat.smokeSprite = Pick("smoke_04", "smoke_01", "smoke_02", "smoke_07");
            EditorUtility.SetDirty(cat);
            AssetDatabase.SaveAssets();
            log.AppendLine("catalog: " + cat.models.Length + " models; sheets=" + (cat.flameSheet != null) + "/" + (cat.smokeSheet != null) + " hdri=" + (cat.skyHdri != null) + "; flame=" + (cat.flameSprite ? cat.flameSprite.name : "none")
                           + " smoke=" + (cat.smokeSprite ? cat.smokeSprite.name : "none"));
        }

        /// <summary>Batch: download/import open assets, then Poly Haven models, then exit.</summary>
        public static void BatchDownloadAll()
        {
            DownloadAndImport();
            PolyHavenImporter.Run();
            EditorApplication.Exit(0);
        }

        [MenuItem("MM806/6. Rebuild Asset Catalog", priority = 6)]
        public static void RebuildCatalogMenu()
        {
            var log = new StringBuilder();
            BuildCatalog(log);
            File.AppendAllText(Path.Combine(Repo, "data", "asset_import_report.txt"), log.ToString());
            Debug.Log("[MM806] " + log);
        }
    }
}
