// MM806 > 4. Run EditMode Tests: runs this assembly's tests through the Test Runner API and writes
// <repo>/data/unity_tests/editmode_results.txt, so test evidence is a file, not only the Test Runner window.
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace MM806.Tests
{
    public static class TestReportMenu
    {
        [MenuItem("MM806/4. Run EditMode Tests (write report)", priority = 4)]
        public static void Run()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
            api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode, assemblyNames = new[] { "MM806.Tests.EditMode" } }));
        }

        class Callbacks : ICallbacks
        {
            public void RunStarted(ITestAdaptor testsToRun) { }
            public void TestStarted(ITestAdaptor test) { }
            public void TestFinished(ITestResultAdaptor result) { }

            public void RunFinished(ITestResultAdaptor result)
            {
                var sb = new StringBuilder();
                sb.AppendFormat("unity={0} passed={1} failed={2} skipped={3}\n", Application.unityVersion, result.PassCount, result.FailCount, result.SkipCount);
                Walk(result, sb);
                var dir = Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "data", "unity_tests"));
                Directory.CreateDirectory(dir);
                File.WriteAllText(Path.Combine(dir, "editmode_results.txt"), sb.ToString());
                Debug.Log("[MM806] EditMode tests: passed " + result.PassCount + ", failed " + result.FailCount);
            }

            static void Walk(ITestResultAdaptor r, StringBuilder sb)
            {
                if (!r.HasChildren) { sb.AppendFormat("{0}  {1}  {2}\n", r.TestStatus, r.FullName, (r.Message ?? "").Replace("\n", " ")); return; }
                foreach (var c in r.Children) Walk(c, sb);
            }
        }
    }
}
