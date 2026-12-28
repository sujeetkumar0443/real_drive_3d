using System;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>"YOUR REWARD": dark overlay, slanted panel, coin pouch, big gold "+amount" that counts up (0.8 s), gold OK. Day 7 also shows the City Taxi and "FREE CAR UNLOCKED!". Ticks only while counting.</summary>
    public sealed class RewardPopup : MonoBehaviour
    {
        public const float CountSeconds = 0.8f;

        public Image bag, car, glow;
        public TextMeshProUGUI titleText, amountText, freeCarText;
        public UIButton okButton;
        public Action OnOk;
        public bool IsOpen => gameObject.activeSelf;
        public bool Counting { get; private set; }
        public int Amount { get; private set; }

        float _t;
        int _shown = -1;
        static readonly Vector2 TC = new Vector2(0.5f, 1f), MID = new Vector2(0.5f, 0.5f), BC = new Vector2(0.5f, 0f);

        public static RewardPopup Build(UITheme t, Transform parent)
        {
            var art = SlantArt.Need();
            var dim = UiFactory.CreateImage("RewardPopup", parent, new Color(0f, 0.01f, 0.03f, 0.9f)); UiFactory.Stretch(dim.rectTransform);
            var pop = dim.gameObject.AddComponent<RewardPopup>();
            var panel = SlantKit.Pic("Panel", dim.transform, art.tile); SlantKit.Plate(panel, 28f); panel.raycastTarget = true; UiFactory.Place(panel.rectTransform, MID, MID, Vector2.zero, new Vector2(820f, 720f));
            var back = SlantKit.Pic("Back", panel.transform, art.tile); SlantKit.Plate(back, 28f); UiFactory.Stretch(back.rectTransform);   // a second coat: the cards must not show through
            SlantPage.GoldLine(panel.transform);
            pop.titleText = SlantKit.MetalTitle(art, "Title", panel.transform, "YOUR REWARD", 68f, 0.6f); pop.titleText.alignment = TextAlignmentOptions.Center;
            UiFactory.Place(pop.titleText.rectTransform, TC, TC, new Vector2(0f, -34f), new Vector2(720f, 94f));
            pop.glow = SlantKit.Pic("Glow", panel.transform, art.flare, SlantKit.Hex(0xffb000, 0.7f));
            pop.bag = SlantKit.Pic("Bag", panel.transform, art.pouch); pop.bag.preserveAspect = true;
            pop.car = SlantKit.Pic("Car", panel.transform, art.cityTaxi); pop.car.preserveAspect = true;
            pop.amountText = SlantKit.Text(art, "Amount", panel.transform, "+0", SlantWeight.Black, 88f, SlantKit.Gold, TextAlignmentOptions.Center);
            pop.freeCarText = SlantKit.Text(art, "FreeCar", panel.transform, "FREE CAR UNLOCKED!", SlantWeight.Black, 34f, Color.white, TextAlignmentOptions.Center, 2f);
            pop.okButton = SlantKit.GoldButton(art, "Ok", panel.transform, "OK", BC, 0f, 30f, 300f, 82f, 50f, 24f);   // no shimmer here: the screen keeps at most 2 (TODAY card + CLAIM)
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
            // normal: big pouch. Day 7: smaller pouch + car, amount and "FREE CAR UNLOCKED!" moved up so nothing touches OK
            var size = freeCar ? new Vector2(230f, 210f) : new Vector2(330f, 280f); float y = freeCar ? -250f : -280f;
            UiFactory.Place(bag.rectTransform, TC, MID, new Vector2(freeCar ? -170f : 0f, y), size);
            UiFactory.Place(car.rectTransform, TC, MID, new Vector2(150f, y), new Vector2(360f, 230f));
            UiFactory.Place(glow.rectTransform, TC, MID, new Vector2(0f, y), new Vector2(720f, 560f));
            UiFactory.Place(amountText.rectTransform, TC, TC, new Vector2(0f, freeCar ? -370f : -420f), new Vector2(640f, 130f));
            UiFactory.Place(freeCarText.rectTransform, TC, TC, new Vector2(0f, -510f), new Vector2(640f, 46f));
            gameObject.SetActive(true); enabled = Counting; Sfx.Play(SfxId.UiOpen, 0.7f);
            SetShown(0);
            if (!Counting) Finish();
        }

        void SetShown(int v) { if (v == _shown) return; _shown = v; amountText.text = "+" + v.ToString("N0"); }

        void Update()
        {
            if (!Counting) { enabled = false; return; }
            _t += Time.unscaledDeltaTime / CountSeconds;
            if (_t >= 1f) { Finish(); return; }
            float e = 1f - (1f - _t) * (1f - _t);   // ease out
            SetShown(Mathf.RoundToInt(Amount * e));
        }

        /// <summary>Jump to the final number (also used by tests and stills).</summary>
        public void Finish() { Counting = false; enabled = false; _shown = Amount; amountText.text = "+" + Amount.ToString("N0"); }

        void Ok() { if (gameObject.activeSelf) Sfx.Play(SfxId.UiClose, 0.7f); gameObject.SetActive(false); OnOk?.Invoke(); }
        public void Close() { Ok(); }
    }
}
