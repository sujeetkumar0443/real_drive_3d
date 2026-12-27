#if UNITY_EDITOR
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using RealDrive.Core;
using RealDrive.Levels;
using RealDrive.UI;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// DEVELOPER QA TOOL (editor only, RD_SAVEDRIVE=1, started by RealDrive.EditorTools.FlowCheck59.Run on an empty save folder). Drives in Free Roam and saves a full progress file twice a second, in turns: no save, the worker of the game,
    /// the worker with a disk that needs 200 ms, and written directly on the game thread. Compares the frame times. Report: Logs/save_stutter.txt
    /// </summary>
    public sealed class SaveStutterRig : MonoBehaviour
    {
        const string Report = "Logs/save_stutter.txt"; static readonly string[] Names = { "no save", "worker (the game)", "worker, disk needs 200 ms", "direct on the game thread" };
        readonly StringBuilder _log = new StringBuilder(); int _errors;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot() { if (Environment.GetEnvironmentVariable("RD_SAVEDRIVE") != "1") return; var go = new GameObject("SaveStutterRig"); DontDestroyOnLoad(go); go.AddComponent<SaveStutterRig>(); }

        void Put(string s) { _log.AppendLine(s); File.WriteAllText(Report, _log.ToString()); Debug.Log("[SaveStutter] " + s); }
        void OnEnable() => Application.logMessageReceived += OnLog; void OnDisable() => Application.logMessageReceived -= OnLog;
        void OnLog(string msg, string stack, LogType type) { if (type == LogType.Log || type == LogType.Warning && !msg.StartsWith("[Save]")) return; if (++_errors <= 10) Put(type + ": " + msg.Split('\n')[0]); }

        IEnumerator Start()
        {
            bool ok = false; var run = Run(b => ok = b); while (true) { bool more; try { more = run.MoveNext(); } catch (Exception e) { Put("FAILED: " + e); break; } if (!more) break; yield return run.Current; }
            Put(ok && _errors == 0 ? "OK" : "FAILED, errors " + _errors); UnityEditor.EditorApplication.Exit(ok && _errors == 0 ? 0 : 1);
        }

        IEnumerator Run(Action<bool> result)
        {
            var mobile = UnityEditor.AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.RenderPipelineAsset>("Assets/Settings/Mobile_RPAsset.asset"); if (mobile != null) QualitySettings.renderPipeline = mobile;
            var press = PrivacyPopupPresser.Accept(90f); while (press.MoveNext()) yield return press.Current; if (!PrivacyPopupPresser.Done) { Put("FAILED: start"); yield break; }
            var services = GameServices.Instance; var loader = services.Get<ISceneLoader>(); GameModeService.ResetToDefault(); while (!LoadingFlow.Go(loader, SceneNames.GameWorld)) yield return null;
            PlayerCarSpawner spawner = null; float until = Time.realtimeSinceStartup + 180f; while ((SceneManager.GetActiveScene().name != SceneNames.GameWorld || (spawner = FindAnyObjectByType<PlayerCarSpawner>()) == null || spawner.Car == null) && Time.realtimeSinceStartup < until) yield return null;
            if (spawner == null || spawner.Car == null) { Put("FAILED: no car"); yield break; } yield return new WaitForSeconds(10f);

            var save = (SaveService)services.Get<ISaveService>(); var data = new ProgressData { coins = 12450, highestUnlocked = 20 }; for (int i = 1; i <= 20; i++) data.levels.Add(new LevelRecord { id = "level_" + i, stars = 3, bestCoins = 900, bestTime = 123.4f, bestMood = 0.9f });
            var frames = Names.Select(_ => new List<float>()).ToArray(); var calls = Names.Select(_ => new List<float>()).ToArray(); var disk = new List<float>(); var clock = new Stopwatch(); long wrote = 0; bool slow = false;
            save.Probe = at => { if (at == SaveStep.TempWritten) { Interlocked.Exchange(ref wrote, Stopwatch.GetTimestamp()); if (slow) Thread.Sleep(200); } else if (at == SaveStep.TempOnDisk && !slow) lock (disk) disk.Add((Stopwatch.GetTimestamp() - Interlocked.Read(ref wrote)) * 1000f / Stopwatch.Frequency); };
            Vector3 last = spawner.Car.transform.position; float driven = 0f; var gas = FindAnyObjectByType<GameplayHud>().acceleratorPad; gas.PointerDown(77);
            save.Save("p_stutter", data); save.Flush(); lock (disk) disk.Clear();
            const int Turns = 60;
            for (int turn = 0; turn < Turns * Names.Length; turn++)
            {
                int mode = turn % Names.Length; slow = mode == 2; if (mode == 3) save.SetDirect(true); data.coins++;
                yield return null; yield return null;
                clock.Restart(); if (mode > 0) save.Save("p_stutter", data); calls[mode].Add((float)clock.Elapsed.TotalMilliseconds);
                // the save and the 250 ms after it: also a worker that takes time from the game would show here
                float end = Time.realtimeSinceStartup + 0.25f, worst = 0f; while (Time.realtimeSinceStartup < end) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime * 1000f); }
                frames[mode].Add(worst); save.Flush(); save.SetDirect(false); slow = false;
                driven += Vector3.Distance(last, spawner.Car.transform.position); last = spawner.Car.transform.position; if (turn % 40 == 39) { gas.PointerUp(77); yield return null; gas.PointerDown(77); }
                yield return new WaitForSecondsRealtime(0.2f);
            }
            gas.PointerUp(77); save.Probe = null; bool read = new SaveService().TryLoad("p_stutter", out ProgressData back) && back.coins == data.coins; save.Delete("p_stutter");
            float P(List<float> l, float p) { var s = l.OrderBy(x => x).ToList(); return s[Mathf.Clamp(Mathf.CeilToInt(p * s.Count) - 1, 0, s.Count - 1)]; }
            Put($"Free Roam, {driven:0} m driven, target {Application.targetFrameRate} fps, {Turns} saves per row, file {JsonUtility.ToJson(data, true).Length} bytes, traffic {Traffic.TrafficManager.Instance?.ActiveCount}");
            Put("way | Save() call ms: typical, 95%, longest | slowest frame within 250 ms: typical, 95%, longest"); for (int m = 0; m < Names.Length; m++) Put($"{Names[m]} | {P(calls[m], .5f):0.000}, {P(calls[m], .95f):0.000}, {calls[m].Max():0.000} | {P(frames[m], .5f):0.0}, {P(frames[m], .95f):0.0}, {frames[m].Max():0.0}");
            lock (disk) if (disk.Count > 0) Put($"forcing one file onto this PC's disk: typical {P(disk, .5f):0.0} ms, 95% {P(disk, .95f):0.0} ms, longest {disk.Max():0.0} ms"); Put("the last save read back: " + read); result(read && driven > 20f);
        }
    }
}
#endif
