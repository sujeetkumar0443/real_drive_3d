using System;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>"YOUR REWARD": dark overlay, glass panel 760x620, glowing coin bag, big gold "+amount" that counts up (0.8 s, TMP SetText = no string allocation per frame), green OK. Day 7 also shows the taxi and "FREE CAR UNLOCKED!". Ticks only while counting.</summary>
    public sealed class RewardPopup : MonoBehaviour
    {
        public const float CountSeconds = 0.8f;
        public static readonly Vector2 PanelSize = new Vector2(760f, 620f);

        public Image bag, car, glow;
        public TextMeshProUGUI titleText, amountText, freeCarText;
        public UIButton okButton;
        public Action OnOk;
        public bool IsOpen => gameObject.activeSelf;
        public bool Counting { get; private set; }
        public int Amount { get; private set; }

        float _t;
        int _shown = -1;

        public static RewardPopup Build(UITheme t, CountryArt panelArt, Transform parent)
        {
            var dim = UiFactory.CreateImage("RewardPopup", parent, new Color(0f, 0.02f, 0.06f, 0.8f)); UiFactory.Stretch(dim.rectTransform);
            var pop = dim.gameObject.AddComponent<RewardPopup>();
            var mid = new Vector2(0.5f, 0.5f);
            var panel = UiFactory.CreateImage("Panel", dim.transform, Color.white); panel.sprite = panelArt.panel; panel.type = Image.Type.Sliced; panel.raycastTarget = true;
            UiFactory.Place(panel.rectTransform, mid, mid, Vector2.zero, PanelSize);
            var top = new Vector2(0.5f, 1f);
            pop.titleText = KitFactory.Text(t, "Title", panel.transform, "YOUR REWARD", 62, TextAlignmentOptions.Center, true);
            pop.titleText.enableVertexGradient = true; pop.titleText.colorGradient = new VertexGradient(Color.white, Color.white, new Color(0.35f, 0.72f, 1f), new Color(0.35f, 0.72f, 1f));
            pop.titleText.outlineWidth = 0.28f; UiFactory.Place(pop.titleText.rectTransform, top, top, new Vector2(0f, -30f), new Vector2(680f, 84f));
            pop.glow = UiFactory.CreateImage("Glow", panel.transform, new Color(1f, 0.8f, 0.3f, 0.55f)); pop.glow.sprite = t.glow; pop.glow.raycastTarget = false;
            UiFactory.Place(pop.glow.rectTransform, top, mid, new Vector2(0f, -250f), new Vector2(420f, 420f));
            pop.bag = UiFactory.CreateImage("Bag", panel.transform, Color.white); pop.bag.sprite = IconLibrary.Get(IconId.CoinBag); pop.bag.preserveAspect = true; pop.bag.raycastTarget = false;
            UiFactory.Place(pop.bag.rectTransform, top, mid, new Vector2(0f, -250f), new Vector2(270f, 270f));
            pop.car = UiFactory.CreateImage("Car", panel.transform, Color.white); pop.car.sprite = IconLibrary.Get(IconId.CarGarage); pop.car.preserveAspect = true; pop.car.raycastTarget = false;
            UiFactory.Place(pop.car.rectTransform, top, mid, new Vector2(150f, -250f), new Vector2(230f, 230f));
            pop.amountText = KitFactory.Text(t, "Amount", panel.transform, "+0", 92, TextAlignmentOptions.Center, true, new Color(1f, 0.82f, 0.2f));
            pop.amountText.fontStyle = FontStyles.Bold | FontStyles.Italic; pop.amountText.outlineWidth = 0.3f; pop.amountText.outlineColor = new Color(0.35f, 0.18f, 0f);
            UiFactory.Place(pop.amountText.rectTransform, top, top, new Vector2(0f, -400f), new Vector2(600f, 110f));
            pop.freeCarText = KitFactory.Text(t, "FreeCar", panel.transform, "FREE CAR UNLOCKED!", 34, TextAlignmentOptions.Center, true, new Color(0.45f, 1f, 0.75f));
            UiFactory.Place(pop.freeCarText.rectTransform, top, top, new Vector2(0f, -498f), new Vector2(640f, 46f));
            pop.okButton = KitFactory.Button(t, "Ok", panel.transform, "OK", ButtonVariant.Green, new Vector2(330f, 90f), UiIcon.None, null, false);   // no shimmer here: the screen keeps at most 2 (TODAY card + CLAIM)
            UiFactory.Place((RectTransform)pop.okButton.transform, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 26f), new Vector2(330f, 90f));
            var dark = new Color(0.02f, 0.10f, 0.07f); pop.okButton.label.color = dark; pop.okButton.label.outlineWidth = 0f; pop.okButton.label.fontStyle = FontStyles.Bold | FontStyles.Italic;
            pop.enabled = false; dim.gameObject.SetActive(false);
            return pop;
        }

        bool _wired;
        /// <summary>Listeners added with code are not saved in the prefab, so OK is connected here at runtime, not in Build.</summary>
        void Wire() { if (_wired) return; _wired = true; okButton.Clicked += Ok; }

        public void Show(int amount, bool freeCar)
        {
            Wire();
            Amount = amount; _t = 0f; _shown = -1; Counting = amount > 0;
            car.gameObject.SetActive(freeCar); freeCarText.gameObject.SetActive(freeCar);
            // normal: big bag, amount low. Day 7: smaller bag + car, amount and "FREE CAR UNLOCKED!" moved up so nothing touches OK
            var top = new Vector2(0.5f, 1f); var mid = new Vector2(0.5f, 0.5f); float sz = freeCar ? 200f : 270f;
            UiFactory.Place(bag.rectTransform, top, mid, new Vector2(freeCar ? -125f : 0f, freeCar ? -215f : -250f), new Vector2(sz, sz));
            UiFactory.Place(car.rectTransform, top, mid, new Vector2(135f, -215f), new Vector2(210f, 210f));
            UiFactory.Place(glow.rectTransform, top, mid, new Vector2(0f, freeCar ? -215f : -250f), new Vector2(420f, 420f));
            UiFactory.Place(amountText.rectTransform, top, top, new Vector2(0f, freeCar ? -330f : -400f), new Vector2(600f, 110f));
            UiFactory.Place(freeCarText.rectTransform, top, top, new Vector2(0f, -440f), new Vector2(640f, 46f));
            gameObject.SetActive(true); enabled = Counting; Sfx.Play(SfxId.UiOpen, 0.7f);
            SetShown(0);
            if (!Counting) Finish();
        }

        void SetShown(int v) { if (v == _shown) return; _shown = v; amountText.SetText("+{0}", v); }

        void Update()
        {
            if (!Counting) { enabled = false; return; }
            _t += Time.unscaledDeltaTime / CountSeconds;
            if (_t >= 1f) { Finish(); return; }
            float e = 1f - (1f - _t) * (1f - _t);   // ease out
            SetShown(Mathf.RoundToInt(Amount * e));
        }

        /// <summary>Jump to the final number (also used by tests and stills).</summary>
        public void Finish() { Counting = false; enabled = false; _shown = Amount; amountText.text = "+" + Amount; }

        void Ok() { if (gameObject.activeSelf) Sfx.Play(SfxId.UiClose, 0.7f); gameObject.SetActive(false); OnOk?.Invoke(); }
        public void Close() { Ok(); }
    }
}
