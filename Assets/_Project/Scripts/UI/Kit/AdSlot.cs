using RealDrive.Core;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    public enum AdSlotType { BottomBanner, MediumRectangle }

    /// <summary>
    /// The place of a square ad (300x250) or a banner (320x50) on a screen. The plate keeps the room a real ad needs on the smallest phone (360 dp high); a real ad has a fixed size in dp and lies centred on it.
    /// While no ad is on the screen only the background is seen: no frame, and nothing else on the screen moves when the ad arrives. An SDK ad always lies above the Unity picture, so the slot asks for it only while none of
    /// <see cref="blockers"/> (popups, messages) is open. The view itself belongs to <see cref="Ads.Service"/>: one square ad and one banner for all screens.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AdSlot : MonoBehaviour
    {
        /// <summary>Design rule (AdMob accidental-click policy): an ad never sits within this many reference pixels of a button. Screens and tests use it.</summary>
        public const float MinButtonGap = 90f, MinButtonGapMedium = 100f;   // the level result screens keep 100

        /// <summary>Room at 360 dp: the square needs 900x750 units, the banner 960x150.</summary>
        public static readonly Vector2 MediumRectangleSize = new Vector2(900f, 750f), BottomBannerSize = new Vector2(970f, 152f);
        static readonly Color PlateColor = new Color(8f / 255f, 13f / 255f, 28f / 255f, 0.93f), EdgeColor = new Color(66f / 255f, 104f / 255f, 180f / 255f, 1f);
        static readonly Vector3[] Corners = new Vector3[4];

        public AdSlotType type;
        public AdPlacement placement;
        [Tooltip("Reference-pixel size that stays reserved.")] public Vector2 reservedSize;
        [Tooltip("While one of these is open the ad is hidden.")] public GameObject[] blockers;
        [SerializeField] GameObject plate;

        Canvas _canvas;

        public RectTransform Rect => (RectTransform)transform;
        public AdFormat Format => type == AdSlotType.BottomBanner ? AdFormat.Banner : AdFormat.Mrec;
        public bool PlateVisible => plate != null && plate.activeSelf;
        public Transform Plate => plate.transform;
        public static Vector2 SizeFor(AdSlotType t) => t == AdSlotType.BottomBanner ? BottomBannerSize : MediumRectangleSize;

        public bool Blocked
        {
            get
            {
                if (blockers != null) for (int i = 0; i < blockers.Length; i++) if (blockers[i] != null && blockers[i].activeInHierarchy) return true;
                return false;
            }
        }

        /// <summary>Centre and size of the real ad as a part of the whole screen (0..1, y up). False when the ad does not fit on the plate of this screen shape: then it is not shown.</summary>
        public bool Compute(float dpHeight, out Vector2 centre, out Vector2 size)
        {
            centre = size = Vector2.zero;
            if (_canvas == null) { var c = GetComponentInParent<Canvas>(true); if (c == null) return false; _canvas = c.rootCanvas; }
            var root = (RectTransform)_canvas.transform; var r = root.rect; if (r.width <= 0f || r.height <= 0f) return false;
            Rect.GetWorldCorners(Corners); Vector2 a = root.InverseTransformPoint(Corners[0]), b = root.InverseTransformPoint(Corners[2]);
            var part = new Vector2((b.x - a.x) / r.width, (b.y - a.y) / r.height);
            centre = new Vector2(((a.x + b.x) * 0.5f - r.xMin) / r.width, ((a.y + b.y) * 0.5f - r.yMin) / r.height);
            size = AdMath.ScreenPart(Format, dpHeight, r.width / r.height);
            return AdMath.Fits(size, part);
        }

        /// <summary>One look at the state: asks for the ad, or gives it back. Allocates nothing.</summary>
        public void Step()
        {
            var ads = Ads.Service; bool on = false;
            if (ads != null)
            {
                if (ads.IsOn(placement) && !Blocked && Compute(AdMath.DpHeight, out var centre, out var size)) on = ads.RequestView(Format, this, centre, size);
                else ads.ReleaseView(Format, this);
            }
            if (plate != null && plate.activeSelf != on) plate.SetActive(on);
        }

        void LateUpdate() => Step();
        void OnDisable() { Ads.Service?.ReleaseView(Format, this); if (plate != null && plate.activeSelf) plate.SetActive(false); }

        /// <summary>Stills and tests: the plate without an ad service.</summary>
        public void ShowPlate(bool on) { if (plate != null) plate.SetActive(on); }

        /// <summary>Builds a slot (anchored by the caller through <see cref="Rect"/>).</summary>
        public static AdSlot Build(UITheme t, Transform parent, AdSlotType type, AdPlacement placement, params GameObject[] blockers)
        {
            var size = SizeFor(type);
            var root = UiFactory.CreateRect("AdSlot_" + type, parent); root.sizeDelta = size;
            var slot = root.gameObject.AddComponent<AdSlot>(); slot.type = type; slot.placement = placement; slot.reservedSize = size; slot.blockers = blockers;
            var edge = UiFactory.CreateImage("Plate", root, EdgeColor); edge.sprite = t.roundedRect; edge.type = Image.Type.Sliced; edge.raycastTarget = false; UiFactory.Stretch(edge.rectTransform);
            var fill = UiFactory.CreateImage("Fill", edge.transform, Color.white); fill.color = new Color(PlateColor.r, PlateColor.g, PlateColor.b, 1f); fill.sprite = t.roundedRect; fill.type = Image.Type.Sliced; fill.raycastTarget = false;
            UiFactory.Stretch(fill.rectTransform); fill.rectTransform.offsetMin = new Vector2(3f, 3f); fill.rectTransform.offsetMax = new Vector2(-3f, -3f);
            slot.plate = edge.gameObject; slot.plate.SetActive(false);
            return slot;
        }
    }
}
