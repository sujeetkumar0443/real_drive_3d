using RealDrive.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.Audio
{
    /// <summary>
    /// The one audio manager. Lives on the services root (survives scene loads) and owns a fixed pool of <see cref="MaxVoices"/> AudioSources; no source is ever created per event.
    /// Master volume drives AudioListener.volume; the Sound switch and effect volume scale every voice, the Music switch and volume the music player. Changes apply at once.
    /// When the pool is full the least important voice is taken (distant traffic first), or the new sound is dropped.
    /// </summary>
    public sealed class AudioManager : MonoBehaviour, IAudioService
    {
        public const int MaxVoices = 12;
        public const float AmbienceVolume = 0.25f, DuckedEngine = 0.35f;
        /// <summary>Keeps the music under the engine and effects: 0.35 at the default music volume of 0.8.</summary>
        public const float MusicLevel = 0.4375f;
        const float DuckSpeed = 1.3f;

        struct Voice
        {
            public AudioSource src;
            public int handle;                 // loops only
            public float baseVolume, remaining, fade, fadeSpeed;
            public bool busy, loop, ui, engine;
            public int priority, order;
        }

        public static AudioManager Instance { get; private set; }

        readonly Voice[] _voices = new Voice[MaxVoices];
        readonly bool[] _warned = new bool[System.Enum.GetValues(typeof(SfxId)).Length];
        IGameSettings _settings;
        SfxLibrary _library;
        MusicPlayer _music;
        AudioListener _listener;
        bool _paused, _screenDuck;
        float _duck = 1f;
        int _nextHandle = 1, _order, _ambience;

        public bool DriveActive { get; private set; }
        public float EngineDuck => _duck;
        public SfxLibrary Library => _library;

        public void Initialize(IGameSettings settings, SfxLibrary library = null)
        {
            if (Instance != null && Instance != this) { Debug.LogWarning("[AudioManager] Duplicate destroyed."); Destroy(this); return; }
            Instance = this;
            _settings = settings;
            _library = library != null ? library : Resources.Load<SfxLibrary>(SfxLibrary.ResourceName);
            if (_library == null) Debug.LogWarning("[AudioManager] Sound library missing (Real Drive > Audio > Set Up Sounds); the game will be silent.");
            for (int i = 0; i < MaxVoices; i++)
            {
                var go = new GameObject("Voice" + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                _voices[i].src = s;
            }
            _music = gameObject.AddComponent<MusicPlayer>();
            _settings.Changed += Apply;
            if (Application.isPlaying)
            {
                SceneManager.sceneLoaded += OnSceneLoaded;
                OnSceneLoaded(SceneManager.GetActiveScene(), LoadSceneMode.Single);
            }
            Apply();
        }

        void OnDestroy()
        {
            if (_settings != null) _settings.Changed -= Apply;
            SceneManager.sceneLoaded -= OnSceneLoaded;
            if (Instance == this) Instance = null;
        }

        void OnDisable() => AudioListener.pause = false;

        void OnSceneLoaded(Scene scene, LoadSceneMode mode)
        {
            bool driving = SceneNames.IsWorld(scene.name);
            if (!driving) EndDrive();
            EnsureOneListener();
            if (scene.name != SceneNames.Loading && _library != null) _music.Play(driving ? _library.gameplayMusic : _library.menuMusic);
        }

        /// <summary>Most menu scenes have no listener of their own: ours is on exactly while the scene has no enabled one.</summary>
        void EnsureOneListener()
        {
            bool sceneHasOne = false;
            // the search also returns disabled components, so both our own and switched-off ones are skipped here
            foreach (var l in FindObjectsByType<AudioListener>(FindObjectsInactive.Exclude))
                if (l != _listener && l.enabled) { sceneHasOne = true; break; }
            if (_listener == null && !sceneHasOne) _listener = gameObject.AddComponent<AudioListener>();
            if (_listener != null) _listener.enabled = !sceneHasOne;
        }

        // ------------------------------------------------------------------ settings

        void Apply()
        {
            AudioListener.volume = _settings.MasterVolume;
            _music.SetVolume(GetBusVolume(AudioBus.Music) * MusicLevel);
            for (int i = 0; i < MaxVoices; i++) ApplyVolume(i);
        }

        public float GetEffectiveVolume(AudioBus bus) => _settings.MasterVolume * GetBusVolume(bus);

        /// <summary>Bus volume with the switches applied: Sound off = sfx 0, Music off = music 0.</summary>
        public float GetBusVolume(AudioBus bus) => bus == AudioBus.Music ? (_settings.MusicOn ? _settings.MusicVolume : 0f) : (_settings.SoundOn ? _settings.SfxVolume : 0f);

        void ApplyVolume(int i)
        {
            ref var v = ref _voices[i];
            if (v.busy) v.src.volume = v.baseVolume * v.fade * GetBusVolume(AudioBus.Sfx) * (v.engine ? _duck : 1f);
        }

        // ------------------------------------------------------------------ pause / duck

        public void SetPaused(bool paused)
        {
            _paused = paused;
            AudioListener.pause = paused;
            if (paused) _duck = DuckedEngine;   // on resume the engine swells back up
            for (int i = 0; i < MaxVoices; i++) ApplyVolume(i);
        }

        public void SetEngineDuck(bool duck) => _screenDuck = duck;

        // ------------------------------------------------------------------ drive session

        public void BeginDrive()
        {
            if (DriveActive) return;
            DriveActive = true;
            PlaySfx(SfxId.EngineStart, 0.8f);
            _ambience = PlayLoop(SfxId.CityAmbience, AmbienceVolume);
        }

        public void EndDrive()
        {
            if (!DriveActive) return;
            DriveActive = false;
            for (int i = 0; i < MaxVoices; i++) if (_voices[i].busy && _voices[i].loop) StopLoop(_voices[i].handle, 0.15f);
            _ambience = 0;
            PlaySfx(SfxId.EngineStop, 0.8f);
        }

        // ------------------------------------------------------------------ playing

        public void PlaySfx(SfxId id, float volume = 1f, float pitch = 1f)
        {
            var clip = Clip(id);
            if (clip != null) OneShot(clip, volume, pitch, Priority(id), IsUi(id));
        }

        public void PlayOneShot(AudioClip clip, float volume = 1f)
        {
            if (clip != null) OneShot(clip, volume, 1f, 3, true);
        }

        void OneShot(AudioClip clip, float volume, float pitch, int priority, bool ui)
        {
            int i = Take(priority);
            if (i < 0) return;
            Play(i, clip, volume, pitch, priority, ui, false, false, 0f);
            _voices[i].remaining = clip.length / Mathf.Max(0.1f, pitch);
        }

        public int PlayLoop(SfxId id, float volume, float pitch = 1f, float spatialBlend = 0f)
        {
            var clip = Clip(id);
            if (clip == null) return 0;
            bool traffic = spatialBlend > 0f;
            int priority = traffic ? 1 : Priority(id);
            int i = Take(priority);
            if (i < 0) return 0;
            bool engine = id == SfxId.EngineIdle || id == SfxId.EngineLow || id == SfxId.EngineMid || id == SfxId.EngineHigh;
            Play(i, clip, volume, pitch, priority, false, true, engine, spatialBlend);
            _voices[i].handle = _nextHandle++;
            return _voices[i].handle;
        }

        void Play(int i, AudioClip clip, float volume, float pitch, int priority, bool ui, bool loop, bool engine, float spatialBlend)
        {
            ref var v = ref _voices[i];
            v.src.Stop();
            v.busy = true; v.loop = loop; v.ui = ui; v.engine = engine; v.priority = priority; v.order = ++_order;
            v.handle = 0; v.baseVolume = Mathf.Clamp01(volume); v.fade = 1f; v.fadeSpeed = 0f; v.remaining = 0f;
            var s = v.src;
            s.clip = clip; s.loop = loop; s.pitch = pitch; s.ignoreListenerPause = ui;
            s.spatialBlend = spatialBlend; s.dopplerLevel = 0f;
            s.rolloffMode = AudioRolloffMode.Linear; s.minDistance = 4f; s.maxDistance = 45f;
            s.transform.localPosition = Vector3.zero;
            ApplyVolume(i);
            s.Play();
        }

        /// <summary>A free voice, else the oldest of the least important ones: a loop only for something more important, a one-shot for something at least as important.</summary>
        int Take(int priority)
        {
            int best = -1;
            for (int i = 0; i < MaxVoices; i++)
            {
                ref var v = ref _voices[i];
                if (v.src == null) return -1;
                if (!v.busy) return i;
                if (v.loop ? v.priority >= priority : v.priority > priority) continue;
                if (best < 0 || v.priority < _voices[best].priority || v.priority == _voices[best].priority && v.order < _voices[best].order) best = i;
            }
            return best;
        }

        int Find(int handle)
        {
            if (handle > 0) for (int i = 0; i < MaxVoices; i++) if (_voices[i].busy && _voices[i].handle == handle) return i;
            return -1;
        }

        public bool SetLoop(int handle, float volume, float pitch)
        {
            int i = Find(handle);
            if (i < 0 || _voices[i].fadeSpeed > 0f) return false;
            _voices[i].baseVolume = Mathf.Clamp01(volume);
            _voices[i].src.pitch = pitch;
            ApplyVolume(i);
            return true;
        }

        public void SetLoopPosition(int handle, Vector3 position)
        {
            int i = Find(handle);
            if (i >= 0) _voices[i].src.transform.position = position;
        }

        public void StopLoop(int handle, float fadeSeconds = 0f)
        {
            int i = Find(handle);
            if (i < 0) return;
            if (fadeSeconds <= 0f) Free(i);
            else if (_voices[i].fadeSpeed <= 0f) _voices[i].fadeSpeed = 1f / fadeSeconds;
        }

        void Free(int i)
        {
            ref var v = ref _voices[i];
            v.busy = false; v.handle = 0;
            v.src.Stop();
        }

        public void PlayMusic(AudioClip clip) { if (clip != null) _music.Play(clip); }
        public void StopMusic() => _music.Play(null);

        // ------------------------------------------------------------------ per frame

        void Update() => Tick(Time.unscaledDeltaTime);

        public void Tick(float dt)
        {
            long t0 = AudioCpu.Begin();
            float target = _paused || _screenDuck ? DuckedEngine : 1f;
            bool ducking = !_paused && !Mathf.Approximately(_duck, target);
            if (ducking) _duck = Mathf.MoveTowards(_duck, target, DuckSpeed * dt);
            for (int i = 0; i < MaxVoices; i++)
            {
                ref var v = ref _voices[i];
                if (!v.busy || _paused && !v.ui) continue;
                if (v.fadeSpeed > 0f)
                {
                    v.fade -= v.fadeSpeed * dt;
                    if (v.fade <= 0f) { Free(i); continue; }
                    ApplyVolume(i);
                }
                else if (ducking && v.engine) ApplyVolume(i);
                if (!v.loop && (v.remaining -= dt) <= 0f) Free(i);
            }
            _music.Tick(dt);
            AudioCpu.End(t0); AudioCpu.Frame();
        }

        // ------------------------------------------------------------------ clips

        AudioClip Clip(SfxId id)
        {
            var clip = _library != null ? _library.Get(id) : null;
            if (clip == null && _library != null && id >= SfxId.UiBack && id <= SfxId.UiClose) clip = _library.Get(SfxId.UiClick);   // a missing interface sound falls back to the click
            if (clip == null && !_warned[(int)id]) { _warned[(int)id] = true; Debug.LogWarning("[AudioManager] No clip for " + id + "."); }
            return clip;
        }

        /// <summary>Sounds that also play while the pause screen holds the game audio.</summary>
        static bool IsUi(SfxId id) => id == SfxId.UiClick || id >= SfxId.UiBack && id <= SfxId.UiClose || id == SfxId.Coin || id == SfxId.LevelComplete || id == SfxId.LevelFailed;

        static int Priority(SfxId id)
        {
            switch (id)
            {
                case SfxId.EngineIdle: case SfxId.EngineLow: case SfxId.EngineMid: case SfxId.EngineHigh: return 6;
                case SfxId.LevelComplete: case SfxId.LevelFailed: case SfxId.EngineStart: case SfxId.EngineStop: return 5;
                case SfxId.Skid: case SfxId.HornShort: case SfxId.HornLong: case SfxId.Crash: case SfxId.Coin: case SfxId.PassengerPickup: return 4;
                case SfxId.RoadWind: return 2;
                case SfxId.GearShift: case SfxId.Handbrake: return 2;
                default: return 3;
            }
        }
    }
}
