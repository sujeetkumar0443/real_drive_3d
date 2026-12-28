using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using NUnit.Framework;
using RealDrive.Audio;
using RealDrive.Core;
using RealDrive.Gameplay;
using RealDrive.Passengers;
using RealDrive.UI;
using RealDrive.Vehicles;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.TestTools;
using Object = UnityEngine.Object;

namespace RealDrive.Tests
{
    /// <summary>
    /// PROMPT_52: boots the build's own startup path (Bootstrap, Splash, menus, game) in play mode and checks for every sound event that it can really be heard:
    /// a playing source with a loaded, non-silent clip, volume above 0, not muted, not held by the pause, and an active AudioListener. Table: Logs/audio52_events.txt.
    /// </summary>
    public class Audio52BootTests
    {
        readonly StringBuilder _table = new StringBuilder("event | result | detail\n");
        readonly List<string> _broken = new List<string>();

        static string Saves => Path.Combine(Application.persistentDataPath, "Saves");
        static string Backup => Saves + "_audio52bak";

        /// <summary>Leaves play mode (also after a failure) and puts the developer's own save files back.</summary>
        [UnityTearDown] public IEnumerator Restore()
        {
            if (Application.isPlaying) yield return new ExitPlayMode();
            if (!Directory.Exists(Backup)) yield break;
            if (Directory.Exists(Saves)) Directory.Delete(Saves, true);
            Directory.Move(Backup, Saves);
        }

