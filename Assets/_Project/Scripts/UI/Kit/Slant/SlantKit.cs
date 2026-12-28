using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    public enum SlantWeight { SemiBold, Bold, Black }

    /// <summary>
    /// PROMPT_73: the building blocks of the new look: dark slanted glass panels with a gold top line, gold buttons, metal titles, icons, sweeps. Screens call these from their Build method.
    /// Every place and size is given in the pixels of the approved layouts (1536x864); <see cref="U"/> turns them into the 1920x1080 units of the canvas.
    /// </summary>
    public static class SlantKit
    {
        /// <summary>Layout pixel (1536 wide) to canvas unit (1920 wide).</summary>
        public const float U = 1.25f;
        /// <summary>Slant of a normal glass panel, in layout pixels.</summary>
        public const float Slant = 18f;

        public static readonly Color Gold = Hex(0xffc21a), Ink = Hex(0x15110a), Grey = Hex(0xaeb8c9), Soft = Hex(0xd5dbe6), Light = Hex(0xd3dae6);
        static readonly Vector2 TL = new Vector2(0f, 1f), MID = new Vector2(0.5f, 0.5f);

        public static Color Hex(int rgb, float a = 1f) => new Color((rgb >> 16 & 255) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, a);

        // ------------------------------------------------------------------ placing (layout pixels, measured from a corner of the parent)
        /// <summary>Puts a rect `x`, `y` layout pixels inside the corner `corner` of its parent ((0,1) = top left, (1,0) = bottom right).</summary>
        public static void Put(RectTransform rt, Vector2 corner, float x, float y, float w, float h) =>
            UiFactory.Place(rt, corner, corner, new Vector2(corner.x > 0.5f ? -x : x, corner.y > 0.5f ? -y : y) * U, new Vector2(w, h) * U);
        public static void Put(RectTransform rt, float x, float y, float w, float h) => Put(rt, TL, x, y, w, h);
        /// <summary>Same, but the rect grows from its centre when it is scaled (buttons).</summary>
        public static void PutCentred(RectTransform rt, Vector2 corner, float x, float y, float w, float h)
        {
            Put(rt, corner, x, y, w, h); var p = rt.anchoredPosition + Vector2.Scale(MID - corner, rt.sizeDelta); rt.pivot = MID; rt.anchoredPosition = p;
        }

        // ------------------------------------------------------------------ pictures
        public static Image Pic(string name, Transform parent, Sprite sprite, Color? color = null)
        {
            var im = UiFactory.CreateImage(name, parent, color ?? Color.white); im.sprite = sprite; im.raycastTarget = false; return im;
        }

        /// <summary>Makes an Image a slanted plate: 3-sliced, the slant is `slant` layout pixels wide.</summary>
        public static void Plate(Image im, float slant) { im.type = Image.Type.Sliced; im.fillCenter = true; im.pixelsPerUnitMultiplier = SlantArt.SlantPixels / (slant * U); }

        public static Image Icon(string name, Transform parent, Sprite sprite, float x, float y, float w, float h)
        {
            var im = Pic(name, parent, sprite); im.preserveAspect = true; Put(im.rectTransform, x, y, w, h); return im;
        }

        /// <summary>The thin gold line on the top edge of a glass panel.</summary>
        public static void TopLine(SlantArt art, Transform panel, float slant)
        {
            var im = Pic("TopLine", panel, art.topLine); var r = im.rectTransform; r.anchorMin = TL; r.anchorMax = Vector2.one; r.pivot = TL; r.offsetMin = new Vector2(slant * U, -1.6f); r.offsetMax = Vector2.zero;
        }

        /// <summary>Glass panel (not a button). `sweepStart` below 0 = no light sweep.</summary>
        public static Image Glass(SlantArt art, string name, Transform parent, float slant = Slant, bool dark = false)
        {
            var im = Pic(name, parent, dark ? art.glassDark : art.glass); Plate(im, slant); TopLine(art, im.transform, slant); return im;
        }

        /// <summary>Glass panel that is a button. The touch area is at least <see cref="KitFactory.MinHit"/> units.</summary>
        public static UIButton GlassButton(SlantArt art, string name, Transform parent, Vector2 corner, float x, float y, float w, float h, float slant = Slant)
        {
            var im = Glass(art, name, parent, slant); PutCentred(im.rectTransform, corner, x, y, w, h); return MakeButton(im, slant);
        }

        /// <summary>Turns a plate into a kit button with press animation, click sound and a large enough touch area.</summary>
        public static UIButton MakeButton(Image im, float slant, Sprite disabled = null)
        {
            var b = im.gameObject.AddComponent<UIButton>(); b.SetupSprites(im.sprite, null, disabled); Plate(im, slant);
            var size = im.rectTransform.sizeDelta; float x = Mathf.Max(0f, (KitFactory.MinHit - size.x) * 0.5f), y = Mathf.Max(0f, (KitFactory.MinHit - size.y) * 0.5f);
            im.raycastPadding = new Vector4(-x, -y, -x, -y); return b;
        }

        // ------------------------------------------------------------------ light sweeps
        /// <summary>The light sweep of glass panels and cards. All of them follow the theme's shimmer switch.</summary>
        public static SlantSweep Sweep(UITheme t, Transform panel, float slant, float start, float duration, float width = 90f, float alpha = 0.10f, float period = 4f)
        {
            if (!t.shimmerEnabled) return null;
            var rt = UiFactory.CreateRect("Sweep", panel); UiFactory.Stretch(rt); var s = rt.gameObject.AddComponent<SlantSweep>();
            s.raycastTarget = false; s.color = new Color(1f, 1f, 1f, alpha); s.slant = slant * U; s.width = width * U; s.start = start; s.duration = duration; s.period = period; return s;
        }

        /// <summary>The sweep of a main button: the existing <see cref="UIShimmer"/> (at most four at once, gives way to pop-ups), cut to the plate by a mask child.</summary>
        public static UIShimmer MainSweep(UITheme t, UIButton button, Sprite plate, float slant, float width, float cycle, float seconds, float alpha, float offset) => MainSweep(t, button.GetComponent<Image>(), button, plate, slant, width, cycle, seconds, alpha, offset);
        /// <summary>Same, for a plate that is only a picture on a larger button.</summary>
        public static UIShimmer MainSweep(UITheme t, Image face, UIButton button, Sprite plate, float slant, float width, float cycle, float seconds, float alpha, float offset)
        {
            if (!t.shimmerEnabled || t.shimmerStreak == null) return null;
            var clip = Pic("ShimmerClip", face.transform, plate); Plate(clip, slant); UiFactory.Stretch(clip.rectTransform); var size = face.rectTransform.sizeDelta;
            clip.rectTransform.anchorMin = clip.rectTransform.anchorMax = MID; clip.rectTransform.sizeDelta = size;   // a fixed size: UIShimmer reads it before the first layout
            clip.gameObject.AddComponent<Mask>().showMaskGraphic = false;
            var streak = Pic("Shimmer", clip.transform, t.shimmerStreak); var r = streak.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f); r.pivot = MID; r.sizeDelta = new Vector2(width, size.y); streak.gameObject.SetActive(false);
            var sh = clip.gameObject.AddComponent<UIShimmer>(); sh.streak = streak; sh.Configure(cycle, seconds, alpha, -20f, offset); button.shimmer = sh; return sh;
        }

        // ------------------------------------------------------------------ text
        /// <summary>Text of one line in the box of the layout (`size` and `spacing` in layout pixels). The line sits in the middle of the box, as in the layouts. The fonts are italic themselves.</summary>
        public static TextMeshProUGUI Text(SlantArt art, string name, Transform parent, string text, SlantWeight weight, float size, Color color, TextAlignmentOptions align = TextAlignmentOptions.Left, float spacing = 0f)
        {
            var tmp = UiFactory.CreateRect(name, parent).gameObject.AddComponent<TextMeshProUGUI>();
            tmp.font = weight == SlantWeight.Black ? art.black : weight == SlantWeight.Bold ? art.bold : art.semiBold;
            tmp.text = text; tmp.fontStyle = FontStyles.UpperCase; tmp.color = color; tmp.alignment = align; tmp.raycastTarget = false; tmp.textWrappingMode = TextWrappingModes.NoWrap; tmp.overflowMode = TextOverflowModes.Overflow;
            tmp.characterSpacing = spacing / size * 100f; tmp.fontSize = size * U; tmp.enableAutoSizing = true; tmp.fontSizeMax = size * U; tmp.fontSizeMin = size * U * 0.55f;   // long names shrink instead of leaving their box
            return tmp;
        }

        /// <summary>White metal title with the light sweep and a soft shadow.</summary>
        public static TextMeshProUGUI MetalTitle(SlantArt art, string name, Transform parent, string text, float size, float sweepStart)
        {
            var tmp = Text(art, name, parent, text, SlantWeight.Black, size, Color.white); tmp.fontSharedMaterial = art.metal;
            tmp.horizontalMapping = TextureMappingOptions.Line; tmp.verticalMapping = TextureMappingOptions.Line;
            tmp.gameObject.AddComponent<SlantMetalTitle>().start = sweepStart; return tmp;
        }

        // ------------------------------------------------------------------ whole pieces
        /// <summary>The gold button: gradient plate, dark label, light sweep.</summary>
        public static UIButton GoldButton(SlantArt art, string name, Transform parent, string label, Vector2 corner, float x, float y, float w, float h, float fontSize, float slant)
        {
            var im = Pic(name, parent, art.gold); PutCentred(im.rectTransform, corner, x, y, w, h); var b = MakeButton(im, slant, art.goldDisabled); b.label = GoldLabel(art, im.transform, label, fontSize, slant); return b;
        }

        public static TextMeshProUGUI GoldLabel(SlantArt art, Transform plate, string label, float fontSize, float slant)
        {
            var tx = Text(art, "Label", plate, label, SlantWeight.Black, fontSize, Ink, TextAlignmentOptions.Center); UiFactory.Stretch(tx.rectTransform);
            tx.rectTransform.offsetMin = new Vector2(slant * U * 0.6f, 0f); tx.rectTransform.offsetMax = new Vector2(-slant * U * 0.6f, 0f); return tx;
        }

        /// <summary>The back chip of every screen (gold arrow on glass, top left).</summary>
        public static UIButton BackChip(UITheme t, SlantArt art, Transform parent, float x, float y, float w, float h)
        {
            var b = GlassButton(art, "Back", parent, TL, x, y, w, h); Icon("Arrow", b.transform, art.iconBack, (w - 36f) * 0.5f, (h - 32f) * 0.5f, 36f, 32f); Sweep(t, b.transform, Slant, 3f, 0.7f); return b;
        }

        /// <summary>Glass chip with an icon and a number (coins, stars), `right` layout pixels from the right edge. `room` keeps space free at the right end.</summary>
        public static Image ValueChip(UITheme t, SlantArt art, Transform parent, string name, float right, float y, float w, float h, Sprite icon, float iconSize, float sweepStart, out TextMeshProUGUI amount, float room = 0f)
        {
            var chip = Glass(art, name, parent); Put(chip.rectTransform, Vector2.one, right, y, w, h);
            Icon("Icon", chip.transform, icon, 48f - iconSize * 0.5f, (h - iconSize) * 0.5f, iconSize, iconSize);
            amount = Text(art, "Amount", chip.transform, "0", SlantWeight.Black, 38f, Color.white); Put(amount.rectTransform, 82f, (h - 46f) * 0.5f, w - 82f - 22f - room, 46f);
            Sweep(t, chip.transform, Slant, sweepStart, 0.7f); return chip;
        }

        /// <summary>Background picture that fills the screen, with the slow zoom. The old overlay and vignette are off; the caller adds its own shade.</summary>
        public static UIBackground Background(UITheme t, Transform root, BackgroundId id, Sprite picture, bool zoom)
        {
            var bg = UIBackground.Build(root, id, t.backgroundGradient); bg.backgroundSprite = picture; bg.overlayAlpha = 0f; bg.vignetteStrength = 0f; bg.Apply();
            if (zoom) bg.gameObject.AddComponent<SlantZoom>().background = bg; return bg;
        }

        public static Image Shade(Transform root, Sprite sprite) { var im = Pic("Shade", root, sprite); UiFactory.Stretch(im.rectTransform); return im; }

        public static SlantParticles Particles(SlantArt art, Transform root, float strength)
        {
            var rt = UiFactory.CreateRect("LightDots", root); UiFactory.Stretch(rt); var p = rt.gameObject.AddComponent<SlantParticles>();
            p.dot = art.dot; p.color = Hex(0xffc45a); p.strength = strength; p.raycastTarget = false; return p;
        }

        /// <summary>The clock of the screen with the fade from black. Call it last: the black picture lies on top.</summary>
        public static void Finish(SlantFx fx, float fadeSeconds)
        {
            var im = Pic("Fade", fx.transform, null, new Color(0f, 0f, 0f, 0f)); UiFactory.Stretch(im.rectTransform); im.enabled = false; fx.fade = im; fx.fadeSeconds = fadeSeconds;
        }
    }
}
