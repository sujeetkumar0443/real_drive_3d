using System.IO;
using RealDrive.Core;
using RealDrive.Gameplay;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// Starts play mode through Bootstrap, loads World_Test and lets MapDevRig take screenshots and auto-drive the whole map; stops play
    /// when the rig reports done. While the car drives it samples the editor's render statistics (draw calls, triangles) into Logs/map_stats.txt.
    /// Menu: Real Drive/Diagnostics/Map play check. Also starts if Temp/rd_map_play.flag exists.
    /// </summary>
    [InitializeOnLoad]
    public static class MapPlayCheck
    {
        const string StartFlag = "Logs/rd_map_play.flag";
        const string Running = "Temp/rd_map_play_running.flag";
        static string Stats = "Logs/map_stats.txt";   // mode "shots33" samples go to Logs/map_stats33_samples.txt so the old map_stats.txt is kept
        static double _start, _nextSample, _lastRequest;
        static int _maxDraw, _maxTris, _maxBatches, _samples;
        static long _sumDraw, _sumTris;

        static double _nextPoll;

        static void OnPlayState(PlayModeStateChange change)
        {
            if (change == PlayModeStateChange.EnteredPlayMode && File.Exists(Running)) Begin();
        }

        static void Poll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling) return;
            if (EditorApplication.timeSinceStartup < _nextPoll) return;
            _nextPoll = EditorApplication.timeSinceStartup + 2.0;
            if (File.Exists("Logs/rd_map_gen.flag"))
            {
                File.Delete("Logs/rd_map_gen.flag");
                try { MapGeneratorTool.Run(7); File.WriteAllText("Logs/rd_map_gen_done.txt", "ok"); }
                catch (System.Exception e) { Debug.LogError("[RealDrive] Map generation failed: " + e); File.WriteAllText("Logs/rd_map_gen_done.txt", "FAILED " + e.Message); }
                return;
            }
            if (File.Exists("Logs/rd_tests.flag"))
            {
                File.Delete("Logs/rd_tests.flag");
                EditorApplication.ExecuteMenuItem("Real Drive/Run EditMode Tests");
                return;
            }
            if (!File.Exists(StartFlag)) return;
            StartPlay();
            File.Delete(StartFlag);
        }

        static MapPlayCheck()
        {
            EditorApplication.update -= Poll; EditorApplication.update += Poll;
            EditorApplication.playModeStateChanged -= OnPlayState; EditorApplication.playModeStateChanged += OnPlayState;
            EditorApplication.delayCall += () =>
            {
                if (EditorApplication.isPlaying) { if (File.Exists(Running)) Begin(); return; }
                if (EditorApplication.isCompiling || !File.Exists(StartFlag)) return;
                StartPlay();
                File.Delete(StartFlag);
            };
        }

        [MenuItem("Real Drive/Diagnostics/Map play check (screenshots + auto drive)")]
        static void StartPlay()
        {
            string mode = File.Exists(StartFlag) ? File.ReadAllText(StartFlag).Trim() : "all";
            if (mode.Length == 0) mode = "all";
            ShaderUtil.allowAsyncCompilation = false;   // otherwise not-yet-compiled shaders render cyan in the screenshots
            Stats = mode == "shots33" || mode == "shots34" || mode == "shots35" || mode == "shots36" || mode == "shots37" || mode == "shots38" || mode == "stills38" || mode == "stills37" || mode == "lod41" || mode == "stills44" ? "Logs/map_stats33_samples.txt" : "Logs/map_stats.txt";
            File.WriteAllText(Running, Stats);
            File.WriteAllText(MapDevRig.FlagPath, mode);
            if (File.Exists(MapDevRig.DonePath)) File.Delete(MapDevRig.DonePath);
            File.WriteAllText(Stats, "");
            EditorSceneManager.playModeStartScene = AssetDatabase.LoadAssetAtPath<SceneAsset>("Assets/_Project/Scenes/Bootstrap.unity");
            EditorApplication.isPlaying = true;
        }

        static void Begin()
        {
            var runText = File.Exists(Running) ? File.ReadAllText(Running).Trim() : "";
            Stats = runText.StartsWith("Logs/") ? runText : "Logs/map_stats.txt";
            _start = EditorApplication.timeSinceStartup; _lastRequest = 0; _nextSample = 0;
            _maxDraw = _maxTris = _maxBatches = _samples = 0; _sumDraw = _sumTris = 0;
            EditorApplication.update -= Tick; EditorApplication.update += Tick;
        }

        static void Tick()
        {
            if (!EditorApplication.isPlaying) { EditorApplication.update -= Tick; return; }
            double now = EditorApplication.timeSinceStartup;
            if (now - _start > 1500) { Finish("timeout"); return; }
            var gs = GameServices.Instance;
            if (gs == null) return;
            var spawner = Object.FindAnyObjectByType<PlayerCarSpawner>();
            if (spawner == null)
            {
                if (now - _lastRequest > 3.0 && gs.TryGet(out ISceneLoader loader)) { _lastRequest = now; loader.Load(string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("RD_WORLD")) ? SceneNames.GameWorld : System.Environment.GetEnvironmentVariable("RD_WORLD")); }
                return;
            }
            if (now >= _nextSample && spawner.Car != null)
            {
                _nextSample = now + 2.0;
                int draw = UnityStats.drawCalls, tris = UnityStats.triangles, batches = UnityStats.setPassCalls;
                _samples++; _sumDraw += draw; _sumTris += tris;
                _maxDraw = Mathf.Max(_maxDraw, draw); _maxTris = Mathf.Max(_maxTris, tris); _maxBatches = Mathf.Max(_maxBatches, batches);
                File.AppendAllText(Stats, $"t={now - _start:0} draw calls {draw} SetPass calls {batches} triangles {tris} car {spawner.Car.transform.position:0}\n");
            }
            if (File.Exists(MapDevRig.DonePath)) Finish("rig done");
        }

        static void Finish(string why)
        {
            EditorApplication.update -= Tick;
            if (File.Exists(Running)) File.Delete(Running);
            EditorSceneManager.playModeStartScene = null;
            ShaderUtil.allowAsyncCompilation = true;
            if (_samples > 0)
                File.AppendAllText(Stats, $"SUMMARY samples {_samples}: draw calls avg {_sumDraw / _samples} max {_maxDraw}; SetPass max {_maxBatches}; triangles avg {_sumTris / _samples} max {_maxTris}\n");
            Debug.Log("[RealDrive] Map play check finished: " + why);
            EditorApplication.isPlaying = false;
            if (Application.isBatchMode) EditorApplication.delayCall += () => EditorApplication.Exit(0);
        }
    }
}
