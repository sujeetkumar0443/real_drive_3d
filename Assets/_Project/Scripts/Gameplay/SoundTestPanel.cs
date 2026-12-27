#if !RD_RELEASE
using System;
using System.Text;
using RealDrive.Audio;
using RealDrive.Core;
using RealDrive.UI;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.Gameplay
{
    /// <summary>
    /// PROMPT_52: the on-device Sound Test (8 quick taps on the version text in Settings). Shows the state of the audio and plays every sound through <see cref="IAudioService"/>, the path the game uses.
    /// "output" is the loudest sample the sound's own source produced since the button: above 0 means the phone's mixer is really making the sound. Test builds only.
    /// </summary>
    public sealed class SoundTestPanel : MonoBehaviour
    {
        const float LoopSeconds = 2f;

        public static SoundTestPanel Current { get; private set; }

        readonly float[] _samples = new float[256];
        readonly StringBuilder _text = new StringBuilder();
        TextMeshProUGUI _status, _adStatus;
        IAudioService _audio;
        IGameSettings _settings;
        UiClickSound _clicks;
        AudioClip _last, _musicBefore;
        string _lastName = "-";
        float _peak, _loopLeft, _refresh;
        int _loop;
        bool _wasPaused, _musicChanged;

        public AudioClip LastClip => _last;

        public static void Open()
        {
            if (Current != null || GameServices.Instance == null) return;
            var go = new GameObject("SoundTestPanel", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            go.AddComponent<SoundTestPanel>().Build();
        }

        void Build()
        {
            Current = this; Ads.PanelOpen = true;   // square ads and banners would lie above this panel
            _audio = GameServices.Instance.Get<IAudioService>();
            _settings = GameServices.Instance.Get<IGameSettings>();
            _musicBefore = MusicClip();
            _wasPaused = GamePauseState.Paused;
            if (_wasPaused) _audio.SetPaused(false);   // opened from the pause screen: a paused game would hold most sounds
            _clicks = GameServices.Instance.GetComponent<UiClickSound>();
            if (_clicks != null) _clicks.enabled = false;   // no extra click on top of the sound under test

            var canvas = GetComponent<Canvas>(); canvas.renderMode = RenderMode.ScreenSpaceOverlay; canvas.sortingOrder = 150;   // under the FPS label
            var scaler = GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; scaler.referenceResolution = new Vector2(1920, 1080); scaler.matchWidthOrHeight = 0.5f;
            Box("Back", transform, new Color(0.05f, 0.06f, 0.09f, 0.97f), Vector2.zero, Vector2.one);
            var safe = new GameObject("SafeArea", typeof(RectTransform), typeof(SafeAreaFitter)); safe.transform.SetParent(transform, false);

            _status = Label(safe.transform, "", 30f, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.68f), new Vector2(0.82f, 0.98f));
            _adStatus = Label(safe.transform, "", 26f, TextAlignmentOptions.TopLeft, new Vector2(0.03f, 0.51f), new Vector2(0.97f, 0.67f)); _adStatus.textWrappingMode = TextWrappingModes.NoWrap; _adStatus.overflowMode = TextOverflowModes.Ellipsis;
            Button(safe.transform, "CLOSE", new Vector2(0.84f, 0.88f), new Vector2(0.97f, 0.97f), Close);
            if (Ads.Service != null && Ads.Service.CanOpenTestSuite) Button(safe.transform, "AD TEST SUITE", new Vector2(0.84f, 0.76f), new Vector2(0.97f, 0.85f), Ads.Service.OpenTestSuite);   // only with an App Key

            var sounds = new (string name, Action play)[]
            {
                ("engine start", () => One(SfxId.EngineStart)), ("horn short", () => One(SfxId.HornShort)), ("horn long", () => Loop(SfxId.HornLong)), ("skid", () => Loop(SfxId.Skid)),
                ("indicator", () => One(SfxId.IndicatorTick)), ("crash", () => One(SfxId.Crash)), ("bump", () => One(SfxId.Bump)), ("door open", () => One(SfxId.DoorOpen)),
                ("door close", () => One(SfxId.DoorClose)), ("coin", () => One(SfxId.Coin)), ("pickup", () => One(SfxId.PassengerPickup)), ("level complete", () => One(SfxId.LevelComplete)),
                ("level failed", () => One(SfxId.LevelFailed)), ("UI click", () => One(SfxId.UiClick)), ("UI back", () => One(SfxId.UiBack)), ("UI confirm", () => One(SfxId.UiConfirm)), ("UI toggle", () => One(SfxId.UiToggle)),
                ("UI error", () => One(SfxId.UiError)), ("UI open", () => One(SfxId.UiOpen)), ("UI close", () => One(SfxId.UiClose)), ("ambience", () => Loop(SfxId.CityAmbience)),
                ("menu music", () => Music(Library()?.menuMusic, "menu music")), ("gameplay music", () => Music(Library()?.gameplayMusic, "gameplay music")),
            };
            const int Columns = 4;
            int rows = (sounds.Length + Columns - 1) / Columns;
            for (int i = 0; i < sounds.Length; i++)
            {
                float x = 0.03f + (i % Columns) * 0.235f, top = 0.50f - (i / Columns) * (0.48f / rows);
                Button(safe.transform, sounds[i].name, new Vector2(x, top - 0.48f / rows + 0.012f), new Vector2(x + 0.22f, top), sounds[i].play);
            }
            Refresh();
        }

        static SfxLibrary Library() => AudioManager.Instance != null ? AudioManager.Instance.Library : null;
        static AudioClip MusicClip() { var m = AudioManager.Instance != null ? AudioManager.Instance.GetComponent<MusicPlayer>() : null; return m != null ? m.Clip : null; }

        void StopTestLoop() { if (_loop != 0) _audio.StopLoop(_loop, 0.1f); _loop = 0; }

        void Started(AudioClip clip, string name) { _last = clip; _lastName = name; _peak = 0f; Refresh(); }

        void One(SfxId id) { StopTestLoop(); _audio.PlaySfx(id, 0.8f); Started(Library()?.Get(id), id.ToString()); }

        void Loop(SfxId id) { StopTestLoop(); _loop = _audio.PlayLoop(id, 0.8f); _loopLeft = LoopSeconds; Started(Library()?.Get(id), id.ToString()); }

        void Music(AudioClip clip, string name)
        {
            StopTestLoop();
            if (clip != null) { _audio.PlayMusic(clip); _musicChanged = true; }
            Started(clip, clip != null ? name : name + " (no track)");
        }

        void Update()
        {
            if (_loop != 0 && (_loopLeft -= Time.unscaledDeltaTime) <= 0f) StopTestLoop();
            var source = SourceOf(_last);
            if (source != null)
            {
                source.GetOutputData(_samples, 0);
                foreach (float v in _samples) _peak = Mathf.Max(_peak, Mathf.Abs(v));
            }
            if ((_refresh -= Time.unscaledDeltaTime) <= 0f) Refresh();
        }

        static AudioSource SourceOf(AudioClip clip)
        {
            if (clip == null || AudioManager.Instance == null) return null;
            foreach (var s in AudioManager.Instance.GetComponentsInChildren<AudioSource>()) if (s.clip == clip && s.isPlaying) return s;
            return null;
        }

        void Refresh()
        {
            _refresh = 0.25f;
            var manager = AudioManager.Instance;
            int voices = 0;
            if (manager != null) foreach (var s in manager.GetComponentsInChildren<AudioSource>()) if (s.gameObject != manager.gameObject && s.isPlaying) voices++;
            int listeners = 0;
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude)) if (l.isActiveAndEnabled) listeners++;
            var music = MusicClip();
            var source = SourceOf(_last);
            _text.Clear();
            _text.Append("SOUND TEST\nAudioManager: ").Append(manager != null ? "yes" : "NO").Append("     AudioListeners: ").Append(listeners)
                 .Append("\nSound: ").Append(_settings.SoundOn ? "on" : "OFF").Append("     Music: ").Append(_settings.MusicOn ? "on" : "OFF")
                 .Append("     Master volume: ").Append(_settings.MasterVolume.ToString("0.00"))
                 .Append("\nActive voices: ").Append(voices).Append(" / ").Append(AudioManager.MaxVoices)
                 .Append("\nMusic: ").Append(music != null ? music.name : "none")
                 .Append("\nLast: ").Append(_lastName);
            if (_last != null)
                _text.Append("     data: ").Append(_last.loadState).Append("     playing: ").Append(source != null ? "yes, volume " + source.volume.ToString("0.00") : "no")
                     .Append("     output: ").Append(_peak.ToString("0.000"));
            _status.text = _text.ToString();
            _adStatus.text = Ads.Service != null ? Ads.Service.StatusText() : "ADS     no ad service (an ID in AdsConfig is empty or wrong)";
        }

        public void Close()
        {
            StopTestLoop();
            if (_musicChanged) { if (_musicBefore != null) _audio.PlayMusic(_musicBefore); else _audio.StopMusic(); }
            gameObject.SetActive(false);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            if (_clicks != null) _clicks.enabled = true;
            if (_wasPaused && GamePauseState.Paused) _audio.SetPaused(true);
            if (Current == this) { Current = null; Ads.PanelOpen = false; }
        }

        static RectTransform Box(string name, Transform parent, Color color, Vector2 min, Vector2 max)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image)); go.transform.SetParent(parent, false);
            go.GetComponent<Image>().color = color;
            var rt = (RectTransform)go.transform; rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return rt;
        }

        static TextMeshProUGUI Label(Transform parent, string text, float size, TextAlignmentOptions align, Vector2 min, Vector2 max)
        {
            var go = new GameObject("Text", typeof(RectTransform)); go.transform.SetParent(parent, false);
            var t = go.AddComponent<TextMeshProUGUI>(); t.text = text; t.fontSize = size; t.alignment = align; t.color = Color.white; t.raycastTarget = false;
            var rt = t.rectTransform; rt.anchorMin = min; rt.anchorMax = max; rt.offsetMin = rt.offsetMax = Vector2.zero;
            return t;
        }

        static void Button(Transform parent, string text, Vector2 min, Vector2 max, Action clicked)
        {
            var rt = Box(text, parent, new Color(0.2f, 0.35f, 0.55f, 1f), min, max);
            var b = rt.gameObject.AddComponent<Button>();
            b.onClick.AddListener(() => clicked());
            Label(rt, text, 32f, TextAlignmentOptions.Center, Vector2.zero, Vector2.one);
        }
    }
}
#endif
