using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using RealDrive.Audio;
using RealDrive.Core;
using UnityEditor;
using UnityEngine;

namespace RealDrive.EditorTools
{
    /// <summary>
    /// PROMPT_47 (idempotent): import settings of Audio/Sfx, the sound library in Resources, and removal of the old VehicleSound component left on the car prefabs.
    /// Menu: Real Drive > Audio > Set Up Sounds. Report: Logs/audio47_import.txt.
    /// </summary>
    public static class SfxSetup
    {
        public const string Folder = "Assets/_Project/Audio/Sfx";
        public const string MusicFolder = "Assets/_Project/Audio/Music", MenuMusicFile = "urban_theme_bpm115", GameplayMusicFile = "trance_city_bpm130";
        public const string LibraryPath = "Assets/_Project/Resources/" + SfxLibrary.ResourceName + ".asset";

        public static string FileName(SfxId id)
        {
            switch (id)
            {
                case SfxId.UiClick: return "kenney_click_001";
                case SfxId.UiBack: return "kenney_back_001";
                case SfxId.UiConfirm: return "kenney_confirmation_001";
                case SfxId.UiToggle: return "kenney_toggle_001";
                case SfxId.UiError: return "kenney_error_004";
                case SfxId.UiOpen: return "kenney_open_001";
                case SfxId.UiClose: return "kenney_close_001";
                case SfxId.EngineIdle: return "engine_idle_loop";
                case SfxId.EngineLow: return "engine_low_loop";
                case SfxId.EngineMid: return "engine_mid_loop";
                case SfxId.EngineHigh: return "engine_high_loop";
                case SfxId.RoadWind: case SfxId.GearShift: case SfxId.Handbrake: return null;   // no recording: placeholder
                default: return string.Concat(id.ToString().Select((c, i) => i > 0 && char.IsUpper(c) ? "_" + char.ToLower(c) : char.ToLower(c).ToString()));
            }
        }

        static string Placeholder(SfxId id)
        {
            switch (id)
            {
                case SfxId.EngineStop: return "engine_off";
                case SfxId.EngineStart: return "engine_start";
                case SfxId.EngineIdle: case SfxId.EngineLow: return "engine_idle";
                case SfxId.EngineMid: return "engine_mid";
                case SfxId.EngineHigh: return "engine_high";
                case SfxId.Skid: return "tyre_squeal";
                case SfxId.Bump: return "impact_light";
                case SfxId.Crash: return "impact_heavy";
                case SfxId.RoadWind: return "road_wind";
                case SfxId.GearShift: return "gear_shift";
                case SfxId.Handbrake: return "handbrake";
                default: return null;
            }
        }

        [MenuItem("Real Drive/Audio/Set Up Sounds")]
        public static void Run()
        {
            var report = new StringBuilder("clip | load type | quality | wav bytes | imported bytes\n");
            AssetDatabase.Refresh();
            var library = AssetDatabase.LoadAssetAtPath<SfxLibrary>(LibraryPath);
            if (library == null) { library = ScriptableObject.CreateInstance<SfxLibrary>(); AssetDatabase.CreateAsset(library, LibraryPath); }
            var ids = (SfxId[])Enum.GetValues(typeof(SfxId));
            library.clips = new AudioClip[ids.Length];
            long total = 0;
            foreach (var id in ids)
            {
                string name = FileName(id);
                string path = name != null ? $"{Folder}/{name}{(name.StartsWith("kenney_") ? ".ogg" : ".wav")}" : null;
                bool ui = id == SfxId.UiClick || id >= SfxId.UiBack && id <= SfxId.UiClose;
                if (ui && !File.Exists(path)) { Debug.LogWarning($"[SfxSetup] {path} is missing; using the generated ui_click."); path = $"{Folder}/ui_click.wav"; }
                if (path != null && File.Exists(path)) total += Import(path, id, report);
                else
                {
                    string ph = Placeholder(id);
                    path = ph != null ? $"{PlaceholderAudioGenerator.Folder}/PLACEHOLDER_{ph}.wav" : null;
                    if (path != null && !File.Exists(path)) PlaceholderAudioGenerator.GenerateAll();
                    if (name != null) Debug.LogWarning($"[SfxSetup] {name}.wav is missing; using {(ph != null ? "the placeholder " + ph : "nothing")}.");
                    if (path != null) total += Import(path, id, report);
                }
                library.clips[(int)id] = path != null ? AssetDatabase.LoadAssetAtPath<AudioClip>(path) : null;
            }
            library.menuMusic = ImportMusic(MenuMusicFile, report);
            library.gameplayMusic = ImportMusic(GameplayMusicFile, report);
            EditorUtility.SetDirty(library);
            report.AppendLine($"TOTAL imported bytes of the clips in the library: {total}");

            int removed = 0;
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/_Project/Prefabs" }))
            {
                string prefab = AssetDatabase.GUIDToAssetPath(guid);
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(prefab);
                if (asset == null || GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(asset) == 0) continue;
                var root = PrefabUtility.LoadPrefabContents(prefab);
                try
                {
                    removed += GameObjectUtility.RemoveMonoBehavioursWithMissingScript(root);
                    PrefabUtility.SaveAsPrefabAsset(root, prefab);
                }
                finally { PrefabUtility.UnloadPrefabContents(root); }
            }
            report.AppendLine($"old sound components removed from prefabs: {removed}");
            AssetDatabase.DeleteAsset("Assets/_Project/Data/Audio/PlayerCarSoundBank.asset");
            AssetDatabase.SaveAssets();
            File.WriteAllText("Logs/audio47_import.txt", report.ToString());
            Debug.Log("[SfxSetup] done\n" + report);
        }

