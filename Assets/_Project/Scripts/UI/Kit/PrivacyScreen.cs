using System;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// PROMPT_69: the PRIVACY POLICY popup of the first start, in its own small scene between Loading and the first screen, so nothing of the next screen exists behind it.
    /// ACCEPT saves and goes on, CLOSE and Android Back close the game and save nothing, READ PRIVACY POLICY opens the page in the browser. Look and places: layout_10 (PROMPT_76).
    /// </summary>
    public sealed class PrivacyScreen : UIScreen
    {
        public const string Title = "PRIVACY POLICY", Welcome = "WELCOME TO OPEN CITY TAXI!", Link = "READ PRIVACY POLICY", NoInternet = "NO INTERNET CONNECTION",
            Body = "PLEASE READ OUR PRIVACY POLICY BEFORE YOU START.\nTHE ADS AND ANALYTICS SERVICES IN THIS GAME\nMAY COLLECT DEVICE DATA, SUCH AS YOUR ADVERTISING ID.";
        /// <summary>The block that must fit: panel and title plate with a little air. Smaller than 1920x1080, so the popup keeps its size on 4:3 tablets too.</summary>
        public static readonly Vector2 Block = new Vector2(1160f, 850f);
        /// <summary>Touch area of the link. Higher than the 90 of the rule, because the popup may be scaled down a little on very wide phones.</summary>
        public static readonly Vector2 LinkSize = new Vector2(480f, 104f);
        static readonly Color Dark = new Color(0.012f, 0.022f, 0.045f, 0.82f);   // much darker than on the other screens, as approved

        public DesignFit fit; public RectTransform popup;
        public TextMeshProUGUI titleText, welcomeText, bodyText, linkText;
        public Image shield; public Button linkButton; public UIButton closeButton, acceptButton; public ToastView toast;

        PrivacyGate _gate; ISceneLoader _loader; Func<string> _next; bool _bound, _wired, _leaving;

        /// <summary>The phone has a network (Unity only looks at the phone's own state, nothing is sent). Tests replace it.</summary>
        public static Func<bool> Online = DefaultOnline;
        public static bool DefaultOnline() => Application.internetReachability != NetworkReachability.NotReachable;

        /// <summary>ACCEPT was pressed and the next screen is loading.</summary>
        public bool Leaving => _leaving;

        public static PrivacyScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("PrivacyScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<PrivacyScreen>();
            var fx = root.gameObject.AddComponent<SlantFx>();
            var bg = UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient); bg.Overlay.color = Dark; bg.overlayAlpha = Dark.a; s.BindBackground(bg);
            bg.gameObject.AddComponent<SlantZoom>().background = bg;
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>(); s.fit.design = Block;

            var mid = new Vector2(0.5f, 0.5f);
            s.popup = UiFactory.CreateRect("Popup", layout); UiFactory.Place(s.popup, mid, mid, Vector2.zero, Block); s.fit.targets = new[] { s.popup };
            var box = SlantDialog.Box(art, "Panel", s.popup, Vector2.zero, new Vector2(860f, 664f) * SlantKit.U).rectTransform;

            s.titleText = SlantDialog.Title(art, box, Title, 30f, 28f, 800f, 72f, 64f);
            s.shield = SlantKit.Icon("Shield", box, art.iconShield, 382f, 118f, 96f, 106f);
            s.welcomeText = SlantDialog.Line(art, "Welcome", box, Welcome, 30f, 248f, 800f, 50f, 40f, Color.white, 1f);
            s.bodyText = SlantDialog.Line(art, "Body", box, Body, 30f, 318f, 800f, 128f, 26f, SlantDialog.Pale, 1f);
            s.bodyText.enableAutoSizing = false; s.bodyText.lineSpacing = 34f;

            var hit = UiFactory.CreateImage("ReadPolicy", box, new Color(0f, 0f, 0f, 0f)); hit.raycastTarget = true;
            UiFactory.Place(hit.rectTransform, new Vector2(0f, 1f), mid, new Vector2(430f, -487f) * SlantKit.U, LinkSize);
            s.linkButton = hit.gameObject.AddComponent<Button>(); s.linkButton.targetGraphic = hit; s.linkButton.transition = Selectable.Transition.None;
            s.linkText = SlantKit.Text(art, "LinkText", hit.transform, Link, SlantWeight.Bold, 28f, SlantKit.Gold, TextAlignmentOptions.Center, 2f); UiFactory.Place(s.linkText.rectTransform, mid, mid, new Vector2(0f, 4f), new Vector2(460f, 44f));
            var line = SlantKit.Pic("Underline", hit.transform, null, SlantKit.Gold); UiFactory.Place(line.rectTransform, mid, mid, new Vector2(0f, -18f), new Vector2(312f, 3f));

            s.closeButton = SlantDialog.Button(art, "Close", box, "CLOSE", SlantDialog.Look.Dark, 70f, 548f, 300f, 82f, 42f, art.iconCross);
            s.acceptButton = SlantDialog.Button(art, "Accept", box, "ACCEPT", SlantDialog.Look.Gold, 400f, 548f, 390f, 82f, 42f, art.iconCheck);
            SlantDialog.Shine(t, art, s.acceptButton);

            // the popup rises from below; its buttons take no taps before it is there
            var rise = SlantPage.Layer("Rise", s.popup); box.SetParent(rise, false);
            SlantResult.Enter(fx, rise, 0.15f, 0f, -64f);

            s.toast = ToastView.Build(t, layout); UiFactory.Place((RectTransform)s.toast.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 12f), new Vector2(760f, 76f));   // under the buttons, over everything
            SlantKit.Finish(fx, 0.3f);
            return s;
        }

        /// <param name="next">Asked after ACCEPT for the scene to go on with.</param>
        public void Bind(PrivacyGate gate, ISceneLoader loader, Func<string> next)
        {
            _gate = gate; _loader = loader; _next = next; _bound = true;
            if (_wired) return; _wired = true;
            acceptButton.Clicked += Accept; closeButton.Clicked += Close; linkButton.onClick.AddListener(Read);
        }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }
                gs.TryGet(out PrivacyGate gate); gs.TryGet(out ISceneLoader loader);
                Bind(gate, loader, SplashFlow.FirstScene);
            }
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        /// <summary>ACCEPT: saved at once, then the waiting services start and the next screen loads. The buttons are locked first, so a double tap counts once.</summary>
        void Accept()
        {
            if (_leaving) return;
            Lock(true);
            _gate?.Accept();
            if (_loader == null || !_loader.Load(_next())) Lock(false);   // the loader was busy: the player can press again (the answer is already saved)
        }

        void Lock(bool on) { _leaving = on; acceptButton.Interactable = closeButton.Interactable = linkButton.interactable = !on; }

        /// <summary>CLOSE: the game ends and nothing is saved, so the popup returns at the next start.</summary>
        void Close() { if (!_leaving) MainMenuFlow.Quit?.Invoke(); }

        void Read() { if (_leaving) return; if (Online()) SettingsFlow.OpenPrivacy(toast); else toast.Show(NoInternet); }   // without internet the browser would only show its own error page

        /// <summary>Android Back is CLOSE. After ACCEPT it does nothing.</summary>
        public override bool OnBack() { Close(); return true; }
    }
}