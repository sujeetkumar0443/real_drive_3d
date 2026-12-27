using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.Core
{
    /// <summary>
    /// PROMPT_65: the ONE ad service. Registered in <see cref="GameServices"/>, so it survives every scene change. Order: consent, SDK start, load. The game never waits for any of it.
    /// SDK callbacks are only queued (they may come from another thread) and handled in <see cref="Tick"/> on the main thread. One object per format for the whole game: screens only move, show and hide it.
    /// While a full-screen ad is open the game time stands still and the sound is off; afterwards both get exactly the values from before.
    /// </summary>
    public sealed class AdsService : IAdsService, IAdEvents, ITickable, IDisposable
    {
        public const string SaveKey = "ads";
        /// <summary>Safety times, in seconds of running game: until an opened ad must report that it is on the screen; after the player is back in the game without a close message; the longest any ad may hold the game.</summary>
        public const float DisplayTimeout = 5f, ReturnTimeout = 3f, LongestAd = 90f;
        /// <summary>How long a reward may come after the close message.</summary>
        public const float RewardGrace = 3f;
        /// <summary>Taps right after an ad was closed belong to the ad, not to the screen behind it.</summary>
        public const float InputPause = 0.3f;
        /// <summary>No video after this time: the screens stop saying "loading". Loading goes on behind it.</summary>
        public const float SlowVideo = 30f;
        static readonly float[] Backoff = { 10f, 20f, 40f, 60f };

        /// <summary>UTC seconds. Tests replace it.</summary>
        public Func<double> Clock = () => (DateTime.UtcNow - new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalSeconds;
        /// <summary>A quiet menu is open, so the consent form may appear. Never over Splash, Loading, the privacy popup or while driving.</summary>
        public Func<bool> MenuOpen = DefaultMenuOpen;
        /// <summary>One line for every full-screen decision: where an ad opened, where it was skipped and why.</summary>
        public event Action<AdPlacement, AdDecision> Decided;

        sealed class Loader { public bool loading, ready, failed; public int failures; public float retryIn = -1f; public string error; }
        sealed class FullScreen
        {
            public AdFormat format; public AdPlacement placement; public bool displayed, closed, rewarded, returned; public float age, sinceReturn, sinceClose;
            public Func<bool> proceed; public Action onRewarded, onFailed;
        }
        struct Message { public AdEvent e; public AdFormat f; public string info; }
        struct View { public object owner; public Vector2 centre, size, shownCentre; public bool shown; }

        readonly AdsConfig _config; readonly IAdProvider _provider; readonly IConsentProvider _consent; readonly ISaveService _save;
        readonly Loader[] _load = { new Loader(), new Loader(), new Loader(), new Loader() };
        readonly View[] _views = new View[2];
        readonly object _lock = new object(); readonly List<Message> _inbox = new List<Message>(8), _work = new List<Message>(8); volatile bool _hasMail;
        readonly InterstitialPolicy _policy;

        FullScreen _full; bool _frozen, _pauseBefore; float _scaleBefore, _volumeBefore;
        bool _begun, _started, _starting, _asking, _formOpen, _formTried, _hold; float _startRetry = -1f, _askRetry = -1f, _inputPause, _formAge, _formReturn = -1f; int _startFailures, _askFailures;
        float _noVideoFor; string _startError, _consentState = "not asked yet";

        public InterstitialPolicy Policy => _policy;
        public bool IsTest => _provider.IsTest;
        public bool Started => _started;
        public bool FullScreenOpen => _full != null && !_full.closed;
        public bool InputBlocked => FullScreenOpen || _formOpen || _inputPause > 0f;
        public bool RewardedReady => _started && _load[(int)AdFormat.Rewarded].ready && _provider.IsReady(AdFormat.Rewarded);
        public bool RewardedFailed => _load[(int)AdFormat.Rewarded].failed || _startFailures > 0 || _askFailures > 0 || _noVideoFor > SlowVideo;
        public bool IsOn(AdPlacement p) => _config.IsOn(p);

        public AdsService(AdsConfig config, IAdProvider provider, IConsentProvider consent, ISaveService save)
        {
            _config = config ?? throw new ArgumentNullException(nameof(config)); _provider = provider ?? throw new ArgumentNullException(nameof(provider)); _consent = consent; _save = save;
            InterstitialPolicy.State state = null; save?.TryLoad(SaveKey, out state); _policy = new InterstitialPolicy(config, state);
            SceneManager.sceneLoaded += OnSceneLoaded; Application.focusChanged += OnFocus;
        }

        static bool DefaultMenuOpen()
        {
            string s = SceneManager.GetActiveScene().name;
            return !SceneNames.IsWorld(s) && s != SceneNames.Splash && s != SceneNames.Loading && s != SceneNames.Privacy && s != SceneNames.Bootstrap && LoadingIdle();
        }
        static bool LoadingIdle() => GameServices.Instance == null || !GameServices.Instance.TryGet(out ISceneLoader l) || !l.IsLoading;

        // ------------------------------------------------------------------ start: consent, SDK, ads
        /// <summary>Asks for consent and starts the SDK as soon as that is allowed. Returns at once. Until this call the service touches neither SDK (PROMPT_69: it comes after ACCEPT, see <see cref="PrivacyGate"/>); a second call does nothing.</summary>
        public void Begin() { if (_begun) return; _begun = true; if (_consent == null) StartProvider(); else AskConsent(); }

        void AskConsent()
        {
            if (_asking) return; _asking = true;
            Safe("consent", () => _consent.Request(ok => { _asking = false; if (ok) _askFailures = 0; else if (!_consent.CanRequestAds) _askRetry = Next(ref _askFailures); ConsentSeen(ok ? "answered" : "question failed"); AfterConsent(); }), () => { _asking = false; _askRetry = Next(ref _askFailures); ConsentSeen("question failed"); });
            AfterConsent();   // allowed since an earlier start: do not wait for the answer
        }

        void ConsentSeen(string what) { _consentState = what + (_consent.CanRequestAds ? ", ads allowed" : ", ads NOT allowed") + (_consent.FormRequired ? ", form needed" : ""); AdLog.Line("consent: " + _consentState); }

        void AfterConsent() { if (_consent.CanRequestAds) StartProvider(); Ads.RaiseChanged(); }

        void StartProvider()
        {
            if (_started || _starting) return; _starting = true;
            Safe("start", () => _provider.Initialize(this), () => Post(AdEvent.InitFailed, AdFormat.Mrec, "exception"));
        }

        static float Next(ref int failures) => Backoff[Mathf.Min(failures++, Backoff.Length - 1)];

        static void Safe(string what, Action action, Action failed)
        {
            try { action(); } catch (Exception e) { Debug.LogWarning("[Ads] " + what + ": " + e.Message); failed?.Invoke(); }
        }

        void Load(AdFormat f)
        {
            var l = _load[(int)f]; if (l.loading) return; l.loading = true; l.retryIn = -1f;
            Safe("load " + f, () => _provider.Load(f), () => Post(AdEvent.LoadFailed, f, "exception"));
        }

        // ------------------------------------------------------------------ callbacks
        public void Post(AdEvent e, AdFormat format, string info = null) { lock (_lock) { _inbox.Add(new Message { e = e, f = format, info = info }); _hasMail = true; } }

        void Drain()
        {
            if (!_hasMail) return;
            lock (_lock) { _work.AddRange(_inbox); _inbox.Clear(); _hasMail = false; }
            for (int i = 0; i < _work.Count; i++) Handle(_work[i]);
            _work.Clear(); Ads.RaiseChanged();
        }

        void Handle(Message m)
        {
            var l = _load[(int)m.f];
            switch (m.e)
            {
                case AdEvent.Initialized: if (_started) return; _starting = false; _started = true; _startFailures = 0; _startError = null; AdLog.Line("LevelPlay start: ok"); for (int i = 0; i < 4; i++) Load((AdFormat)i); break;
                case AdEvent.InitFailed: if (_started) return; _starting = false; _startRetry = Next(ref _startFailures); _startError = AdLog.OneLine(m.info); AdLog.Line("LevelPlay start: failed: " + _startError); break;
                case AdEvent.Loaded: l.loading = false; l.ready = true; l.failed = false; l.failures = 0; l.retryIn = -1f; l.error = null; AdLog.Line("load " + m.f + ": ok"); break;
                case AdEvent.LoadFailed:
                    l.error = AdLog.OneLine(m.info); AdLog.Line("load " + m.f + ": failed: " + l.error);
                    l.loading = false; if (l.ready && m.f <= AdFormat.Banner) return;   // a failed refresh: the SDK keeps the old picture and tries again itself
                    l.ready = false; l.failed = true; l.retryIn = Next(ref l.failures); break;
                case AdEvent.Displayed:
                    if (m.f <= AdFormat.Banner) return;
                    if (_full == null) { _full = new FullScreen { format = m.f }; Freeze(); }   // it came after the safety time: the screen has gone on, but time and sound stop until it is closed
                    if (_full.format != m.f) return;
                    _full.displayed = true; _full.age = 0f; _policy.FullScreenSeen(Clock()); if (_full.proceed != null && _full.placement == AdPlacement.LevelResult) _policy.ResultAdShown(); SaveState(); break;
                case AdEvent.DisplayFailed: if (_full != null && _full.format == m.f && !_full.closed) { Debug.Log("[Ads] could not open " + m.f + ": " + m.info); End(); } break;
                case AdEvent.Rewarded: if (_full != null && _full.format == m.f) { _full.rewarded = true; if (_full.closed) End(); } break;
                case AdEvent.Closed: if (_full != null && _full.format == m.f && !_full.closed) Close(); break;
            }
        }

        // ------------------------------------------------------------------ full-screen ads
        public void GameFinished() { _policy.GameFinished(); SaveState(); }
        void SaveState() => _save?.Save(SaveKey, _policy.Saved);

        public bool Through(AdPlacement p, Func<bool> proceed, bool firstStart = true)
        {
            if (_full != null || _formOpen) return false;   // one ad for one press
            var d = _policy.Decide(p, Clock(), Ready(AdFormat.Interstitial), firstStart, Ads.FreeRoamSeconds, false);
            Debug.Log("[Ads] " + p + ": " + d); Decided?.Invoke(p, d);
            if (d != AdDecision.Show) return proceed();
            return Open(new FullScreen { format = AdFormat.Interstitial, placement = p, proceed = proceed });
        }

        bool Ready(AdFormat f) { if (!_started || !_load[(int)f].ready) return false; try { return _provider.IsReady(f); } catch (Exception e) { Debug.LogWarning("[Ads] " + e.Message); return false; } }

        public bool ShowRewarded(AdPlacement p, Action onRewarded, Action onFailed)
        {
            if (_full != null || _formOpen) return false;
            if (!_config.IsOn(p) || !Ready(AdFormat.Rewarded)) { onFailed?.Invoke(); return false; }
            Debug.Log("[Ads] " + p + ": " + AdDecision.Show); Decided?.Invoke(p, AdDecision.Show);
            return Open(new FullScreen { format = AdFormat.Rewarded, placement = p, onRewarded = onRewarded, onFailed = onFailed });
        }

        bool Open(FullScreen f)
        {
            _full = f; _hold = true; HideViews(); Freeze(); _load[(int)f.format].ready = false;
            bool ok = false; Safe("show " + f.format, () => ok = _provider.Show(f.format), null);
            if (ok) return true;
            return End();
        }

        void Freeze()
        {
            if (_frozen) return; _frozen = true;
            _scaleBefore = Time.timeScale; _pauseBefore = AudioListener.pause; _volumeBefore = AudioListener.volume;
            Time.timeScale = 0f; AudioListener.pause = true; AudioListener.volume = 0f;
        }

        void Unfreeze() { if (!_frozen) return; _frozen = false; Time.timeScale = _scaleBefore; AudioListener.pause = _pauseBefore; AudioListener.volume = _volumeBefore; }

        /// <summary>The ad is gone from the screen. A video without its reward message waits a moment for it, with the game already running again.</summary>
        void Close()
        {
            _full.closed = true; Unfreeze(); _inputPause = InputPause;
            if (_full.displayed) { _policy.FullScreenSeen(Clock()); SaveState(); }
            if (_full.format == AdFormat.Interstitial || _full.rewarded) End();
        }

        /// <summary>The one way out: time and sound back, the next ad loads, and exactly one callback of the caller runs.</summary>
        bool End()
        {
            var f = _full; if (f == null) return false; _full = null; Unfreeze(); if (!f.closed) _inputPause = InputPause;
            if (f.displayed && !f.closed) { _policy.FullScreenSeen(Clock()); SaveState(); }
            if (_started) Load(f.format); _noVideoFor = 0f;
            bool ok = false;
            if (f.proceed != null) { ok = f.proceed(); if (!ok) _hold = false; }   // the wanted screen loads now; its scene lets the square ads show again
            else { _hold = false; if (f.rewarded) f.onRewarded?.Invoke(); else f.onFailed?.Invoke(); }
            Ads.RaiseChanged();
            return ok;
        }

        void OnFocus(bool focus) { if (!focus) return; if (_full != null && _full.displayed) { _full.returned = true; _full.sinceReturn = 0f; } if (_formOpen) _formReturn = 0f; }

        // ------------------------------------------------------------------ square ad and banner
        public bool RequestView(AdFormat format, object owner, Vector2 centre, Vector2 size)
        {
            int i = (int)format; if (i > 1) return false;
            ref var v = ref _views[i]; v.owner = owner; v.centre = centre; v.size = size;
            bool want = _started && _load[i].ready && _full == null && !_formOpen && !_hold && !Ads.PanelOpen;
            if (want && (!v.shown || (v.shownCentre - centre).sqrMagnitude > 1e-6f)) { v.shown = true; v.shownCentre = centre; ShowView(format, centre, size); }
            else if (!want && v.shown) Hide(i);
            return v.shown;
        }

        void ShowView(AdFormat f, Vector2 centre, Vector2 size) { try { _provider.ShowView(f, centre, size); } catch (Exception e) { Debug.LogWarning("[Ads] " + e.Message); } }
        void Hide(int i) { if (!_views[i].shown) return; _views[i].shown = false; try { _provider.HideView((AdFormat)i); } catch (Exception e) { Debug.LogWarning("[Ads] " + e.Message); } }
        void HideViews() { Hide(0); Hide(1); }
        public void ReleaseView(AdFormat format, object owner) { int i = (int)format; if (i > 1 || !ReferenceEquals(_views[i].owner, owner)) return; Hide(i); _views[i].owner = null; }
        void OnSceneLoaded(Scene s, LoadSceneMode m) { if (_full == null) _hold = false; }

        // ------------------------------------------------------------------ privacy, test suite
        public bool PrivacyNeeded => _consent != null && _consent.PrivacyOptionsRequired;
        public void OpenPrivacy() { if (_formOpen || _full != null || !PrivacyNeeded) return; OpenForm(done => _consent.ShowPrivacyOptions(done)); }
        void OpenForm(Action<Action> show) { _formOpen = true; _formAge = 0f; _formReturn = -1f; HideViews(); Safe("form", () => show(FormDone), FormDone); }
        void FormDone() { if (!_formOpen) return; _formOpen = false; _inputPause = InputPause; ConsentSeen("form closed"); AfterConsent(); }

        public bool CanOpenTestSuite => _started && _provider.CanOpenTestSuite;
        public void OpenTestSuite() { if (CanOpenTestSuite) Safe("test suite", _provider.OpenTestSuite, null); }

        public string StatusText()
        {
            var s = new System.Text.StringBuilder("ADS     consent: ").Append(_consent == null ? "not used here" : _consentState).Append("     LevelPlay started: ").Append(IsTest ? "no, drawn test ads of the Editor" : _started ? "yes" : _startError != null ? "no, " + _startError : "no");
            for (int i = 0; i < 4; i++) { var l = _load[i]; s.Append('\n').Append((AdFormat)i).Append(": ").Append(l.ready ? "loaded" : l.error != null ? "last error: " + l.error : l.loading ? "loading" : "not asked yet"); }
            return s.ToString();
        }

        // ------------------------------------------------------------------ every frame
        public void Tick(float dt)
        {
            if (!_begun) return;
            dt = Mathf.Min(dt, 0.5f);   // the first frame after a real ad or a phone call: that time was not spent in the game
            _consent?.Tick(); _provider.Tick(dt); Drain();
            if (_inputPause > 0f) _inputPause -= dt;

            if (_full != null) TickFull(dt);
            if (_load[(int)AdFormat.Rewarded].ready) _noVideoFor = 0f;
            else if (_full == null && _noVideoFor <= SlowVideo && (_noVideoFor += dt) > SlowVideo) Ads.RaiseChanged();
            if (_startRetry >= 0f && (_startRetry -= dt) < 0f) StartProvider();
            if (_askRetry >= 0f && (_askRetry -= dt) < 0f) AskConsent();
            if (_started) for (int i = 0; i < 4; i++) if (_load[i].retryIn >= 0f && (_load[i].retryIn -= dt) < 0f) Load((AdFormat)i);
            if (_consent == null) return;
            if (_formOpen) { _formAge += dt; if (_formReturn >= 0f) _formReturn += dt; if (_formReturn > ReturnTimeout) FormDone(); }   // the player is back in the game and the form never answered
            else if (!_formTried && !_asking && _full == null && _consent.FormRequired && MenuOpen()) { _formTried = true; OpenForm(done => _consent.ShowFormIfRequired(done)); }   // once per start
        }

        void TickFull(float dt)
        {
            var f = _full; f.age += dt;
            if (f.closed) { f.sinceClose += dt; if (f.sinceClose > RewardGrace) End(); return; }
            if (!f.displayed) { if (f.age > DisplayTimeout) { Debug.Log("[Ads] " + f.format + " did not open in time"); End(); } return; }
            if (f.returned) f.sinceReturn += dt;
            if (f.sinceReturn > ReturnTimeout || f.age > LongestAd) { Debug.Log("[Ads] " + f.format + ": the close message never came"); End(); }
        }

        public void Dispose()
        {
            SceneManager.sceneLoaded -= OnSceneLoaded; Application.focusChanged -= OnFocus;
            _full = null; Unfreeze(); Safe("dispose", _provider.Dispose, null);
            if (ReferenceEquals(Ads.Service, this)) Ads.Service = null;
        }
    }
}
