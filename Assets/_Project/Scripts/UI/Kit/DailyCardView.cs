using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    public enum DayState { Claimed, Today, Upcoming }

    /// <summary>One day card of the slanted style (layout_04): "DAY n", the reward pictures and "+amount". Day 7 is the wide card (City Taxi + "+ FREE CAR", pouch + amount). States: claimed (dimmed, tick), today (gold, glow, TODAY, optional shimmer), upcoming. Set once per refresh.</summary>
    public sealed class DailyCardView : MonoBehaviour
    {
        /// <summary>Card sizes in layout pixels (1536 wide).</summary>
        public const float Width = 300f, Height = 236f, WideWidth = 612f;

        public int day;
        public DayState state = DayState.Upcoming;
        public Image frame, glow, dim, icon, icon2, tick;
        public GameObject todayTag;
        public TextMeshProUGUI header, amount, amount2, freeCarText;
        public SlantSweep sweep;
        public UIShimmer shimmer;
        public bool IsWide => day == DailyRewardService.FreeCarDay;

        [SerializeField] Sprite _base, _gold;   // set by Build; serialized so a saved prefab/scene keeps its card art
        static readonly Color Pale = new Color(0.81f, 0.84f, 0.89f);

        public static string AmountText(int day) => "+" + DailyRewardService.RewardFor(day).ToString("N0");

        public static DailyCardView Build(UITheme t, SlantArt art, Transform parent, int day)
        {
            bool wide = day == DailyRewardService.FreeCarDay; float w = wide ? WideWidth : Width;
            var root = UiFactory.CreateRect("Day" + day, parent); SlantKit.Put(root, 0f, 0f, w, Height);
            var v = root.gameObject.AddComponent<DailyCardView>(); v.day = day; v._base = art.cardBox; v._gold = art.cardBoxOn;

            v.glow = SlantKit.Pic("Glow", root, art.boxGlow, SlantKit.Hex(0xffc21a, 0.8f)); v.glow.type = Image.Type.Sliced; v.glow.pixelsPerUnitMultiplier = 1f / SlantKit.U; SlantKit.Put(v.glow.rectTransform, -50f, -50f, w + 100f, Height + 100f);
            v.frame = SlantKit.Pic("Frame", root, v._base); v.frame.type = Image.Type.Sliced; v.frame.pixelsPerUnitMultiplier = 1f / SlantKit.U; UiFactory.Stretch(v.frame.rectTransform);

            v.header = SlantPage.Line(art, "HeaderText", root, "DAY " + day + (wide ? "  BIG REWARD" : ""), 0f, 10f, w, 30f, 26f, Pale, 3f);
            var tag = SlantPage.Line(art, "TodayTag", root, "TODAY", 0f, 10f, 90f, 30f, 26f, SlantKit.Gold, 3f); tag.alignment = TextAlignmentOptions.Left; v.todayTag = tag.gameObject;

            var pics = SlantKit.Pic("Pictures", root, null); pics.enabled = false; UiFactory.Stretch(pics.rectTransform);
            // the layout places every picture, then shrinks it to 86 % around its centre and lifts it by 9
            Image P(string name, Sprite s, float x, float y, float pw, float ph) { var im = SlantPage.Picture(name, pics.transform, s, x + pw * 0.07f, y + ph * 0.07f - 9f, pw * 0.86f, ph * 0.86f); SlantPage.Bob(im, day - 1); return im; }
            switch (day)
            {
                case 1: v.icon = P("Icon", art.coin, 94f, 48f, 112f, 112f); break;
                case 2: v.icon = P("Icon", art.coinStack, 90f, 46f, 120f, 116f); break;
                case 3: v.icon = P("Icon", art.coinStack, 66f, 49f, 112f, 110f); v.icon2 = P("Icon2", art.coin, 152f, 98f, 72f, 72f); break;
                case 4: v.icon = P("Icon", art.pouch, 75f, 43f, 150f, 122f); break;
                case 5: v.icon = P("Icon", art.pouch, 60f, 46f, 140f, 116f); v.icon2 = P("Icon2", art.coinStack, 171f, 98f, 70f, 72f); break;
                case 6: v.icon = P("Icon", art.pouch, 40f, 57f, 128f, 110f); v.icon2 = P("Icon2", art.pouch, 128f, 65f, 128f, 110f); break;
                default: v.icon = P("Icon", art.cityTaxi, 50f, 46f, 220f, 136f); v.icon2 = P("Icon2", art.pouch, 370f, 42f, 160f, 124f); break;
            }
            if (!wide) v.amount = SlantPage.Line(art, "Amount", root, AmountText(day), 10f, 160f, w - 20f, 52f, 48f, Color.white, 1f);
            else
            {
                v.freeCarText = SlantPage.Line(art, "FreeCar", root, "+ FREE CAR", 10f, 166f, 300f, 44f, 36f, Color.white);
                v.amount2 = SlantPage.Line(art, "Amount", root, AmountText(day), 310f, 160f, 280f, 52f, 48f, Color.white, 1f);
            }

            v.sweep = SlantKit.Sweep(t, root, 0f, 1.6f + (day - 1) * 0.14f, 0.7f);
            v.dim = SlantKit.Pic("Dim", root, null, new Color(0.01f, 0.02f, 0.05f, 0.7f)); UiFactory.Stretch(v.dim.rectTransform);
            v.tick = SlantKit.Icon("Tick", root, t.circle, w * 0.5f - 34f, 66f, 68f, 68f); v.tick.color = SlantKit.Gold;
            SlantKit.Icon("Check", v.tick.transform, art.iconCheck, 13f, 13f, 42f, 42f);
            v.SetState(DayState.Upcoming);
            return v;
        }

        /// <summary>The sweep on the TODAY card only (the caller adds it to exactly one card). Honours UITheme.shimmerEnabled.</summary>
        public void AddShimmer(UITheme t)
        {
            if (t == null || shimmer != null || !t.shimmerEnabled || t.shimmerStreak == null) return;
            var mask = frame.gameObject.AddComponent<Mask>(); mask.showMaskGraphic = true;
            var streak = UiFactory.CreateImage("Shimmer", frame.transform, Color.white); streak.sprite = t.shimmerStreak; streak.raycastTarget = false;
            var r = streak.rectTransform; r.anchorMin = r.anchorMax = new Vector2(0f, 0.5f); r.pivot = new Vector2(0.5f, 0.5f); r.sizeDelta = new Vector2(UIShimmer.StreakWidth, Height * SlantKit.U);
            streak.gameObject.SetActive(false);
            shimmer = frame.gameObject.AddComponent<UIShimmer>(); shimmer.streak = streak;
            shimmer.Configure(3f, 1.1f, 0.6f, -20f, 0.3f);
        }

        public void SetState(DayState s)
        {
            state = s;
            bool today = s == DayState.Today, claimed = s == DayState.Claimed;
            frame.sprite = today ? _gold : _base;
            glow.gameObject.SetActive(today); todayTag.SetActive(today);
            dim.gameObject.SetActive(claimed); tick.gameObject.SetActive(claimed);
            header.color = today || IsWide ? SlantKit.Gold : Pale;
            // "DAY n  TODAY" is centred as one line
            var tag = (RectTransform)todayTag.transform; float width = IsWide ? WideWidth : Width, shift = today ? (todayTag.GetComponent<TextMeshProUGUI>().GetPreferredValues("TODAY").x + 8f * SlantKit.U) * 0.5f : 0f;
            var head = header.rectTransform; head.anchoredPosition = new Vector2(-shift, head.anchoredPosition.y);
            if (today) tag.anchoredPosition = new Vector2((width * SlantKit.U + header.GetPreferredValues(header.text).x) * 0.5f - shift + 8f * SlantKit.U, tag.anchoredPosition.y);
            if (sweep != null) sweep.enabled = !today;
            if (shimmer != null) shimmer.Suppressed = !today;
        }
    }
}
