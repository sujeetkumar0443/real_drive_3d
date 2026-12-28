using System;
using RealDrive.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Flow step 13: how the Settings screen is opened. Menu SETTINGS loads the Settings scene through Loading (BACK = Main Menu). Pause SETTINGS puts the same <see cref="SettingsScreen"/> prefab on its own canvas above the Pause overlay
    /// (<see cref="OpenOverlay"/>); the Pause screen is hidden meanwhile and BACK / Android Back closes the panel and shows Pause again. Nothing here runs per frame.
    /// </summary>
    public static class SettingsFlow
    {
        public const string PrefabResource = "SettingsPanel";
        public const int OverlaySortingOrder = 70;   // above the Pause overlay (60)
        public const string LinkNotSet = "LINK NOT SET YET", PageNotOpened = "PAGE COULD NOT BE OPENED", StoreNotOpened = "PLAY STORE COULD NOT BE OPENED";

        /// <summary>PRIVACY (Main Menu) and PRIVACY POLICY (Settings): the owner's page in the browser, or a short toast when it cannot be opened.</summary>
        public static void OpenPrivacy(ToastView toast) { if (!AppLinks.OpenPrivacy()) toast.Show(string.IsNullOrEmpty(AppLinks.PrivacyUrl) ? LinkNotSet : PageNotOpened); }
        /// <summary>RATE US (Main Menu and Settings, also from Pause): the store page, or a short toast when it cannot be opened.</summary>
        public static void OpenRate(ToastView toast) { if (!AppLinks.OpenRate()) toast.Show(StoreNotOpened); }

        /// <summary>Creates the panel for the overlay (replaced by tests). Default: the prefab in Resources.</summary>
        public static Func<Transform, SettingsScreen> Factory = DefaultFactory;

        static GameObject _canvas; static SettingsScreen _screen;
        public static bool OverlayOpen => _screen != null;
        public static SettingsScreen Overlay => _screen;

        public static void Reset() { CloseOverlay(false); Factory = DefaultFactory; }

        /// <summary>Main Menu SETTINGS: Settings scene through Loading.</summary>
        public static bool OpenFromMenu(ISceneLoader loader) => LoadingFlow.Go(loader, SceneNames.Settings);

        static SettingsScreen DefaultFactory(Transform parent)
        {
            var prefab = Resources.Load<GameObject>(PrefabResource);
            if (prefab == null) return null;
            return UnityEngine.Object.Instantiate(prefab, parent, false).GetComponent<SettingsScreen>();
        }

        /// <summary>Pause SETTINGS: false when the pause is not open or the panel cannot be created; true (no second copy) when it is already open.</summary>
        public static bool OpenOverlay()
        {
            if (!PauseFlow.IsOpen) return false;
            if (_screen != null) return true;
            var settings = PauseFlow.Settings; if (settings == null) return false;

            var go = new GameObject("SettingsOverlayCanvas", typeof(RectTransform), typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
            var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = OverlaySortingOrder;
            var sc = go.GetComponent<CanvasScaler>(); sc.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize; sc.referenceResolution = new Vector2(1920, 1080); sc.matchWidthOrHeight = 0.5f;
            var screen = Factory?.Invoke(go.transform);
            if (screen == null) { DestroyObj(go); return false; }

            _canvas = go; _screen = screen;
            PauseFlow.Overlay?.Suspend();
            screen.Bind(settings, null, SettingsMode.Overlay);
            return true;
        }

        /// <summary>BACK / Android Back in overlay mode: removes the panel and shows Pause again. False when it was not open.</summary>
        public static bool CloseOverlay() => CloseOverlay(true);

        static bool CloseOverlay(bool showPause)
        {
            if (_screen == null && _canvas == null) return false;
            var closing = _screen; _screen = null;
            if (closing != null) closing.Discard();   // every way out except SAVE drops the changes
            DestroyObj(_canvas); _canvas = null;
            if (showPause && PauseFlow.IsOpen) PauseFlow.Overlay?.Resume();
            return true;
        }

        static void DestroyObj(GameObject g) { if (g == null) return; if (Application.isPlaying) UnityEngine.Object.Destroy(g); else UnityEngine.Object.DestroyImmediate(g); }
    }
}
