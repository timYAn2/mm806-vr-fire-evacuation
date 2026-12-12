// MM806 > 7. Download Poly Haven Models (CC0): furniture and props from polyhaven.com through its public
// API (api.polyhaven.com, intended for scripted use; requests identify the project in the User-Agent).
// 1K FBX + textures go to Assets/ThirdParty/PolyHaven/<id>/, a material is built from each model's
// diffuse + OpenGL normal map, and the asset catalog is refreshed. HouseBuilder places them; primitives
// stay as the fallback when a model is missing.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using MM806.Runtime;
using UnityEditor;
using UnityEngine;

namespace MM806.EditorTools
{
    public static class PolyHavenImporter
    {
        public static readonly string[] Models =
        {
            "sofa_02", "coffee_table_round_01", "Television_01", "small_wooden_table_01", "wooden_bookshelf_worn",
            "ArmChair_01", "potted_plant_02", "electric_stove", "vintage_microwave", "dining_table", "dining_chair_02",
            "korean_fire_extinguisher_01", "vintage_day_bed", "ClassicNightstand_01", "drawer_cabinet", "fire_alarm",
            "fire_hydrant", "street_lamp_02", "planter_box_02",
            // v4: interior detail and the neighbourhood
            "sofa_03", "television_02", "modern_ceiling_lamp_01", "wall_clock", "hanging_picture_frame_01", "hanging_picture_frame_02",
            "fancy_picture_frame_01", "throw_pillows_01", "side_table_01", "potted_plant_04", "vintage_electric_kettle",
            "wooden_cutting_board", "steel_frame_shelves_01", "rubber_boots", "trashbag",
            "shrub_03", "planter_box_01", "outdoor_table_chair_set_01", "exterior_aircon_unit", "metal_trash_can", "security_light",
            "covered_car", "garden_hose_wall_mounted_01",
        };

        const string Root = "Assets/ThirdParty/PolyHaven";
        static string Repo { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")); } }

        [MenuItem("MM806/7. Download Poly Haven Models (CC0)", priority = 7)]
        public static void Run()
        {
            var log = new StringBuilder();
            try
            {
                Task.Run(() => DownloadAll(log)).Wait();
                AssetDatabase.Refresh();
                ConfigureAndBuildMaterials(log);
                WriteLicense();
                AssetDatabase.Refresh();
                OpenAssetImporter.BuildCatalog(log);
            }
            catch (Exception ex) { log.AppendLine("ERROR " + ex); Debug.LogError("[MM806] Poly Haven import failed: " + ex); }
            finally
            {
                File.WriteAllText(Path.Combine(Repo, "data", "polyhaven_import_report.txt"), log.ToString());
                Debug.Log("[MM806] Poly Haven report written to data/polyhaven_import_report.txt");
            }
        }

        static void DownloadAll(StringBuilder log)
        {
            using (var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) })
            {
                http.DefaultRequestHeaders.UserAgent.ParseAdd("MM806-course-project/1.0 (University of Alberta student project)");
                foreach (var id in Models)
                {
                    try
                    {
                        var dir = Path.Combine(Application.dataPath, "ThirdParty", "PolyHaven", id);
                        var fbxPath = Path.Combine(dir, id + "_1k.fbx");
                        var json = http.GetStringAsync("https://api.polyhaven.com/files/" + id).Result;
                        int fbx = json.IndexOf("\"fbx\":{", StringComparison.Ordinal);
                        int k1 = json.IndexOf("\"1k\":", fbx, StringComparison.Ordinal);
                        int end = json.Length;
                        foreach (var other in new[] { "\"2k\":", "\"4k\":", "\"8k\":" })
                        {
                            int o = json.IndexOf(other, k1 + 5, StringComparison.Ordinal);
                            if (o > 0 && o < end) end = o;
                        }
                        var block = json.Substring(k1, end - k1);
                        var fbxUrl = Regex.Match(block, "\"url\":\"([^\"]+\\.fbx)\"").Groups[1].Value;
                        if (string.IsNullOrEmpty(fbxUrl)) throw new Exception("no 1k fbx url");
                        Directory.CreateDirectory(dir);
                        if (!File.Exists(fbxPath)) File.WriteAllBytes(fbxPath, http.GetByteArrayAsync(fbxUrl).Result);
                        int files = 0;
                        // each include entry: "textures/<file>": { ..., "url": "...", ... } (key order varies)
                        foreach (Match m in Regex.Matches(block, "\"(textures/[^\"]+)\":\\{[^}]*?\"url\":\"([^\"]+)\""))
                        {
                            var rel = m.Groups[1].Value;
                            var dst = Path.Combine(dir, rel);
                            files++;
                            if (File.Exists(dst)) continue;
                            Directory.CreateDirectory(Path.GetDirectoryName(dst));
                            File.WriteAllBytes(dst, http.GetByteArrayAsync(m.Groups[2].Value).Result);
                        }
                        log.AppendLine("downloaded " + id + " (fbx + " + files + " textures)");
                    }
                    catch (Exception ex) { log.AppendLine("FAILED " + id + ": " + (ex.InnerException ?? ex).Message); }
                }
            }
        }