        /// <summary>Vorbis 0.5, streamed, not preloaded. Also reports the jump between the last and first sample (a click at the loop point). A missing file leaves the slot empty.</summary>
        static AudioClip ImportMusic(string name, StringBuilder report)
        {
            string path = $"{MusicFolder}/{name}.ogg";
            if (!File.Exists(path)) { Debug.LogWarning($"[SfxSetup] {path} is missing; that music slot stays empty."); return null; }
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            var s = importer.defaultSampleSettings;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = 0.5f;

            // decompressed once, only to read the samples at the seam
            s.loadType = AudioClipLoadType.DecompressOnLoad; s.preloadAudioData = true;
            importer.defaultSampleSettings = s; importer.forceToMono = false; importer.SaveAndReimport();
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
            clip.LoadAudioData();
            var data = new float[clip.samples * clip.channels];
            if (clip.GetData(data, 0))
            {
                int ch = clip.channels, window = clip.frequency / 100;
                float jump = 0f, step = 0f, head = 0f, tail = 0f;
                for (int c = 0; c < ch; c++) jump = Mathf.Max(jump, Mathf.Abs(data[c] - data[data.Length - ch + c]));
                for (int i = ch; i < data.Length; i++) step += Mathf.Abs(data[i] - data[i - ch]);
                for (int i = 0; i < window * ch; i++) { head = Mathf.Max(head, Mathf.Abs(data[i])); tail = Mathf.Max(tail, Mathf.Abs(data[data.Length - 1 - i])); }
                report.AppendLine($"SEAM {name}: {clip.length:0.00} s, jump last->first {jump:0.0000}, average sample step {step / (data.Length - ch):0.0000}, peak first 10 ms {head:0.000}, peak last 10 ms {tail:0.000}");
            }
            else report.AppendLine($"SEAM {name}: samples could not be read");

            s.loadType = AudioClipLoadType.Streaming; s.preloadAudioData = false;
            importer.defaultSampleSettings = s; importer.SaveAndReimport();
            report.AppendLine($"{name} | {s.loadType} | {s.quality} | {new FileInfo(path).Length}");
            return AssetDatabase.LoadAssetAtPath<AudioClip>(path);
        }

        static long Import(string path, SfxId id, StringBuilder report)
        {
            var importer = (AudioImporter)AssetImporter.GetAtPath(path);
            long bytes = new FileInfo(path).Length;
            bool longLoop = id <= SfxId.EngineHigh || id == SfxId.CityAmbience;
            var s = importer.defaultSampleSettings;
            s.loadType = longLoop || bytes >= 200 * 1024 ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
            s.compressionFormat = AudioCompressionFormat.Vorbis;
            s.quality = longLoop ? 0.5f : 0.6f;
            s.preloadAudioData = true;
            importer.defaultSampleSettings = s;
            importer.forceToMono = true;
            var so = new SerializedObject(importer);
            var normalize = so.FindProperty("m_Normalize");
            if (normalize != null) { normalize.boolValue = false; so.ApplyModifiedPropertiesWithoutUndo(); }   // keep the levels as generated
            importer.SaveAndReimport();
            var prop = typeof(AudioImporter).GetProperty("compSize", BindingFlags.Instance | BindingFlags.NonPublic);
            long packed = prop != null ? Convert.ToInt64(prop.GetValue(AssetImporter.GetAtPath(path))) : -1;
            report.AppendLine($"{Path.GetFileNameWithoutExtension(path)} | {s.loadType} | {s.quality} | {bytes} | {packed}");
            return Math.Max(0, packed);
        }
    }
}
