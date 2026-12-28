using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>One cell of the country grid: the flat flag in a rounded frame (gloss on top), the name under it. Selected = gold frame and glow, a little larger. All fields are assigned by <see cref="Build"/>.</summary>
    public sealed class CountryTileView : MonoBehaviour
    {
        /// <summary>`TileSize` is the width of the framed flag (4:3).</summary>
        public const float TileSize = 184f, TileHeight = 139f, CellWidth = 200f, CellHeight = 196f, SelectedScale = 1.08f, FlagInset = 5f;

        public string code;
        public RectTransform tile;
        public Image flag, gloss, frame, glow, badge;
        public TextMeshProUGUI label;
        public Button button;
        public bool Selected { get; private set; }

        [SerializeField] Sprite _frameNormal, _frameSelected;   // set by Build; serialized so the saved scene keeps its frames

        public static CountryTileView Build(SlantArt art, Transform parent, Country country)
        {
            var mid = new Vector2(0.5f, 0.5f);
            var cell = UiFactory.CreateRect("Tile_" + country.code, parent); cell.sizeDelta = new Vector2(CellWidth, CellHeight);
            cell.anchorMin = cell.anchorMax = new Vector2(0f, 1f); cell.pivot = new Vector2(0.5f, 1f);
            var v = cell.gameObject.AddComponent<CountryTileView>(); v.code = country.code;
            v._frameNormal = art.flagRing; v._frameSelected = art.flagRingOn;

            v.tile = UiFactory.CreateRect("Tile", cell); UiFactory.Place(v.tile, new Vector2(0.5f, 1f), mid, new Vector2(0f, -TileHeight * 0.5f), new Vector2(TileSize, TileHeight));   // pivot in the middle: the selected scale grows evenly
            v.glow = SlantKit.Pic("Glow", v.tile, art.boxGlow, new Color(1f, 0.69f, 0f, 0.9f)); v.glow.type = Image.Type.Sliced; v.glow.pixelsPerUnitMultiplier = 2.6f;
            UiFactory.Place(v.glow.rectTransform, mid, mid, Vector2.zero, new Vector2(TileSize + 36f, TileHeight + 36f));
            v.flag = SlantKit.Pic("Flag", v.tile, FlagLibrary.Get(country.code)); v.flag.preserveAspect = false;
            UiFactory.Place(v.flag.rectTransform, mid, mid, Vector2.zero, new Vector2(TileSize - 2f * FlagInset, TileHeight - 2f * FlagInset));
            v.gloss = SlantKit.Pic("Gloss", v.tile, art.flagGloss); UiFactory.Place(v.gloss.rectTransform, mid, mid, Vector2.zero, v.flag.rectTransform.sizeDelta);
            v.frame = SlantKit.Pic("Frame", v.tile, art.flagRing); v.frame.type = Image.Type.Sliced; v.frame.fillCenter = true; v.frame.raycastTarget = true; UiFactory.Stretch(v.frame.rectTransform);
            v.button = v.frame.gameObject.AddComponent<Button>(); v.button.targetGraphic = v.frame; v.button.transition = Selectable.Transition.None;

            // the second gold line of the chosen flag
            v.badge = SlantKit.Pic("Badge", v.tile, art.flagRingOn); v.badge.type = Image.Type.Sliced; UiFactory.Stretch(v.badge.rectTransform);
            v.badge.rectTransform.offsetMin = new Vector2(-2f, -2f); v.badge.rectTransform.offsetMax = new Vector2(2f, 2f);

            v.label = SlantKit.Text(art, "Name", cell, country.name, SlantWeight.Bold, 22f, Color.white, TextAlignmentOptions.Center);
            UiFactory.Place(v.label.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -TileHeight - 14f), new Vector2(CellWidth - 6f, 34f));
            v.SetSelected(false);
            return v;
        }

        public void SetSelected(bool selected)
        {
            Selected = selected;
            tile.localScale = selected ? new Vector3(SelectedScale, SelectedScale, 1f) : Vector3.one;
            frame.sprite = selected ? _frameSelected : _frameNormal;
            glow.gameObject.SetActive(selected); badge.gameObject.SetActive(selected);
        }
    }
}
