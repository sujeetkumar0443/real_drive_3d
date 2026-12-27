using RealDrive.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Full-screen screen background: a picture from the <see cref="BackgroundLibrary"/> drawn "aspect fill" (cover: scaled until it fills the area, overflow cropped by a RectMask2D, centred, never stretched or letterboxed),
    /// a dark overlay (<see cref="overlayAlpha"/>) and a soft vignette on top so panels and text stay readable. Three UI Images, laid out only when the size or a setting changes (no per-frame work, no camera).
    /// <see cref="backgroundSprite"/> is the replaceable override and wins over the library. With no sprite at all the fallback (the theme's navy gradient) is stretched instead.
    /// </summary>
    [RequireComponent(typeof(RectTransform))]
    public sealed class UIBackground : MonoBehaviour
    {
        public const float DefaultOverlayAlpha = 0.35f;

        [Tooltip("Which library picture to show.")] public BackgroundId id = BackgroundId.SharedRoad;
        [Tooltip("Optional override: when set it is shown instead of the library picture.")] public Sprite backgroundSprite;
        [Range(0f, 1f), Tooltip("Alpha of the black overlay above the picture.")] public float overlayAlpha = DefaultOverlayAlpha;
        [Range(0f, 1f), Tooltip("Strength of the edge vignette (0 = off).")] public float vignetteStrength = 1f;
        [Range(0f, 0.4f), Tooltip("Shifts the sharp picture right by this fraction of the width (0 = off). A dark enlarged copy fills the strip on the left and a soft gradient hides the seam.")] public float horizontalShift = 0f;
        [SerializeField] Image picture, overlay, vignette, fill, seam;
        [SerializeField] Sprite fallbackSprite;

        public Image Picture => picture;
        public Image Overlay => overlay;
        public Image Vignette => vignette;
        public Image Fill => fill;
        public Image Seam => seam;
        public RectTransform PictureRect => picture != null ? picture.rectTransform : null;

        /// <summary>The sprite that is shown: override, else the library picture, else null (the fallback is then used).</summary>
        public Sprite ResolveSprite() => backgroundSprite != null ? backgroundSprite : BackgroundLibrary.Get(id);

        /// <summary>Size at which a picture of `aspect` (width / height) covers `area` exactly on one axis and overflows on the other.</summary>
        public static Vector2 CoverSize(Vector2 area, float aspect)
        {
            if (aspect <= 0f || area.x <= 0f || area.y <= 0f) return area;
            return area.x / area.y > aspect ? new Vector2(area.x, area.x / aspect) : new Vector2(area.y * aspect, area.y);
        }

        /// <summary>Builds the three children under `parent` (a full-screen rect) and applies the library picture.</summary>
        public static UIBackground Build(Transform parent, BackgroundId id, Sprite fallback, string name = "Background", float horizontalShift = 0f)
        {
            var root = UiFactory.CreateRect(name, parent); UiFactory.Stretch(root);
            root.gameObject.AddComponent<RectMask2D>();
            var ui = root.gameObject.AddComponent<UIBackground>();
            ui.id = id; ui.fallbackSprite = fallback; ui.horizontalShift = horizontalShift;
            ui.fill = UiFactory.CreateImage("Fill", root, new Color(0.1f, 0.1f, 0.12f, 1f)); ui.fill.raycastTarget = false; ui.fill.preserveAspect = false;
            var fr = ui.fill.rectTransform; fr.anchorMin = fr.anchorMax = new Vector2(0.5f, 0.5f); fr.pivot = new Vector2(0.5f, 0.5f);
            ui.picture = UiFactory.CreateImage("Picture", root, Color.white); ui.picture.raycastTarget = false; ui.picture.preserveAspect = false;
            var pr = ui.picture.rectTransform; pr.anchorMin = pr.anchorMax = new Vector2(0.5f, 0.5f); pr.pivot = new Vector2(0.5f, 0.5f); pr.anchoredPosition = Vector2.zero;
            ui.seam = UiFactory.CreateImage("Seam", root, new Color(0f, 0f, 0.02f, 0.9f)); ui.seam.raycastTarget = false;
            var sr = ui.seam.rectTransform; sr.anchorMin = sr.anchorMax = new Vector2(0.5f, 0.5f); sr.pivot = new Vector2(0f, 0.5f);
            var art = MenuArt.Load(); ui.seam.sprite = art != null ? art.edgeFade : null;
            ui.overlay = UiFactory.CreateImage("Overlay", root, new Color(0f, 0f, 0f, DefaultOverlayAlpha)); UiFactory.Stretch(ui.overlay.rectTransform); ui.overlay.raycastTarget = false;
            ui.vignette = UiFactory.CreateImage("Vignette", root, Color.black); UiFactory.Stretch(ui.vignette.rectTransform); ui.vignette.raycastTarget = false;
            var lib = BackgroundLibrary.Load(); ui.vignette.sprite = lib != null ? lib.vignette : null;
            ui.Apply();
            return ui;
        }

        /// <summary>Re-reads the sprite and settings and lays the picture out for the current size.</summary>
        public void Apply()
        {
            if (picture == null) return;
            var s = ResolveSprite();
            bool cover = s != null;
            if (!cover) s = fallbackSprite;
            picture.sprite = s; picture.enabled = s != null;
            if (overlay != null) { var c = overlay.color; c.a = Mathf.Clamp01(overlayAlpha); overlay.color = c; overlay.enabled = overlayAlpha > 0f; }
            if (vignette != null) { var c = vignette.color; c.a = Mathf.Clamp01(vignetteStrength); vignette.color = c; vignette.enabled = vignetteStrength > 0f && vignette.sprite != null; }
            Layout(((RectTransform)transform).rect.size, cover);
        }

        void Layout(Vector2 area, bool cover)
        {
            if (picture == null || area.x <= 0f || area.y <= 0f) return;
            var pr = picture.rectTransform;
            Vector2 size = cover && picture.sprite != null ? CoverSize(area, picture.sprite.rect.width / picture.sprite.rect.height) : area;
            if (pr.sizeDelta != size) pr.sizeDelta = size;
            float shift = cover ? horizontalShift * area.x : 0f;
            pr.anchoredPosition = new Vector2(shift, 0f);
            bool shifted = shift > 0.5f && picture.sprite != null;
            if (fill != null)
            {
                fill.enabled = shifted; fill.sprite = picture.sprite;
                if (shifted) { var fr = fill.rectTransform; fr.sizeDelta = size * 1.5f; fr.anchoredPosition = new Vector2(-area.x * 0.2f, 0f); }
            }
            if (seam != null)
            {
                seam.enabled = shifted && seam.sprite != null;
                if (seam.enabled) { var sr = seam.rectTransform; sr.sizeDelta = new Vector2(area.x * 0.14f, area.y); sr.anchoredPosition = new Vector2(shift - size.x * 0.5f, 0f); }
            }
        }

        void OnEnable() { Apply(); }
        void OnRectTransformDimensionsChange() { if (isActiveAndEnabled) Apply(); }
        void OnValidate()
        {
#if UNITY_EDITOR
            UnityEditor.EditorApplication.delayCall += () => { if (this != null) Apply(); };   // not inside OnValidate: Layout resizes RectTransforms (SendMessage is illegal there)
#endif
        }
    }
}


