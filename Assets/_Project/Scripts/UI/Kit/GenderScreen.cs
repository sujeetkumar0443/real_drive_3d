using RealDrive.Core;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.UI
{
    /// <summary>
    /// Screen 4: pick the driver's gender (MALE / FEMALE). Nothing is pre-selected. CONTINUE is always active: it saves the chosen card, or like SKIP a random gender with its first character when none is chosen, and goes to the main menu through Loading.
    /// Opened from EDIT on the profile screen (<see cref="ProfileFlow.EditId"/>) it changes that driver and returns there (no SKIP).
    /// BACK (only when opened right after creating a driver) returns to the profile screen. Foreground only: the background is the replaceable <see cref="UIScreen.backgroundSprite"/>.
    /// </summary>
    public sealed class GenderScreen : UIScreen
    {
        public RectTransform titleBanner;
        public GenderCardView[] cards = new GenderCardView[2];
        public UIButton continueButton, backButton, skipButton;
        [Tooltip("Title, cards, CONTINUE and SKIP: the block to the right of the square ad.")] public RectTransform content;
        public AdSlot adSlot;
        public DesignFit fit;

        // ---- reference layout (1920x1080, top-left origin). The square ad leaves 1000 units: the block is scaled so that both cards fit beside it.
        public const float ContentScale = 0.79f;
        public static readonly Vector2 AdPosition = new Vector2(20f, 110f), BlockTop = new Vector2(1450f, 195f), BackPosition = new Vector2(160f, 955f);

        ProfileService _profiles;
        ISceneLoader _loader;
        Gender _selected;
        bool _bound, _wired;

        public Gender Selected => _selected;
        public bool BackVisible => backButton != null && backButton.gameObject.activeSelf;

        public static GenderScreen Build(UITheme t, Transform parent)
        {
            var root = UiFactory.CreateRect("GenderScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var screen = root.gameObject.AddComponent<GenderScreen>();

            screen.BindBackground(UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient));
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();

            Vector2 tl = new Vector2(0f, 1f), top = new Vector2(0.5f, 1f), mid = new Vector2(0.5f, 0.5f);
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); screen.fit = layout.gameObject.AddComponent<DesignFit>();
            var design = UiFactory.CreateRect("Design", layout); UiFactory.Place(design, top, top, Vector2.zero, new Vector2(1920f, 1080f)); screen.fit.targets = new[] { design };
            screen.adSlot = AdSlot.Build(t, design, AdSlotType.MediumRectangle, AdPlacement.MrecGender);
            UiFactory.Place(screen.adSlot.Rect, tl, tl, new Vector2(AdPosition.x, -AdPosition.y), AdSlot.MediumRectangleSize);
            var content = UiFactory.CreateRect("Content", design); UiFactory.Place(content, tl, top, new Vector2(BlockTop.x, -BlockTop.y), new Vector2(1100f, 1060f)); content.localScale = new Vector3(ContentScale, ContentScale, 1f);
            screen.content = content; safe = content;

            screen.titleBanner = KitFactory.TitleBanner(t, safe, "SELECT GENDER", "CHOOSE YOUR DRIVER");
            UiFactory.Place(screen.titleBanner, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1000, 190));

            var genders = new[] { Gender.Male, Gender.Female };
            for (int i = 0; i < 2; i++)
            {
                var card = GenderCardView.Build(t, safe, genders[i]);
                UiFactory.Place((RectTransform)card.transform, top, mid, new Vector2((i - 0.5f) * 580f, -568f), new Vector2(GenderCardView.Width, GenderCardView.Height));
                screen.cards[i] = card;
            }

            screen.continueButton = KitFactory.Button(t, "Continue", safe, "CONTINUE", ButtonVariant.Green, new Vector2(430, t.buttonHeight));
            UiFactory.Place((RectTransform)screen.continueButton.transform, top, mid, new Vector2(0f, -994f), new Vector2(430, t.buttonHeight));
            screen.skipButton = KitFactory.Button(t, "Skip", safe, "SKIP", ButtonVariant.Blue, new Vector2(220f, 84f), UiIcon.None, null, false);
            UiFactory.Place((RectTransform)screen.skipButton.transform, top, mid, new Vector2(380f, -994f), new Vector2(220f, 84f));

            screen.backButton = KitFactory.Button(t, "Back", design, "BACK", ButtonVariant.Red, new Vector2(270, t.buttonHeight), UiIcon.Back, null, false);
            UiFactory.Place((RectTransform)screen.backButton.transform, tl, mid, new Vector2(BackPosition.x + 270f * 0.5f * ContentScale, -BackPosition.y - t.buttonHeight * 0.5f * ContentScale), new Vector2(270, t.buttonHeight));
            var small = UiFactory.CreateRect("BackBlock", design); UiFactory.Stretch(small); var bt = (RectTransform)screen.backButton.transform; var at = bt.anchoredPosition; UiFactory.Place(small, tl, mid, at, bt.sizeDelta); small.localScale = content.localScale;   // the button animates its own scale
            bt.SetParent(small, false); UiFactory.Place(bt, mid, mid, Vector2.zero, small.sizeDelta);
            return screen;
        }

        public void Bind(ProfileService profiles, ISceneLoader loader)
        {
            _profiles = profiles; _loader = loader; _bound = true;
            var target = Target; _selected = target != null ? target.gender : Gender.Unset;   // normally Unset: nothing is pre-selected
            var look = target != null ? new DriverLook(target.gender, target.characterIndex) : new DriverLook(Gender.Unset, 0); var lib = CharacterLibrary.Load();
            foreach (var c in cards) c.SetLibrary(lib, c.gender == look.gender ? look.index : 0);   // the saved look is shown on the saved gender's card
            Wire(); Refresh();
        }

        bool Editing => _profiles != null && _profiles.Get(ProfileFlow.EditId) != null;
        /// <summary>The driver this screen changes: the edited one, else the current one.</summary>
        ProfileEntry Target => _profiles == null ? null : Editing ? _profiles.Get(ProfileFlow.EditId) : _profiles.Current;

        void Wire()
        {
            if (_wired) return; _wired = true;
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i]; card.selectArea.onClick.AddListener(() => Select(card.gender));
                card.prevButton.Clicked += () => card.Browse(-1);
                card.nextButton.Clicked += () => card.Browse(+1);
            }
            continueButton.Clicked += () => Continue(); skipButton.Clicked += () => Skip();
            backButton.Clicked += () => GoBack();
        }

        void Start()
        {
            if (!_bound)
            {
                var gs = GameServices.Instance;
                if (gs == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }
                gs.TryGet(out ISceneLoader loader);
                var profiles = gs.Get<ProfileService>();
                if (!profiles.HasCurrent && profiles.Get(ProfileFlow.EditId) == null) { LoadingFlow.Go(loader, SceneNames.Profile); return; }   // no driver chosen: nothing to set a gender on
                Bind(profiles, loader);
            }
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        public void Refresh()
        {
            var cur = Target;
            var colour = ProfileFlow.ColorFor(cur != null ? cur.colorIndex : 0);
            foreach (var c in cards) { c.SetColor(colour); c.SetSelected(c.gender == _selected); }
            backButton.gameObject.SetActive(GenderFlow.OpenedFromCreate || Editing); skipButton.gameObject.SetActive(!Editing);
        }

        public override void OnShown() { Refresh(); }

        public GenderCardView CardFor(Gender g) { foreach (var c in cards) if (c.gender == g) return c; return cards[0]; }

        public void Select(Gender g) { if (g == Gender.Unset) return; _selected = g; Refresh(); }

        /// <summary>CONTINUE: save the chosen gender and look; without a choice the same as SKIP.</summary>
        public bool Continue() => _selected == Gender.Unset ? Leave(DriverDefaults.RandomGender(), 0, true) : Leave(_selected, CardFor(_selected).lookIndex, true);

        /// <summary>SKIP: a random gender with its first character.</summary>
        public bool Skip() => Leave(DriverDefaults.RandomGender(), 0, false);

        /// <summary>Saves on the driver, then the main menu (through Loading), or the profile screen when a driver is edited.</summary>
        bool Leave(Gender gender, int look, bool adAllowed)
        {
            var target = Target; if (target == null || !_profiles.SetLook(target.id, gender, look)) return false;
            GenderFlow.OpenedFromCreate = false;
            bool editing = Editing; string next = editing ? SceneNames.Profile : SceneNames.MainMenu;
            return adAllowed ? Ads.Through(AdPlacement.GenderDone, () => LoadingFlow.Go(_loader, next), !editing && !ProfileFlow.OpenedFromMenu) : LoadingFlow.Go(_loader, next);   // the full-screen ad belongs to CONTINUE on the first start only
        }

        public bool GoBack()
        {
            if (!BackVisible) return false;
            GenderFlow.OpenedFromCreate = false;
            return LoadingFlow.Go(_loader, SceneNames.Profile);
        }

        /// <summary>Android back = BACK when visible, otherwise ignored (consumed so the app does not close).</summary>
        public override bool OnBack() { GoBack(); return true; }
    }
}
