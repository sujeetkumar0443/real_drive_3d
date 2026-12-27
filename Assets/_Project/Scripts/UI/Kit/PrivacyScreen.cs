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
    /// ACCEPT saves and goes on, CLOSE and Android Back close the game and save nothing, READ PRIVACY POLICY opens the page in the browser. Approved picture: Documentation/Art69/privacy_popup.jpg (1920x1080); all positions are measured there.
    /// </summary>
    public sealed class PrivacyScreen : UIScreen
    {
        public const string Title = "PRIVACY POLICY", Welcome = "WELCOME TO REAL DRIVE 3D!", Link = "READ PRIVACY POLICY", NoInternet = "NO INTERNET CONNECTION",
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

        /// <param name="edge">Font material with the dark edge of the approved picture (made by the editor builder and saved in the prefab); null = the plain font.</param>
        public static PrivacyScreen Build(UITheme t, Transform parent, Material edge = null)
        {
            var root = UiFactory.CreateRect("PrivacyScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var s = root.gameObject.AddComponent<PrivacyScreen>();
            var bg = UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient); bg.Overlay.color = Dark; bg.overlayAlpha = Dark.a; s.BindBackground(bg);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); s.fit = layout.gameObject.AddComponent<DesignFit>(); s.fit.design = Block;

            var mid = new Vector2(0.5f, 0.5f);
            s.popup = UiFactory.CreateRect("Popup", layout); UiFactory.Place(s.popup, mid, mid, Vector2.zero, Block); s.fit.targets = new[] { s.popup };
            void At(Component c, float x, float y, float w, float h) => UiFactory.Place((RectTransform)c.transform, mid, mid, new Vector2(x - 960f, 540f - y), new Vector2(w, h));   // centre in the picture, y down

            At(KitFactory.Panel(t, "Panel", s.popup, new Vector2(1118f, 728f)), 960f, 555f, 1118f, 728f);
            At(KitFactory.Banner(t, "TitlePlate", s.popup, new Vector2(698f, 112f)), 960f, 194f, 698f, 112f);
            s.titleText = KitFactory.Text(t, "Title", s.popup, Title, 51, TextAlignmentOptions.Center, true); At(s.titleText, 960f, 192f, 600f, 80f);
            s.shield = UiFactory.CreateImage("Shield", s.popup, Color.white); s.shield.sprite = IconLibrary.Get(IconId.Shield); s.shield.preserveAspect = true; s.shield.raycastTarget = false; At(s.shield, 960f, 365f, 151f, 151f);
            s.welcomeText = KitFactory.Text(t, "Welcome", s.popup, Welcome, 44, TextAlignmentOptions.Center, true); At(s.welcomeText, 960f, 490f, 1000f, 64f);
            s.bodyText = KitFactory.Text(t, "Body", s.popup, Body, 27, TextAlignmentOptions.Center, false, new Color(0.72f, 0.82f, 0.98f)); s.bodyText.fontStyle = FontStyles.UpperCase; s.bodyText.lineSpacing = 35f; At(s.bodyText, 960f, 594f, 1040f, 130f);

            var hit = UiFactory.CreateImage("ReadPolicy", s.popup, new Color(0f, 0f, 0f, 0f)); hit.raycastTarget = true; At(hit, 960f, 703f, LinkSize.x, LinkSize.y);
            s.linkButton = hit.gameObject.AddComponent<Button>(); s.linkButton.targetGraphic = hit; s.linkButton.transition = Selectable.Transition.None;
            s.linkText = KitFactory.Text(t, "LinkText", hit.transform, Link, 30, TextAlignmentOptions.Center, true, t.cyan); UiFactory.Place(s.linkText.rectTransform, mid, mid, new Vector2(0f, 5f), new Vector2(460f, 44f));
            var line = UiFactory.CreateImage("Underline", hit.transform, t.cyan); line.raycastTarget = false; UiFactory.Place(line.rectTransform, mid, mid, new Vector2(0f, -13f), new Vector2(349f, 3f));

            s.closeButton = KitFactory.Button(t, "Close", s.popup, "CLOSE", ButtonVariant.Red, new Vector2(358f, 112f), UiIcon.Close, null, false); At(s.closeButton, 660f, 818f, 358f, 112f); Face(s.closeButton, -73f, 28f, 42f, 180f, 39);
            s.acceptButton = KitFactory.Button(t, "Accept", s.popup, "ACCEPT", ButtonVariant.Green, new Vector2(559f, 112f), UiIcon.Check); At(s.acceptButton, 1160f, 818f, 559f, 112f); Face(s.acceptButton, -101f, 30f, 42f, 260f, 48);

            if (edge != null) foreach (var x in new[] { s.titleText, s.welcomeText, s.linkText, s.closeButton.label, s.acceptButton.label }) x.fontSharedMaterial = edge;

            s.toast = ToastView.Build(t, layout); UiFactory.Place((RectTransform)s.toast.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 24f), new Vector2(760f, 96f));   // under the buttons, over everything
            return s;
        }

        /// <summary>Icon and label side by side around the middle of the button, as in the picture.</summary>
        static void Face(UIButton b, float iconX, float labelX, float icon, float width, int size)
        {
            var mid = new Vector2(0.5f, 0.5f);
            UiFactory.Place(b.icon.rectTransform, mid, mid, new Vector2(iconX, 2f), new Vector2(icon, icon)); UiFactory.Place(b.label.rectTransform, mid, mid, new Vector2(labelX, 2f), new Vector2(width, 70f));
            b.label.enableAutoSizing = false; b.label.fontSize = size;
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