        static void ConfigureAndBuildMaterials(StringBuilder log)
        {
            foreach (var guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Root }))
            {
                var path = AssetDatabase.GUIDToAssetPath(guid);
                var ti = AssetImporter.GetAtPath(path) as TextureImporter;
                if (ti == null) continue;
                bool normal = path.Contains("_nor_gl_");
                if (ti.textureType == (normal ? TextureImporterType.NormalMap : TextureImporterType.Default) && ti.maxTextureSize == 1024
                    && ti.GetPlatformTextureSettings("iPhone").overridden) continue;
                var ios = ti.GetPlatformTextureSettings("iPhone");
                ios.overridden = true; ios.maxTextureSize = 1024; ios.format = TextureImporterFormat.ASTC_6x6;
                ti.SetPlatformTextureSettings(ios);
                ti.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                ti.sRGBTexture = !normal && !path.Contains("_arm_") && !path.Contains("_rough_");
                ti.maxTextureSize = 1024;
                ti.SaveAndReimport();
            }
            foreach (var id in Models)
            {
                var dir = Root + "/" + id;
                var diffs = AssetDatabase.FindAssets("t:Texture2D", new[] { dir }).Select(AssetDatabase.GUIDToAssetPath).Where(p => p.Contains("_diff_")).ToList();
                if (diffs.Count == 0) { log.AppendLine("no textures for " + id); continue; }
                foreach (var diff in diffs)
                {
                    var stem = Path.GetFileNameWithoutExtension(diff).Replace("_diff_1k", "");
                    var matPath = dir + "/M_" + stem + ".mat";
                    var m = AssetDatabase.LoadAssetAtPath<Material>(matPath);
                    if (m == null) { m = new Material(MaterialLibrary.FindFirst(MaterialLibrary.LitShaders)); AssetDatabase.CreateAsset(m, matPath); }
                    m.mainTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(diff);
                    var nor = AssetDatabase.LoadAssetAtPath<Texture2D>(diff.Replace("_diff_", "_nor_gl_"));
                    if (nor != null && m.HasProperty("_BumpMap")) { m.SetTexture("_BumpMap", nor); m.EnableKeyword("_NORMALMAP"); }
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.25f);
                    EditorUtility.SetDirty(m);
                }
                log.AppendLine(id + ": " + diffs.Count + " material(s)");
            }
            AssetDatabase.SaveAssets();
        }

        static void WriteLicense()
        {
            var sb = new StringBuilder();
            sb.AppendLine("# Poly Haven models (CC0 1.0)");
            sb.AppendLine();
            sb.AppendLine("Source: https://polyhaven.com (licence: https://polyhaven.com/license, CC0). Downloaded through api.polyhaven.com on " + DateTime.Now.ToString("yyyy-MM-dd") + ".");
            sb.AppendLine();
            foreach (var id in Models) sb.AppendLine("- " + id + " — https://polyhaven.com/a/" + id);
            File.WriteAllText(Path.Combine(Application.dataPath, "ThirdParty", "PolyHaven", "LICENSE.md"), sb.ToString());
        }

        public static Material[] MaterialsFor(string id)
        {
            return AssetDatabase.FindAssets("t:Material", new[] { Root + "/" + id }).Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => Path.GetFileName(p).StartsWith("M_")).Select(AssetDatabase.LoadAssetAtPath<Material>).ToArray();
        }

        /// <summary>Material built for a model (single-texture-set models only), else null.</summary>
        public static Material MaterialFor(string id)
        {
            var mats = AssetDatabase.FindAssets("t:Material", new[] { Root + "/" + id }).Select(AssetDatabase.GUIDToAssetPath).Where(p => Path.GetFileName(p).StartsWith("M_")).ToList();
            return mats.Count == 1 ? AssetDatabase.LoadAssetAtPath<Material>(mats[0]) : null;
        }
    }
}
