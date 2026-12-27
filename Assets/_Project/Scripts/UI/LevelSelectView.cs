using System;
using RealDrive.Levels;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>PLACEHOLDER level select: a grid of level buttons with stars or a lock, coins and a back button. Built from the catalog and the saved progress.</summary>
    public sealed class LevelSelectView : MonoBehaviour
    {
        Canvas _canvas;

        public bool Visible => _canvas != null && _canvas.enabled;

        public void Initialize(LevelCatalog catalog, ProgressStore progress, Action<LevelDefinition> onPick, Action onBack)
        {
            _canvas = UiFactory.CreateCanvas("LevelSelect", 10, transform);
            var safe = UiFactory.CreateSafeArea(_canvas);
            var bg = UiFactory.CreateImage("Background", safe, UiTheme.PanelStrong);
            UiFactory.Stretch(bg.rectTransform);
            var title = UiFactory.CreateText("Title", safe, "SELECT LEVEL", UiTheme.TitleSize, TextAnchor.MiddleCenter, Vector2.zero, new Vector2(900, 100));
            UiFactory.Place(title.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -30), new Vector2(900, 100));
            var coins = UiFactory.CreateText("Coins", safe, "Coins " + progress.Coins + "   Stars " + progress.TotalStars(), UiTheme.BodySize, TextAnchor.MiddleRight, Vector2.zero, new Vector2(600, 60));
            coins.color = UiTheme.Gold;
            UiFactory.Place(coins.rectTransform, new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-30, -40), new Vector2(600, 60));

            const int cols = 4;
            float cw = 380, ch = 200, gap = 24;
            int n = catalog != null ? catalog.levels.Length : 0;
            for (int i = 0; i < n; i++)
            {
                var def = catalog.levels[i]; if (def == null) continue;
                bool open = progress.IsUnlocked(def);
                int col = i % cols, row = i / cols;
                var pos = new Vector2((col - (cols - 1) * 0.5f) * (cw + gap), 190 - row * (ch + gap));
                var d = def;
                var b = UiFactory.CreateButton("Level" + (i + 1), safe, "", pos, new Vector2(cw, ch), open ? (UnityEngine.Events.UnityAction)(() => onPick?.Invoke(d)) : null);
                b.interactable = open;
                b.GetComponent<Image>().color = open ? UiTheme.Button : UiTheme.ButtonLocked;
                var label = b.GetComponentInChildren<Text>();
                label.fontSize = UiTheme.SmallSize + 2;
                label.text = open ? $"{i + 1}. {def.title}\n{def.TripCount} passenger(s)\n<color=#FFD133>{UiTheme.Stars(progress.GetStars(def.levelId))}</color>" : $"{i + 1}. {UiTheme.LockText}\n{def.TripCount} passenger(s)";
                label.supportRichText = true;
            }
            var back = UiFactory.CreateButton("Back", safe, "BACK", Vector2.zero, new Vector2(260, 90), () => onBack?.Invoke());
            UiFactory.Place(back.GetComponent<RectTransform>(), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 30), new Vector2(260, 90));
        }

        public void Hide() { if (_canvas != null) _canvas.enabled = false; }
        public void Show() { if (_canvas != null) _canvas.enabled = true; }
    }
}
