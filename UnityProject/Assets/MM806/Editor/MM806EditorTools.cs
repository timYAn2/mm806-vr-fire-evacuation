// Editor menu and batch-mode entry points.
//   MM806 > 1. Create Evacuation Scene      creates Assets/MM806/Scenes/Evacuation.unity + material assets
//   MM806 > 2. Run Fixture Sessions          runs the scripted sessions through the C# core -> ../data/sim_unity
//   MM806 > Open Session Log Folder          reveals Application.persistentDataPath/MM806_sessions
//   MM806 > Build > Android / iOS / macOS    player builds into ../Builds (git-ignored)
// Batch mode (Unity closed):
//   <Unity> -batchmode -nographics -quit -projectPath UnityProject -executeMethod MM806.EditorTools.MM806Menu.BatchSetupAndRunFixtures -logFile -
using System.Collections.Generic;
using System.IO;
using System.Linq;
using MM806.Core;
using MM806.Runtime;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace MM806.EditorTools
{
    [InitializeOnLoad]
    static class WalkthroughExit
    {
        static WalkthroughExit()
        {
            EditorApplication.playModeStateChanged += s =>
            {
                if (s != PlayModeStateChange.EnteredEditMode || !SessionState.GetBool("MM806_ExitNow", false)) return;
                SessionState.SetBool("MM806_ExitNow", false);
                EditorApplication.Exit(SessionState.GetBool("MM806_WalkthroughFailed", false) ? 1 : 0);
            };
        }
    }

    public static class MM806Menu
    {
        const string Root = "Assets/MM806";
        const string ScenePath = Root + "/Scenes/Evacuation.unity";
        const string MatDir = Root + "/Materials";

        static string RepoRoot { get { return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..")); } }

        [MenuItem("MM806/1. Create Evacuation Scene", priority = 1)]
        public static void CreateScene()
        {
            if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
            CreateSceneNoPrompt();   // result goes to the Console; no modal dialog (keeps automation unblocked)
        }

        public static void CreateSceneNoPrompt()
        {
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "MM806/Scenes"));
            Directory.CreateDirectory(Path.Combine(Application.dataPath, "MM806/Materials"));
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("MM806_Evacuation");
            var lib = go.AddComponent<MaterialLibrary>();
            lib.lit = Mat("M_Lit", MaterialLibrary.LitShaders);
            lib.unlit = Mat("M_Unlit", MaterialLibrary.UnlitShaders);
            lib.transparent = Mat("M_Transparent", MaterialLibrary.TransparentShaders);
            lib.unlitTexture = Mat("M_MapTexture", MaterialLibrary.TextureShaders);
            lib.particleAlpha = Mat("M_Smoke", MaterialLibrary.ParticleAlphaShaders);
            lib.particleAdditive = Mat("M_Fire", MaterialLibrary.ParticleAddShaders);
            lib.overlay = Mat("M_Overlay", MaterialLibrary.OverlayShaders);
            lib.overlayText = Mat("M_OverlayText", MaterialLibrary.OverlayTextShaders);
            lib.lensComposite = Mat("M_LensComposite", new[] { "MM806/LensComposite" });
            lib.skybox = Mat("M_Skybox", new[] { "Skybox/Cubemap" });
            go.AddComponent<EvacuationGame>();
            EditorSceneManager.SaveScene(scene, ScenePath);

            var scenes = EditorBuildSettings.scenes.Where(s => s.path != ScenePath).ToList();
            scenes.Insert(0, new EditorBuildSettingsScene(ScenePath, true));
            EditorBuildSettings.scenes = scenes.ToArray();
            if (string.IsNullOrEmpty(PlayerSettings.productName) || PlayerSettings.productName == "UnityProject")
                PlayerSettings.productName = "MM806 Fire Evacuation VR";
            AssetDatabase.SaveAssets();
            Debug.Log("[MM806] Scene created at " + ScenePath);
        }

        static Material Mat(string name, string[] shaderNames)
        {
            var path = MatDir + "/" + name + ".mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            var shader = MaterialLibrary.FindFirst(shaderNames);
            if (shader == null) { Debug.LogError("[MM806] no shader found for " + name); return null; }
            if (existing != null) { existing.shader = shader; EditorUtility.SetDirty(existing); return existing; }
            var m = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(m, path);
            return m;
        }

        [MenuItem("MM806/2. Run Fixture Sessions (C# core)", priority = 2)]
        public static void RunFixturesMenu()
        {
            RunFixtures();   // PASS/FAIL lines go to the Console
        }

        public static int RunFixtures()
        {
            var layout = JsonUtility.FromJson<HouseLayout>(File.ReadAllText(Path.Combine(Application.dataPath, "MM806/Resources/house_layout.json")));
            layout.Validate();
            var outDir = Path.Combine(RepoRoot, "data", "sim_unity");
            Directory.CreateDirectory(outDir);
            int failures = 0;
            foreach (var file in Directory.GetFiles(Path.Combine(Application.dataPath, "MM806/Tests/Fixtures"), "F*.json").OrderBy(f => f))
            {
                var fx = JsonUtility.FromJson<ScenarioFixture>(File.ReadAllText(file));
                var csvPath = Path.Combine(outDir, "FIX_" + fx.name + ".csv");
                EvacuationSession s;
                using (var logger = new CsvEventLogger(csvPath)) s = ScriptedRunner.Run(layout, fx, logger);
                var problems = ScriptedRunner.Check(s, fx.expected);
                if (problems.Length == 0) Debug.Log("[MM806][PASS] " + fx.name + " -> " + csvPath);
                else { failures++; Debug.LogError("[MM806][FAIL] " + fx.name + ": " + problems); }
            }
            Debug.Log("[MM806] fixture failures: " + failures);
            return failures;
        }

        /// <summary>Batch entry: create the scene, run fixtures, exit with code 1 on failure.</summary>
        public static void BatchSetupAndRunFixtures()
        {
            CreateSceneNoPrompt();
            int failures = RunFixtures();
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        [MenuItem("MM806/3. Play Scripted Walkthrough", priority = 3)]
        public static void PlayWalkthrough()
        {
            if (EditorApplication.isPlaying) return;
            if (!File.Exists(Path.Combine(Application.dataPath, "MM806/Scenes/Evacuation.unity"))) CreateSceneNoPrompt();
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool("MM806_Walkthrough", true);
            EditorApplication.isPlaying = true;
        }

        /// <summary>
        /// Command-line entry (opens the editor WITH graphics so screenshots work):
        ///   Unity -projectPath UnityProject -executeMethod MM806.EditorTools.MM806Menu.BatchWalkthrough
        /// Rebuilds the scene, plays the scripted walkthrough and exits (code 1 if any round fails).
        /// </summary>
        public static void BatchWalkthrough()
        {
            CreateSceneNoPrompt();
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool("MM806_ExitAfterWalkthrough", true);
            SessionState.SetBool("MM806_Walkthrough", true);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("MM806/9. Camera Tour (12 fixed views)", priority = 9)]
        public static void PlayCameraTour()
        {
            if (EditorApplication.isPlaying) return;
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool("MM806_Tour", true);
            EditorApplication.isPlaying = true;
        }

        /// <summary>Command line (with graphics): -executeMethod MM806.EditorTools.MM806Menu.BatchCameraTour -tourDir &lt;abs path&gt;</summary>
        public static void BatchCameraTour()
        {
            var args = System.Environment.GetCommandLineArgs();
            int i = System.Array.IndexOf(args, "-tourDir");
            if (i >= 0 && i + 1 < args.Length) SessionState.SetString("MM806_TourDir", args[i + 1]);
            SessionState.SetBool("MM806_NoBatch", System.Array.IndexOf(args, "-noBatch") >= 0);
            SessionState.SetBool("MM806_Low", System.Array.IndexOf(args, "-lowQuality") >= 0);
            CreateSceneNoPrompt();
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool("MM806_ExitAfterWalkthrough", true);
            SessionState.SetBool("MM806_Tour", true);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("MM806/8. Record Demo Video", priority = 8)]
        public static void RecordDemo()
        {
            if (EditorApplication.isPlaying) return;
            if (EditorSceneManager.GetActiveScene().path != ScenePath) EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool("MM806_Demo", true);
            EditorApplication.isPlaying = true;
        }

        /// <summary>Command line (WITH graphics, so frames can be captured):
        ///   Unity -projectPath UnityProject -executeMethod MM806.EditorTools.MM806Menu.BatchRecordDemo
        /// Rebuilds the scene, records the narrated demo to docs/demo/ and exits.</summary>
        public static void BatchRecordDemo()
        {
            CreateSceneNoPrompt();
            EditorSceneManager.OpenScene(ScenePath);
            SessionState.SetBool("MM806_ExitAfterDemo", true);
            SessionState.SetBool("MM806_Demo", true);
            EditorApplication.isPlaying = true;
        }

        [MenuItem("MM806/Open Session Log Folder", priority = 20)]
        public static void OpenLogs()
        {
            var dir = Path.Combine(Application.persistentDataPath, "MM806_sessions");
            Directory.CreateDirectory(dir);
            EditorUtility.RevealInFinder(dir);
        }

        // ------------------------------------------------------------------ builds
        static void Build(BuildTarget target, string relPath)
        {
            if (!File.Exists(Path.Combine(Application.dataPath, "MM806/Scenes/Evacuation.unity"))) CreateSceneNoPrompt();
            var output = Path.Combine(RepoRoot, "Builds", relPath);
            Directory.CreateDirectory(Path.GetDirectoryName(output));
            var opts = new BuildPlayerOptions { scenes = new[] { ScenePath }, locationPathName = output, target = target, options = BuildOptions.None };
            var report = BuildPipeline.BuildPlayer(opts);
            Debug.Log("[MM806] Build " + target + ": " + report.summary.result + " (" + report.summary.totalSize / (1024 * 1024) + " MB) -> " + output);
            if (Application.isBatchMode) EditorApplication.Exit(report.summary.result == UnityEditor.Build.Reporting.BuildResult.Succeeded ? 0 : 1);
        }

        [MenuItem("MM806/Build/Android APK", priority = 40)]
        public static void BuildAndroid()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            Build(BuildTarget.Android, "Android/MM806_FireEvac.apk");
        }

        [MenuItem("MM806/Build/iOS (Xcode project)", priority = 41)]
        public static void BuildIOS()
        {
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.LandscapeLeft;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.iOS.cameraUsageDescription = "The camera is only used to scan the QR code printed on a Cardboard-style headset viewer.";
            if (string.IsNullOrEmpty(PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS)) || PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS).StartsWith("com.DefaultCompany"))
                PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, "ca.ualberta.mm806.fireevac");
            Build(BuildTarget.iOS, "iOS");
        }

        [MenuItem("MM806/Build/macOS desktop", priority = 42)]
        public static void BuildMac()
        {
            Build(BuildTarget.StandaloneOSX, "macOS/MM806_FireEvac.app");
        }
    }
}
