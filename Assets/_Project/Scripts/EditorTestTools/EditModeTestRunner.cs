using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.TestTools.TestRunner.Api;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Runs all EditMode tests and writes a summary to Logs/RealDrive_EditModeTests.txt.
    /// Menu: Real Drive > Run EditMode Tests. Also runs once if Temp/rd_run_tests.flag exists.
    /// </summary>
    public static class EditModeTestRunner
    {
        const string Flag = "Temp/rd_run_tests.flag";
        const string Report = "Logs/RealDrive_EditModeTests.txt";

        [InitializeOnLoadMethod]
        static void AutoRun()
        {
            if (!File.Exists(Flag)) return;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
                if (!File.Exists(Flag)) return;
                File.Delete(Flag);
                Run();
            };
        }

        [InitializeOnLoadMethod]
        static void StartPolling()
        {
            double next = 0;
            EditorApplication.update += () =>
            {
                if (EditorApplication.timeSinceStartup < next || EditorApplication.isCompiling || EditorApplication.isPlayingOrWillChangePlaymode) return;
                next = EditorApplication.timeSinceStartup + 2.0;
                if (!File.Exists(Flag)) return;
                File.Delete(Flag);
                Run();
            };
        }

        [MenuItem("Real Drive/Run EditMode Tests")]
        public static void Run()
        {
            var api = ScriptableObject.CreateInstance<TestRunnerApi>();
            api.RegisterCallbacks(new Callbacks());
            api.Execute(new ExecutionSettings(new Filter { testMode = TestMode.EditMode }));
        }

        sealed class Callbacks : ICallbacks
        {
            readonly StringBuilder _sb = new StringBuilder();
            int _pass, _fail, _skip;

            public void RunStarted(ITestAdaptor testsToRun) { }

            public void TestStarted(ITestAdaptor test) { }

            public void TestFinished(ITestResultAdaptor result)
            {
                if (result.HasChildren) return;
                string state = result.TestStatus.ToString();
                if (result.TestStatus == TestStatus.Passed) _pass++;
                else if (result.TestStatus == TestStatus.Failed) _fail++;
                else _skip++;
                _sb.AppendLine($"{state}: {result.FullName}");
                if (result.TestStatus == TestStatus.Failed) _sb.AppendLine("    " + result.Message);
            }

            public void RunFinished(ITestResultAdaptor result)
            {
                _sb.Insert(0, $"EditMode tests: {_pass} passed, {_fail} failed, {_skip} other\n");
                File.WriteAllText(Report, _sb.ToString());
                Debug.Log($"[RealDrive] EditMode tests: {_pass} passed, {_fail} failed. Report: {Report}");
            }
        }
    }
}
