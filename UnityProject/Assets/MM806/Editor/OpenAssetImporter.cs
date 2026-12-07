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
        // ambientCG id -> purpose
        static readonly Dictionary<string, string> Textures = new Dictionary<string, string>
        {
            { "WoodFloor041", "wood floor" }, { "Tiles101", "kitchen and bathroom tiles" }, { "PaintedPlaster017", "interior walls" },
            { "Bricks076C", "exterior walls" }, { "Grass004", "lawn" }, { "Asphalt025C", "street" },
            { "PavingStones092", "paths" }, { "Fabric026", "sofa and bed fabric" },
        };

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
                foreach (var t in Textures.Keys) jobs.Add(new KeyValuePair<string, string>(t + "_1K-JPG.zip", "https://ambientcg.com/get?file=" + t + "_1K-JPG.zip"));

                Task.Run(() => DownloadAll(jobs, log)).Wait();

                ExtractKenney("furniture-kit", "Kenney/FurnitureKit", e => e.Contains("FBX") && e.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase), log);
                ExtractKenney("particle-pack", "Kenney/ParticlePack", e => e.EndsWith(".png", StringComparison.OrdinalIgnoreCase) && !e.Contains("Preview") && !e.Contains("Sample"), log);
                foreach (var t in Textures.Keys) ExtractTexture(t, log);
                WriteLicenses();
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
            var zipPath = Path.Combine(DownloadDir, id + "_1K-JPG.zip");
            if (!File.Exists(zipPath)) { log.AppendLine("skip ambientCG " + id + " (not downloaded)"); return; }
            using (var zip = ZipFile.OpenRead(zipPath))
            {
                foreach (var e in zip.Entries)
                {
                    var n = e.Name;
                    if (n.EndsWith("_Color.jpg") || n.EndsWith("_NormalGL.jpg"))
                        e.ExtractToFile(Path.Combine(dir, n), true);
                }
            }
            log.AppendLine("ambientCG " + id + " (" + Textures[id] + ")");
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
                sb.AppendLine("| " + kv.Key + " (1K JPG, colour + normal) | ambientCG, https://ambientcg.com/view?id=" + kv.Key + " | CC0 | " + kv.Value + " |");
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
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.maxTextureSize = 1024;
                ti.wrapMode = TextureWrapMode.Repeat;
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
            var m = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (m == null)
            {
                m = new Material(MaterialLibrary.FindFirst(MaterialLibrary.LitShaders));
                AssetDatabase.CreateAsset(m, path);
            }
            var col = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + id + "_1K-JPG_Color.jpg");
            var nrm = AssetDatabase.LoadAssetAtPath<Texture2D>(dir + "/" + id + "_1K-JPG_NormalGL.jpg");
            if (col != null) { m.mainTexture = col; if (m.HasProperty("_BaseMap")) m.SetTexture("_BaseMap", col); }
            if (nrm != null && m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", nrm); m.EnableKeyword("_NORMALMAP"); }
            if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", smoothness);
            if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smoothness);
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
            log.AppendLine("catalog: " + cat.models.Length + " models; flame=" + (cat.flameSprite ? cat.flameSprite.name : "none")
                           + " smoke=" + (cat.smokeSprite ? cat.smokeSprite.name : "none"));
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
