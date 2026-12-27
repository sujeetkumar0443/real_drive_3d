using RealDrive.Core;
using RealDrive.Levels;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace RealDrive.UI
{
    /// <summary>
    /// Screen 3: choose or create one of 3 driver profiles. Foreground only (title, three cards, BACK, create and delete dialogs); the background is the replaceable <see cref="UIScreen.backgroundSprite"/>.
    /// Data comes from <see cref="ProfileService"/> (index) and one <see cref="ProgressStore"/> per profile (coins, level). EDIT on a card changes name, colour, country and gender of that driver. PLAY makes the profile current and loads the main menu through Loading.
    /// </summary>
    public sealed class ProfileScreen : UIScreen
    {
        public RectTransform titleBanner;
        public ProfileCardView[] cards = new ProfileCardView[ProfileService.MaxProfiles];
        public UIButton backButton;
        public CreateProfileDialog createDialog;
        public PopupDialog deleteDialog;

        ProfileService _profiles;
        ISaveService _save;
        ISceneLoader _loader;
        int _selected, _pendingDelete;
        bool _bound;

        public int SelectedId => _selected;
        public bool BackVisible => backButton != null && backButton.gameObject.activeSelf;
        public bool DialogOpen => (createDialog != null && createDialog.IsOpen) || (deleteDialog != null && deleteDialog.gameObject.activeSelf);

        /// <summary>BACK exists only when the screen was opened from the menu/settings AND a profile is chosen (first launch: the player must pick or create one).</summary>
        public static bool ShouldShowBack(bool openedFromMenu, bool hasCurrentProfile) => openedFromMenu && hasCurrentProfile;

        // ------------------------------------------------------------------ build
        public static ProfileScreen Build(UITheme t, Transform parent)
        {
            var root = UiFactory.CreateRect("ProfileScreen", parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<CanvasGroup>();
            var screen = root.gameObject.AddComponent<ProfileScreen>();

            screen.BindBackground(UIBackground.Build(root, BackgroundId.SharedRoad, t.backgroundGradient));

            var safe = UiFactory.CreateRect("SafeArea", root); UiFactory.Stretch(safe); safe.gameObject.AddComponent<SafeAreaFitter>();

            screen.titleBanner = KitFactory.TitleBanner(t, safe, "SELECT PROFILE", "PICK A DRIVER");
            UiFactory.Place(screen.titleBanner, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(1000, 190));

            var c = new Vector2(0.5f, 0.5f);
            for (int i = 0; i < ProfileService.MaxProfiles; i++)
            {
                var card = ProfileCardView.Build(t, safe, i + 1);
                UiFactory.Place((RectTransform)card.transform, c, c, new Vector2((i - 1) * 540f, -45f), new Vector2(ProfileCardView.Width, ProfileCardView.Height));
                screen.cards[i] = card;
            }

            screen.backButton = KitFactory.Button(t, "Back", safe, "BACK", ButtonVariant.Red, new Vector2(270, t.buttonHeight), UiIcon.Back, null, false);
            UiFactory.Place((RectTransform)screen.backButton.transform, Vector2.zero, Vector2.zero, new Vector2(40, 34), new Vector2(270, t.buttonHeight));

            screen.createDialog = CreateProfileDialog.Build(t, root);
            screen.deleteDialog = KitFactory.CreatePopup(t, root);
            return screen;
        }

        // ------------------------------------------------------------------ binding
        /// <summary>Connects the screen to the services (done by Start from GameServices; tests and stills pass their own).</summary>
        public void Bind(ProfileService profiles, ISaveService save, ISceneLoader loader)
        {
            _profiles = profiles; _save = save; _loader = loader; _bound = true;
            Wire();
            _selected = profiles.HasCurrent ? profiles.CurrentId : FirstFilledId();
            Refresh();
            int edited = ProfileFlow.EditId; ProfileFlow.EditId = 0;   // back from changing the country or the gender: the EDIT dialog again, with the new value
            if (profiles.Get(edited) != null) { Select(edited); OpenEdit(edited); }
        }

        void Start()
        {
            if (!_bound)
            {
                if (GameServices.Instance == null) { SceneManager.LoadScene(SceneNames.Bootstrap); return; }   // opened directly in the editor: go through Bootstrap so services exist
                var gs = GameServices.Instance; gs.TryGet(out ISaveService save); gs.TryGet(out ISceneLoader loader);
                Bind(gs.Get<ProfileService>(), save, loader);
            }
            UiFactory.EnsureEventSystem();
            var mgr = FindAnyObjectByType<UIScreenManager>();
            if (mgr != null && mgr.Count == 0) mgr.Push(this, true);
        }

        bool _wired;
        /// <summary>Connects the buttons (once). Listeners are not saved in the prefab, so this runs at runtime.</summary>
        void Wire()
        {
            if (_wired) return; _wired = true;
            for (int i = 0; i < cards.Length; i++) WireCard(cards[i]);
            backButton.Clicked += () => GoBack();
        }

        void WireCard(ProfileCardView card)
        {
            int slot = card.slot;
            card.playButton.Clicked += () => Play(slot);
            card.deleteButton.Clicked += () => RequestDelete(slot); card.editButton.Clicked += () => OpenEdit(slot);
            card.createButton.Clicked += OpenCreate;
            card.selectArea.onClick.AddListener(() => { if (card.IsFilled) Select(slot); else OpenCreate(); });
        }

        int FirstFilledId() { foreach (var p in _profiles.Profiles) return p.id; return 0; }

        // ------------------------------------------------------------------ view
        public void Refresh()
        {
            if (_profiles == null) return;
            if (_profiles.Get(_selected) == null) _selected = _profiles.HasCurrent ? _profiles.CurrentId : FirstFilledId();
            for (int i = 0; i < cards.Length; i++)
            {
                var card = cards[i]; var p = _profiles.Get(card.slot);
                if (p == null) card.SetEmpty();
                else
                {
                    var store = new ProgressStore(_save, ProfileService.ProgressKey(p.id));
                    card.SetFilled(p.name, 1 + store.CompletedLevels(), store.Coins, p.colorIndex);
                }
                card.SetSelected(p != null && p.id == _selected);
                card.createButton.Interactable = _profiles.CanCreate;
            }
            backButton.gameObject.SetActive(ShouldShowBack(ProfileFlow.OpenedFromMenu, _profiles.HasCurrent));
        }

        public override void OnShown() { Refresh(); }

        // ------------------------------------------------------------------ actions
        public void Select(int id) { if (_profiles.Get(id) == null) return; _selected = id; Refresh(); }

        /// <summary>PLAY: make the profile current and go to the main menu (through Loading).</summary>
        public bool Play(int id)
        {
            if (!_profiles.Select(id)) return false;
            _selected = id; GenderFlow.OpenedFromCreate = false;
            return LoadingFlow.Go(_loader, ProfileFlow.SceneAfterPlay(_profiles.Get(id)));
        }

        public void OpenCreate()
        {
            if (!_profiles.CanCreate || DialogOpen) return;
            createDialog.Open(OnCreateConfirmed, 0);
        }

        /// <summary>EDIT on a driver card: name, avatar colour, country and gender of this driver.</summary>
        public void OpenEdit(int id)
        {
            var p = _profiles.Get(id); if (p == null || DialogOpen) return;
            createDialog.OpenEdit(p, (name, color) => SaveEdit(id, name, color), scene =>
            {
                ProfileFlow.EditId = id; GenderFlow.OpenedFromCreate = false;
                LoadingFlow.Go(_loader, scene);
            });
        }

        /// <summary>An empty name keeps the old one.</summary>
        void SaveEdit(int id, string name, int color) { _profiles.SetNameAndColor(id, name.Length > 0 ? name : _profiles.Get(id).name, color); Refresh(); }

        /// <summary>`name` is empty after SKIP or CONFIRM without a name: the driver gets a random one.</summary>
        void OnCreateConfirmed(string name, int color)
        {
            var e = _profiles.Create(name.Length > 0 ? name : DriverDefaults.RandomName(_profiles), color, out _);
            if (e == null) return;
            _selected = e.id; Refresh();
            ProfileFlow.AfterCreate?.Invoke(e);   // next prompt: gender selection hooks in here
        }

        public void RequestDelete(int id)
        {
            if (_profiles.Get(id) == null || DialogOpen) return;
            _pendingDelete = id;
            deleteDialog.Show("DELETE THIS DRIVER?", "PROGRESS WILL BE LOST.", () => { _profiles.Delete(_pendingDelete); _pendingDelete = 0; Refresh(); }, () => _pendingDelete = 0);
        }

        public bool GoBack()
        {
            if (!BackVisible) return false;
            return LoadingFlow.Go(_loader, SceneNames.MainMenu);
        }

        /// <summary>Android back: close a dialog if one is open, else BACK; on first launch it does nothing (always consumed, so the app never closes from here).</summary>
        public override bool OnBack()
        {
            if (createDialog != null && createDialog.IsOpen) { createDialog.Close(); return true; }
            if (deleteDialog != null && deleteDialog.gameObject.activeSelf) { deleteDialog.Hide(); _pendingDelete = 0; return true; }
            GoBack();
            return true;
        }
    }
}
