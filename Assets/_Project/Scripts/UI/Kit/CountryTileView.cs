using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One cell of the country grid: flag in a framed rounded square (gloss on top), the name under it. Selected = cyan ring and glow, scale 1.08, green tick badge. All fields are assigned by <see cref="Build"/>.</summary>
    public sealed class CountryTileView : MonoBehaviour
    {
        public const float TileSize = 150f, CellWidth = 194f, CellHeight = 210f, SelectedScale = 1.08f, FlagInset = 6f;

        public string code;
        public RectTransform tile;
        public Image flag, gloss, frame, glow, badge;
        public TextMeshProUGUI label;
        public Button button;
        public bool Selected { get; private set; }

        [SerializeField] Sprite _frameNormal, _frameSelected;   // set by Build; serialized so the saved scene keeps its frames
        [SerializeField] Color _labelNormal, _labelSelected;

        public static CountryTileView Build(UITheme t, CountryArt art, Transform parent, Country country)
        {
            var cell = UiFactory.CreateRect("Tile_" + country.code, parent); cell.sizeDelta = new Vector2(CellWidth, CellHeight);
            cell.anchorMin = cell.anchorMax = new Vector2(0f, 1f); cell.pivot = new Vector2(0.5f, 1f);
            var v = cell.gameObject.AddComponent<CountryTileView>(); v.code = country.code;
            v._frameNormal = art.flagFrame; v._frameSelected = art.flagFrameSelected;
            v._labelNormal = new Color(0.80f, 0.88f, 1f); v._labelSelected = t.cyan;

            v.tile = UiFactory.CreateRect("Tile", cell); UiFactory.Place(v.tile, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0f, -TileSize * 0.5f), new Vector2(TileSize, TileSize));   // pivot in the middle: the selected scale grows evenly
            v.glow = UiFactory.CreateImage("Glow", v.tile, new Color(t.cyan.r, t.cyan.g, t.cyan.b, 1f)); v.glow.sprite = t.glow; v.glow.raycastTarget = false;
            UiFactory.Place(v.glow.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(TileSize + 96f, TileSize + 96f));
            v.flag = UiFactory.CreateImage("Flag", v.tile, Color.white); v.flag.sprite = FlagLibrary.Get(country.code); v.flag.raycastTarget = false; v.flag.preserveAspect = false;
            UiFactory.Place(v.flag.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(TileSize - 2f * FlagInset, TileSize - 2f * FlagInset));
            v.gloss = UiFactory.CreateImage("Gloss", v.tile, Color.white); v.gloss.sprite = art.flagGloss; v.gloss.raycastTarget = false; UiFactory.Stretch(v.gloss.rectTransform);
            v.frame = UiFactory.CreateImage("Frame", v.tile, Color.white); v.frame.sprite = art.flagFrame; v.frame.raycastTarget = true; UiFactory.Stretch(v.frame.rectTransform);
            v.button = v.frame.gameObject.AddComponent<Button>(); v.button.targetGraphic = v.frame; v.button.transition = Selectable.Transition.None;

            var ring = UiFactory.CreateImage("Badge", v.tile, new Color(1f, 1f, 1f)); ring.sprite = t.circle; ring.raycastTarget = false; v.badge = ring;
            UiFactory.Place(ring.rectTransform, new Vector2(1f, 1f), new Vector2(0.5f, 0.5f), new Vector2(-6f, -4f), new Vector2(54f, 54f));
            var disc = UiFactory.CreateImage("Disc", ring.transform, new Color(0.13f, 0.82f, 0.45f)); disc.sprite = t.circle; disc.raycastTarget = false;
            UiFactory.Place(disc.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(46f, 46f));
            var tick = UiFactory.CreateImage("Tick", disc.transform, Color.white); tick.sprite = t.Icon(UiIcon.Check); tick.raycastTarget = false; tick.preserveAspect = true;
            UiFactory.Place(tick.rectTransform, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(34f, 34f));

            v.label = KitFactory.Text(t, "Name", cell, country.name, t.smallSize, TextAlignmentOptions.Center, true, v._labelNormal);
            UiFactory.Place(v.label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -TileSize - 14f), new Vector2(CellWidth - 2f, 40f));
            v.label.enableAutoSizing = true; v.label.fontSizeMax = t.smallSize; v.label.fontSizeMin = t.smallSize * 0.62f;
            v.SetSelected(false);
            return v;
        }

        public void SetSelected(bool selected)
        {
            Selected = selected;
            tile.localScale = selected ? new Vector3(SelectedScale, SelectedScale, 1f) : Vector3.one;
            frame.sprite = selected ? _frameSelected : _frameNormal;
            glow.gameObject.SetActive(selected); badge.gameObject.SetActive(selected);
            label.color = selected ? _labelSelected : _labelNormal;
        }
    }
}
