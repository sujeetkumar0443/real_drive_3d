using RealDrive.Core;
using TMPro;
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

        // 1920x1080, top-left origin. The square ad never moves; everything else lies to its right.
        public static readonly Vector2 AdPosition = new Vector2(20f, 110f), BackPosition = new Vector2(112f, 955f);

        ProfileService _profiles;
        ISceneLoader _loader;
        Gender _selected;
        bool _bound, _wired;

        public Gender Selected => _selected;
        public bool BackVisible => backButton != null && backButton.gameObject.activeSelf;

        public static GenderScreen Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var root = UiFactory.CreateRect("GenderScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var screen = root.gameObject.AddComponent<GenderScreen>();
            var fx = root.gameObject.AddComponent<SlantFx>();

            var back = UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient); screen.BindBackground(back);
            back.gameObject.AddComponent<SlantZoom>().background = back;
            SlantDialog.Dim(root, SlantDialog.Shade);
            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();

            Vector2 tl = new Vector2(0f, 1f), top = new Vector2(0.5f, 1f), mid = new Vector2(0.5f, 0.5f);
            var layout = UiFactory.CreateRect("Layout", safe); UiFactory.Stretch(layout); screen.fit = layout.gameObject.AddComponent<DesignFit>();
            var design = UiFactory.CreateRect("Design", layout); UiFactory.Place(design, top, top, Vector2.zero, new Vector2(1920f, 1080f)); screen.fit.targets = new[] { design };
            screen.adSlot = AdSlot.Build(t, design, AdSlotType.MediumRectangle, AdPlacement.MrecGender);
            UiFactory.Place(screen.adSlot.Rect, tl, tl, new Vector2(AdPosition.x, -AdPosition.y), AdSlot.MediumRectangleSize);
            SlantResult.FrameAd(art, screen.adSlot);
            var content = SlantPage.Layer("Content", design); screen.content = content;

            screen.titleBanner = UiFactory.CreateRect("Title", content); SlantKit.Put(screen.titleBanner, 811f, 44f, 700f, 104f);
            var title = SlantKit.MetalTitle(art, "Text", screen.titleBanner, "SELECT GENDER", 64f, 0.8f); title.alignment = TextAlignmentOptions.Center; SlantKit.Put(title.rectTransform, 0f, 0f, 700f, 72f);
            SlantDialog.Line(art, "Subtitle", screen.titleBanner, "CHOOSE YOUR DRIVER", 0f, 76f, 700f, 28f, 20f, SlantKit.Gold, 5f);

            var genders = new[] { Gender.Male, Gender.Female };
            for (int i = 0; i < 2; i++)
            {
                var card = GenderCardView.Build(t, content, genders[i]);
                UiFactory.Place((RectTransform)card.transform, tl, mid, new Vector2((981f + i * 360f) * SlantKit.U, -400f * SlantKit.U), new Vector2(GenderCardView.Width, GenderCardView.Height));
                screen.cards[i] = card;
            }

            screen.continueButton = SlantDialog.Button(art, "Continue", content, "CONTINUE", SlantDialog.Look.Gold, 816f, 708f, 400f, 84f, 42f, art.iconChevrons, true);
            screen.skipButton = SlantDialog.Button(art, "Skip", content, "SKIP", SlantDialog.Look.Dark, 1236f, 708f, 150f, 84f, 36f);
            SlantDialog.Shine(t, art, screen.continueButton);
            SlantResult.Enter(fx, content, 0.15f, 240f, 0f);

            // BACK stays below the ad: its own block, so it slides from the left without moving the ad
            var block = SlantPage.Layer("BackBlock", design);
            screen.backButton = SlantDialog.Button(art, "Back", block, "BACK", SlantDialog.Look.Dark, BackPosition.x / SlantKit.U, BackPosition.y / SlantKit.U, 220f, 84f, 36f, art.iconLeft);
            SlantResult.Enter(fx, block, 0.3f, -120f, 0f);
            SlantKit.Finish(fx, 0.3f);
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