        static AudioSource[] Sources() => Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Exclude);
        static int Listeners() => Object.FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude).Count(l => l.isActiveAndEnabled);

        /// <summary>null = audible; otherwise why not.</summary>
        static string Why(Func<AudioClip, bool> wanted)
        {
            var with = Sources().Where(s => s.clip != null && wanted(s.clip)).ToArray();
            if (with.Length == 0) return "no AudioSource has the clip";
            var playing = with.Where(s => s.isPlaying).ToArray();
            if (playing.Length == 0) return "the source is not playing";
            if (!playing.Any(s => s.volume > 0.001f && !s.mute)) return "volume 0 or muted";
            if (AudioListener.volume <= 0f) return "AudioListener.volume is 0";
            if (AudioListener.pause && !playing.Any(s => s.ignoreListenerPause)) return "held by AudioListener.pause";
            if (playing.All(s => s.clip.loadState != AudioDataLoadState.Loaded)) return "clip data not loaded";
            if (Listeners() != 1) return Listeners() + " active AudioListeners";
            return null;
        }

        static Func<AudioClip, bool> Is(SfxId id)
        {
            var clip = AudioManager.Instance.Library.Get(id);
            return c => c == clip;
        }

        /// <summary>Waits up to <paramref name="seconds"/> for the sound to be audible and writes the row.</summary>
        IEnumerator Expect(string name, Func<AudioClip, bool> wanted, float seconds = 1f)
        {
            float end = Time.realtimeSinceStartup + seconds;
            string why;
            do { yield return null; why = Why(wanted); } while (why != null && Time.realtimeSinceStartup < end);
            Row(name, why);
        }

        void Row(string name, string why)
        {
            _table.AppendLine($"{name} | {(why == null ? "works" : "BROKEN")} | {why ?? "audible"}");
            if (why != null) _broken.Add(name + " (" + why + ")");
        }

        static IEnumerator Real(float seconds) { float end = Time.realtimeSinceStartup + seconds; while (Time.realtimeSinceStartup < end) yield return null; }

        static IEnumerator Until(Func<bool> done, float seconds, string what)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!done()) { Assert.Less(Time.realtimeSinceStartup, end, "timed out: " + what); yield return null; }
        }

        static IEnumerator GoTo(string scene, bool throughLoading)
        {
            var loader = GameServices.Instance.Get<ISceneLoader>();
            yield return Until(() => throughLoading ? LoadingFlow.Go(loader, scene) : loader.Load(scene), 60f, "loader busy before " + scene);
            yield return Until(() => SceneManager.GetActiveScene().name == scene, 180f, "loading " + scene);
            for (int i = 0; i < 5; i++) yield return null;
        }

        [UnityTest, Timeout(600000)]
        public IEnumerator EverySound_IsAudible_FromTheBuildStartupPath()
        {
            if (Directory.Exists(Backup)) Directory.Delete(Backup, true);
            if (Directory.Exists(Saves)) Directory.Move(Saves, Backup);   // a fresh install: default settings, no profile
            LogAssert.ignoreFailingMessages = true;
            EditorSceneManager.OpenScene("Assets/_Project/Scenes/Bootstrap.unity");
            yield return new EnterPlayMode();
            LogAssert.ignoreFailingMessages = true;

            yield return Until(() => AudioManager.Instance != null, 120f, "AudioManager");
            var first = SceneManager.GetActiveScene().name;
            _table.AppendLine($"(AudioManager exists in the first scene '{first}')");
            yield return PrivacyPopupPresser.Accept(90f);   // a fresh install: the real popup, accepted with its button
            Assert.IsTrue(PrivacyPopupPresser.Seen, "the privacy popup of a fresh install"); Assert.IsTrue(PrivacyPopupPresser.Done, "timed out: end of the splash and the popup");

            // ------------------------------------------------ menus
            yield return GoTo(SceneNames.MainMenu, false);
            _table.AppendLine($"(MainMenu: {Listeners()} active AudioListeners, settings sound {GameServices.Instance.Get<IGameSettings>().SoundOn}, music {GameServices.Instance.Get<IGameSettings>().MusicOn})");
            yield return Until(() => { var fx = Object.FindAnyObjectByType<SlantFx>(); return fx != null && fx.IntroDone; }, 10f, "the menu buttons slide in (PROMPT_73)");
            var lib = AudioManager.Instance.Library;
            var clicker = Object.FindAnyObjectByType<UiClickSound>();
            var button = Object.FindObjectsByType<UIButton>(FindObjectsInactive.Exclude).FirstOrDefault(b => b.Interactable && UiClickSound.TryRole(b.gameObject, out var role) && role == SfxId.UiClick);
            Assert.IsNotNull(button, "a button on the main menu");
            var press = typeof(UiClickSound).GetMethod("Press", BindingFlags.Instance | BindingFlags.NonPublic);
            var rect = (RectTransform)button.transform;
            press.Invoke(clicker, new object[] { RectTransformUtility.WorldToScreenPoint(null, rect.TransformPoint(rect.rect.center)) });
            yield return Expect("ui click (press on a menu button)", Is(SfxId.UiClick), 0.3f);
            yield return Expect("menu music", c => lib.menuMusic != null && c == lib.menuMusic);
            Sfx.Play(SfxId.Coin);   // the call of the daily reward screen
            yield return Expect("coin (menu: daily reward)", Is(SfxId.Coin));
            yield return GoTo(SceneNames.LevelComplete, false);
            yield return Expect("level complete (screen start)", Is(SfxId.LevelComplete), 0.5f);
            yield return GoTo(SceneNames.LevelFailed, false);
            yield return Expect("level failed (screen start)", Is(SfxId.LevelFailed), 0.5f);

            // ------------------------------------------------ game
            GameModeService.ResetToDefault();
            yield return GoTo(SceneNames.GameWorld, true);
            PlayerCarSpawner spawner = null;
            yield return Until(() => (spawner = Object.FindAnyObjectByType<PlayerCarSpawner>()) != null && spawner.Car != null, 60f, "player car");
            yield return Expect("engine start", Is(SfxId.EngineStart));
            yield return Real(2.5f);
            var engine = new[] { lib.Get(SfxId.EngineIdle), lib.Get(SfxId.EngineLow), lib.Get(SfxId.EngineMid), lib.Get(SfxId.EngineHigh) };
            yield return Expect("engine loops", c => engine.Contains(c), 3f);
            yield return Expect("city ambience", Is(SfxId.CityAmbience));
            yield return Expect("gameplay music", c => lib.gameplayMusic != null && c == lib.gameplayMusic);

            var hud = Object.FindAnyObjectByType<GameplayHud>();
            Assert.IsNotNull(hud, "gameplay HUD");
            hud.hornPad.PointerDown(1);
            yield return Expect("horn short (HUD pad)", Is(SfxId.HornShort), 0.4f);
            yield return Expect("horn long (HUD pad held)", Is(SfxId.HornLong), 1.5f);
            hud.hornPad.PointerUp(1);

            hud.indicatorRightPad.PointerDown(2); hud.indicatorRightPad.PointerUp(2);
            yield return Expect("indicator tick (HUD pad)", Is(SfxId.IndicatorTick), 2f);
            yield return Expect("indicator tock", Is(SfxId.IndicatorTock), 2f);

            var car = spawner.Car;
            var body = car.GetComponent<Rigidbody>();
            yield return Real(1f);
            hud.handbrakePad.PointerDown(3);
            float skidEnd = Time.realtimeSinceStartup + 2f; string skid = "no AudioSource has the clip";
            while (skid != null && Time.realtimeSinceStartup < skidEnd) { body.linearVelocity = car.transform.forward * 15f; yield return null; skid = Why(Is(SfxId.Skid)); }
            Row("skid (handbrake at speed)", skid);
            hud.handbrakePad.PointerUp(3);
            body.linearVelocity = Vector3.zero;
            yield return Real(1.5f);

            yield return Hit(car, body, 3f); yield return Expect("bump (slow collision)", Is(SfxId.Bump), 1f);
            yield return Real(1.5f);
            yield return Hit(car, body, 14f); yield return Expect("crash (fast collision)", Is(SfxId.Crash), 1f);
            yield return Real(2f);

            var audio = GameServices.Instance.Get<IAudioService>();
            var actor = Object.FindObjectsByType<PassengerActor>(FindObjectsInactive.Include).FirstOrDefault() ?? PassengerActor.Spawn(0, car.transform.position + car.transform.right * 3f, 0f, null);
            var doors = car.GetComponent<CarDoors>();
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            var type = typeof(PassengerActor);
            var tickDoor = type.GetMethod("TickDoor", Private);
            type.GetField("_doors", Private).SetValue(actor, doors);
            type.GetField("_door", Private).SetValue(actor, 0f);
            type.GetField("_doorTarget", Private).SetValue(actor, 1f);
            tickDoor.Invoke(actor, new object[] { 0.05f });
            yield return Expect("door open (passenger door)", Is(SfxId.DoorOpen), 0.5f);
            type.GetField("_doorTarget", Private).SetValue(actor, 0f);
            tickDoor.Invoke(actor, new object[] { 10f });
            yield return Expect("door close (passenger door)", Is(SfxId.DoorClose), 0.5f);

            audio.PlaySfx(SfxId.PassengerPickup);   // the call of LevelManager when the passenger is on board
            yield return Expect("passenger pickup", Is(SfxId.PassengerPickup));
            audio.PlaySfx(SfxId.Coin);
            yield return Expect("coin (game: fare)", Is(SfxId.Coin));

            yield return GoTo(SceneNames.MainMenu, true);
            Sfx.Play(SfxId.UiClick);
            yield return Expect("ui click after returning from a drive", Is(SfxId.UiClick), 0.3f);
            yield return Expect("menu music after returning from a drive", c => lib.menuMusic != null && c == lib.menuMusic, 2f);

            // ------------------------------------------------ the on-device Sound Test panel
            var tapGo = new GameObject("tap"); var tap = tapGo.AddComponent<FpsTapTarget>();
            bool fps = FpsCounter.Visible;
            for (int i = 0; i < FpsTapTarget.SoundTestTaps; i++) tap.Tap(100f + i * 0.1f);
            Object.Destroy(tapGo);
            yield return null;
            var panel = SoundTestPanel.Current;
            Row("sound test panel opens with 8 taps, FPS counter unchanged", panel != null && FpsCounter.Visible == fps ? null : "not opened");
            if (panel != null)
            {
                foreach (var b in panel.GetComponentsInChildren<UnityEngine.UI.Button>())
                {
                    if (b.name == "CLOSE") continue;
                    b.onClick.Invoke();
                    var clip = panel.LastClip;
                    yield return Expect("panel: " + b.name, c => clip != null && c == clip, 2f);
                }
                yield return Real(0.3f);
                Still(panel.GetComponent<Canvas>(), "Logs/audio52_soundtest.png");
                panel.Close();
                yield return Expect("menu music again after closing the panel", c => lib.menuMusic != null && c == lib.menuMusic, 2f);
            }

            // ------------------------------------------------ music follows the pause and the Music switch
            var settings = GameServices.Instance.Get<IGameSettings>();
            AudioSource MusicSource() => Sources().FirstOrDefault(s => s.clip != null && s.clip == lib.menuMusic && s.isPlaying);
            yield return Real(1.2f);
            float level = MusicSource() != null ? MusicSource().volume : -1f;
            Row("music volume 0.35", Mathf.Abs(level - 0.35f) < 0.001f ? null : "volume " + level);
            settings.SetMusicOn(false);
            yield return null;
            Row("Music switch off silences the music", MusicSource() == null || MusicSource().volume == 0f ? null : "still audible");
            settings.SetMusicOn(true);
            yield return Expect("Music switch on brings it back", c => c == lib.menuMusic);
            AudioManager.Instance.SetPaused(true);
            yield return null;
            var held = Sources().FirstOrDefault(s => s.clip == lib.menuMusic);   // a paused source does not count as playing
            Row("music pauses with the game", AudioListener.pause && held != null && !held.ignoreListenerPause && !held.isPlaying ? null : "not held by the pause");
            AudioManager.Instance.SetPaused(false);
            yield return Expect("music resumes after the pause", c => c == lib.menuMusic);

            File.WriteAllText("Logs/audio52_events.txt", _table.ToString());
            Assert.IsEmpty(_broken, "inaudible:\n" + string.Join("\n", _broken));
        }

        /// <summary>Renders one canvas to a PNG (batch mode has no screen to capture), to look at the layout.</summary>
        static void Still(Canvas canvas, string path)
        {
            var target = new RenderTexture(1920, 1080, 24);
            var camera = new GameObject("StillCamera").AddComponent<Camera>();
            camera.clearFlags = CameraClearFlags.SolidColor; camera.cullingMask = 1 << canvas.gameObject.layer; camera.targetTexture = target;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = camera; canvas.planeDistance = 1f;
            Canvas.ForceUpdateCanvases();
            camera.Render();
            var active = RenderTexture.active; RenderTexture.active = target;
            var image = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            image.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
            File.WriteAllBytes(path, image.EncodeToPNG());
            RenderTexture.active = active;
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            Object.Destroy(image); Object.Destroy(camera.gameObject); target.Release();
        }

        /// <summary>Drives the car into a wall placed just ahead of its nose, until its impact sensor reports the hit.</summary>
        IEnumerator Hit(VehicleController car, Rigidbody body, float speed)
        {
            var forward = Vector3.ProjectOnPlane(car.transform.forward, Vector3.up).normalized;
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.transform.SetPositionAndRotation(car.transform.position + forward * 5f + Vector3.up, Quaternion.LookRotation(forward));
            wall.transform.localScale = new Vector3(8f, 3f, 0.5f);
            float impulse = 0f;
            var sensor = car.GetComponent<VehicleImpactSensor>();
            Action<ImpactInfo> record = i => impulse = Mathf.Max(impulse, i.Impulse);
            sensor.Impact += record;
            float end = Time.realtimeSinceStartup + 4f;
            while (impulse <= 0f && Time.realtimeSinceStartup < end) { body.linearVelocity = forward * speed; yield return new WaitForFixedUpdate(); }
            sensor.Impact -= record;
            _table.AppendLine($"(collision at {speed} m/s: impulse {impulse:0}, {impulse / body.mass:0.0} m/s by the sound rule)");
            Object.Destroy(wall);
            body.linearVelocity = Vector3.zero;
        }
    }
}
