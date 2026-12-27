using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    public enum DayState { Claimed, Today, Upcoming }

    /// <summary>One day card: header strip "DAY 0N", the reward icon and "+amount". Day 7 is the wide green card (taxi + "+ FREE CAR!", coin bag + "+1500", red SPECIAL OFFER tag). States: claimed (dimmed, green tick), today (gold, glow, TODAY tag, optional shimmer), upcoming (blue). Set once per refresh, no per-frame work.</summary>
    public sealed class DailyCardView : MonoBehaviour
    {
        public const float Size = 250f, WideWidth = 533f;

        public int day;
        public DayState state = DayState.Upcoming;
        public Image frame, glow, dim, headerStrip, icon, icon2, tick;
        public GameObject todayTag, offerTag;
        public TextMeshProUGUI header, amount, amount2, freeCarText;
        public UIShimmer shimmer;
        public bool IsWide => day == DailyRewardService.FreeCarDay;

        [SerializeField] Sprite _base, _gold;   // set by Build; serialized so a saved prefab/scene keeps its card art

        public static DailyCardView Build(UITheme t, RewardArt art, Transform parent, int day)
        {
            bool wide = day == DailyRewardService.FreeCarDay;
            var root = UiFactory.CreateRect("Day" + day, parent);
            UiFactory.Place(root, new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(wide ? WideWidth : Size, Size));
            var v = root.gameObject.AddComponent<DailyCardView>(); v.day = day;
            v._base = wide ? art.dayGreen : art.dayBlue; v._gold = art.dayGold;
            var w = wide ? WideWidth : Size;
            var mid = new Vector2(0.5f, 0.5f);

            v.glow = UiFactory.CreateImage("Glow", root, new Color(1f, 0.82f, 0.25f, 0.85f)); v.glow.sprite = t.glow; v.glow.raycastTarget = false;
            UiFactory.Place(v.glow.rectTransform, mid, mid, Vector2.zero, new Vector2(w + 120f, Size + 120f));
            v.frame = UiFactory.CreateImage("Frame", root, Color.white); v.frame.sprite = v._base; v.frame.type = Image.Type.Sliced; v.frame.raycastTarget = false; UiFactory.Stretch(v.frame.rectTransform);

            v.headerStrip = UiFactory.CreateImage("Header", root, new Color(0.03f, 0.07f, 0.16f, 0.82f)); v.headerStrip.sprite = t.roundedRect; v.headerStrip.type = Image.Type.Sliced; v.headerStrip.raycastTarget = false;
            UiFactory.Place(v.headerStrip.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -12f), new Vector2(w - 24f, 40f));
            v.header = KitFactory.Text(t, "HeaderText", v.headerStrip.transform, "DAY " + day.ToString("00"), 28, TextAlignmentOptions.Center, true); UiFactory.Stretch(v.header.rectTransform);
            v.header.characterSpacing = 4f;

            if (!wide)
            {
                v.icon = Icon(root, day <= 3 ? IconLibrary.Get(IconId.Coin) : IconLibrary.Get(IconId.CoinBag), new Vector2(0f, 12f), 112f);
                v.amount = Amount(t, root, "+" + DailyRewardService.RewardFor(day), new Vector2(0f, 14f), Size - 20f);
            }
            else
            {
                v.icon = Icon(root, IconLibrary.Get(IconId.CarGarage), new Vector2(-w * 0.25f, -10f), 130f);
                v.freeCarText = KitFactory.Text(t, "FreeCar", root, "+ FREE CAR!", 30, TextAlignmentOptions.Center, true);
                UiFactory.Place(v.freeCarText.rectTransform, new Vector2(0.25f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(240f, 44f));
                v.icon2 = Icon(root, IconLibrary.Get(IconId.CoinBag), new Vector2(w * 0.25f, 10f), 112f);
                v.amount2 = KitFactory.Text(t, "Amount", root, "+" + DailyRewardService.RewardFor(day), 44, TextAlignmentOptions.Center, true);
                UiFactory.Place(v.amount2.rectTransform, new Vector2(0.75f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(240f, 52f));
                v.amount2.fontStyle = FontStyles.Bold | FontStyles.Italic;
            }

            v.dim = UiFactory.CreateImage("Dim", root, new Color(0.02f, 0.04f, 0.1f, 0.55f)); v.dim.sprite = t.roundedRect; v.dim.type = Image.Type.Sliced; v.dim.raycastTarget = false; UiFactory.Stretch(v.dim.rectTransform);
            var ring = UiFactory.CreateImage("Tick", root, Color.white); ring.sprite = t.circle; ring.raycastTarget = false; v.tick = ring;
            UiFactory.Place(ring.rectTransform, mid, mid, new Vector2(0f, -6f), new Vector2(92f, 92f));
            var disc = UiFactory.CreateImage("Disc", ring.transform, new Color(0.13f, 0.82f, 0.45f)); disc.sprite = t.circle; disc.raycastTarget = false;
            UiFactory.Place(disc.rectTransform, mid, mid, Vector2.zero, new Vector2(80f, 80f));
            var chk = UiFactory.CreateImage("Check", disc.transform, Color.white); chk.sprite = t.Icon(UiIcon.Check); chk.raycastTarget = false; chk.preserveAspect = true;
            UiFactory.Place(chk.rectTransform, mid, mid, Vector2.zero, new Vector2(60f, 60f));

            var tag = UiFactory.CreateImage("TodayTag", root, Color.white); tag.sprite = t.tag; tag.type = Image.Type.Sliced; tag.raycastTarget = false; v.todayTag = tag.gameObject;
            UiFactory.Place(tag.rectTransform, new Vector2(wide ? 0.14f : 0.5f, 1f), mid, new Vector2(0f, 8f), new Vector2(136f, 54f));   // wide card: left of the header text, clear of SPECIAL OFFER
            var tt = KitFactory.Text(t, "Text", tag.transform, "TODAY", 22, TextAlignmentOptions.Center, false, new Color(0.02f, 0.2f, 0.08f)); UiFactory.Stretch(tt.rectTransform); tt.rectTransform.offsetMin = new Vector2(10f, 6f); tt.rectTransform.offsetMax = new Vector2(-10f, -2f);
            tt.fontStyle = FontStyles.Bold | FontStyles.Italic;

            if (wide)
            {
                var edge = UiFactory.CreateImage("OfferTag", root, new Color(1f, 0.92f, 0.92f)); edge.sprite = t.roundedRect; edge.type = Image.Type.Sliced; edge.raycastTarget = false; v.offerTag = edge.gameObject;
                UiFactory.Place(edge.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 0.5f), new Vector2(-10f, 4f), new Vector2(196f, 54f)); edge.rectTransform.localRotation = Quaternion.Euler(0f, 0f, 5f);
                var red = UiFactory.CreateImage("Red", edge.transform, new Color(0.86f, 0.12f, 0.18f)); red.sprite = t.roundedRect; red.type = Image.Type.Sliced; red.raycastTarget = false;
                UiFactory.Stretch(red.rectTransform); red.rectTransform.offsetMin = new Vector2(3f, 3f); red.rectTransform.offsetMax = new Vector2(-3f, -3f);
                var ot = KitFactory.Text(t, "Text", red.transform, "SPECIAL OFFER", 22, TextAlignmentOptions.Center, true); UiFactory.Stretch(ot.rectTransform); ot.characterSpacing = 1f; ot.enableAutoSizing = true; ot.fontSizeMax = 22; ot.fontSizeMin = 14; ot.rectTransform.offsetMin = new Vector2(8f, 0f); ot.rectTransform.offsetMax = new Vector2(-8f, 0f);
            }
            v.SetState(DayState.Upcoming);
            return v;
        }

        static Image Icon(Transform parent, Sprite s, Vector2 pos, float size)
        {
            var im = UiFactory.CreateImage("Icon", parent, Color.white); im.sprite = s; im.enabled = s != null; im.raycastTarget = false; im.preserveAspect = true;
            UiFactory.Place(im.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), pos, new Vector2(size, size));
            return im;
        }

        static TextMeshProUGUI Amount(UITheme t, Transform parent, string text, Vector2 pos, float width)
        {
            var a = KitFactory.Text(t, "Amount", parent, text, 46, TextAlignmentOptions.Center, true);
            UiFactory.Place(a.rectTransform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), pos, new Vector2(width, 56f));
            a.fontStyle = FontStyles.Bold | FontStyles.Italic;
            return a;
        }

        /// <summary>The sweep on the TODAY card only (the caller adds it to exactly one card). Honours UITheme.shimmerEnabled.</summary>
        public void AddShimmer(UITheme t)
        {
            if (t == null || shimmer != null || !t.shimmerEnabled || t.shimmerStreak == null) return;
            var mask = frame.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;
            var streak = UiFactory.CreateImage("Shimmer", frame.transform, Color.white); streak.sprite = t.shimmerStreak; streak.raycastTarget = false;
            var r = streak.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f); r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(UIShimmer.StreakWidth, Size);
            streak.gameObject.SetActive(false);
            shimmer = frame.gameObject.AddComponent<UIShimmer>(); shimmer.streak = streak;
            shimmer.Configure(3f, 1.1f, 0.6f, -20f, 0.3f);
        }

        public void SetState(DayState s)
        {
            state = s;
            bool today = s == DayState.Today, claimed = s == DayState.Claimed;
            frame.sprite = today && !IsWide ? _gold : _base;
            glow.gameObject.SetActive(today); todayTag.SetActive(today);
            dim.gameObject.SetActive(claimed); tick.gameObject.SetActive(claimed);
            header.color = claimed ? new Color(0.7f, 0.78f, 0.9f) : Color.white;
            if (shimmer != null) shimmer.Suppressed = !today;
        }
    }
}
