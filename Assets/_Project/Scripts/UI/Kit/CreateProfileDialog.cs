using System;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>"New driver" dialog (kit panel style): name field (max 12, letters/digits/spaces, trimmed), 6 avatar colours, CONFIRM / SKIP / CANCEL. CONFIRM is always active: an empty name is passed on as "" and the caller uses a random one.
    /// <see cref="OpenEdit"/> shows the same dialog for an existing driver: SAVE / CANCEL and the buttons that change country and gender.</summary>
    public sealed class CreateProfileDialog : MonoBehaviour
    {
        public TMP_InputField input;
        public TextMeshProUGUI titleText, errorText;
        public UIButton confirm, cancel, skip, countryButton, genderButton;
        /// <summary>The dialog's panel, and everything on it that moves up in the edit layout to make room for the COUNTRY / GENDER row.</summary>
        public RectTransform panel; public RectTransform[] upper;
        public const float EditExtraHeight = 110f;
        public Image[] colorDots = new Image[ProfileService.ColorCount];
        public Image[] colorRings = new Image[ProfileService.ColorCount];

        Action<string, int> _onConfirm; Action<string> _onScreen;
        int _color; bool _edit;

        public bool IsOpen => gameObject.activeSelf;
        public bool IsEdit => _edit;
        public int SelectedColor => _color;
        public string RawName => input != null ? input.text : "";

        public static CreateProfileDialog Build(UITheme t, Transform parent)
        {
            var dim = UiFactory.CreateImage("CreateDialog", parent, new Color(0f, 0.02f, 0.06f, 0.82f)); UiFactory.Stretch(dim.rectTransform);
            var d = dim.gameObject.AddComponent<CreateProfileDialog>();
            var panel = KitFactory.Panel(t, "Panel", dim.transform, new Vector2(900, 660));
            var c = new Vector2(0.5f, 0.5f);

            var ban = KitFactory.Banner(t, "TitleBanner", panel.transform, new Vector2(560, 92));
            UiFactory.Place(ban.rectTransform, new Vector2(0.5f, 1f), new Vector2(0.5f, 0.5f), new Vector2(0, 0), new Vector2(560, 92));
            d.titleText = KitFactory.Text(t, "Title", ban.transform, "NEW DRIVER", 40, TextAlignmentOptions.Center, true);
            UiFactory.Stretch(d.titleText.rectTransform); d.titleText.rectTransform.offsetMin = new Vector2(20, 8); d.titleText.rectTransform.offsetMax = new Vector2(-20, 0);

            // name field
            var outline = UiFactory.CreateImage("NameFieldOutline", panel.transform, new Color(t.cyan.r, t.cyan.g, t.cyan.b, 0.7f)); outline.sprite = t.roundedRect; outline.type = Image.Type.Sliced; outline.raycastTarget = false;
            UiFactory.Place(outline.rectTransform, c, c, new Vector2(0, 140), new Vector2(726, 96));
            var field = UiFactory.CreateImage("NameField", panel.transform, new Color(0.02f, 0.05f, 0.14f, 1f)); field.sprite = t.roundedRect; field.type = Image.Type.Sliced;
            UiFactory.Place(field.rectTransform, c, c, new Vector2(0, 140), new Vector2(720, 90));
            var viewport = UiFactory.CreateRect("TextViewport", field.transform); UiFactory.Stretch(viewport); viewport.offsetMin = new Vector2(26, 8); viewport.offsetMax = new Vector2(-26, -8);
            viewport.gameObject.AddComponent<RectMask2D>();
            var txt = KitFactory.Text(t, "Text", viewport, "", t.bodySize + 2, TextAlignmentOptions.Left, false); UiFactory.Stretch(txt.rectTransform);
            txt.raycastTarget = true;
            var ph = KitFactory.Text(t, "Placeholder", viewport, "ENTER NAME", t.bodySize + 2, TextAlignmentOptions.Left, false, t.mutedText); UiFactory.Stretch(ph.rectTransform);
            d.input = field.gameObject.AddComponent<TMP_InputField>();
            d.input.textViewport = viewport; d.input.textComponent = txt; d.input.placeholder = ph; d.input.targetGraphic = field;
            d.input.characterLimit = ProfileService.MaxNameLength; d.input.lineType = TMP_InputField.LineType.SingleLine; d.input.contentType = TMP_InputField.ContentType.Standard;
            d.input.caretColor = Color.white; d.input.customCaretColor = true; d.input.selectionColor = new Color(t.electricBlue.r, t.electricBlue.g, t.electricBlue.b, 0.5f);
            d.input.richText = false; d.input.pointSize = txt.fontSize;

            d.errorText = KitFactory.Text(t, "Error", panel.transform, "", t.smallSize, TextAlignmentOptions.Center, false, new Color(1f, 0.45f, 0.45f));
            UiFactory.Place(d.errorText.rectTransform, c, c, new Vector2(0, 70), new Vector2(760, 40));

            var lbl = KitFactory.Text(t, "ColorLabel", panel.transform, "AVATAR COLOUR", t.smallSize, TextAlignmentOptions.Center, false, t.cyan);
            UiFactory.Place(lbl.rectTransform, c, c, new Vector2(0, 18), new Vector2(500, 36));

            for (int i = 0; i < ProfileService.ColorCount; i++)
            {
                float x = (i - 2.5f) * 118f;
                var ring = UiFactory.CreateImage("Ring" + i, panel.transform, Color.white); ring.sprite = t.circle; ring.raycastTarget = false;
                UiFactory.Place(ring.rectTransform, c, c, new Vector2(x, -52), new Vector2(98, 98));
                var dot = UiFactory.CreateImage("Color" + i, panel.transform, ProfileFlow.ColorFor(i)); dot.sprite = t.circle;
                UiFactory.Place(dot.rectTransform, c, c, new Vector2(x, -52), new Vector2(80, 80));
                var btn = dot.gameObject.AddComponent<Button>(); btn.targetGraphic = dot; btn.transition = Selectable.Transition.None;
                d.colorDots[i] = dot; d.colorRings[i] = ring;
            }

            var upper = new System.Collections.Generic.List<RectTransform>(); foreach (RectTransform r in panel.transform) if (r != ban.rectTransform) upper.Add(r);
            d.panel = panel.rectTransform; d.upper = upper.ToArray();

            d.confirm = KitFactory.Button(t, "Confirm", panel.transform, "CONFIRM", ButtonVariant.Green, new Vector2(330, t.buttonHeight));
            UiFactory.Place((RectTransform)d.confirm.transform, c, c, new Vector2(-240, -235), new Vector2(330, t.buttonHeight));
            d.skip = KitFactory.Button(t, "Skip", panel.transform, "SKIP", ButtonVariant.Blue, new Vector2(220, 84), UiIcon.None, null, false);
            UiFactory.Place((RectTransform)d.skip.transform, c, c, new Vector2(55, -235), new Vector2(220, 84));
            d.cancel = KitFactory.Button(t, "Cancel", panel.transform, "CANCEL", ButtonVariant.Red, new Vector2(220, t.buttonHeight), UiIcon.None, null, false);
            UiFactory.Place((RectTransform)d.cancel.transform, c, c, new Vector2(295, -235), new Vector2(220, t.buttonHeight));
            d.countryButton = KitFactory.Button(t, "Country", panel.transform, "COUNTRY", ButtonVariant.Blue, new Vector2(470, 84), UiIcon.None, null, false);
            UiFactory.Place((RectTransform)d.countryButton.transform, c, c, new Vector2(-155, -125), new Vector2(470, 84));
            d.genderButton = KitFactory.Button(t, "Gender", panel.transform, "GENDER", ButtonVariant.Blue, new Vector2(290, 84), UiIcon.None, null, false);
            UiFactory.Place((RectTransform)d.genderButton.transform, c, c, new Vector2(245, -125), new Vector2(290, 84));
            d.countryButton.gameObject.SetActive(false); d.genderButton.gameObject.SetActive(false);
            dim.gameObject.SetActive(false);
            return d;
        }

        bool _wired;
        void Awake() { Wire(); }

        void Wire()
        {
            if (_wired || input == null || confirm == null || cancel == null) return;   // Build adds this component before the fields exist
            _wired = true;
            // listeners and delegates are not serialized: wire them at runtime
            input.onValidateInput = (text, index, ch) => ProfileService.IsAllowedChar(ch) ? ch : '\0';
            input.onValueChanged.AddListener(_ => Refresh());
            for (int i = 0; i < colorDots.Length; i++) { int k = i; colorDots[i].GetComponent<Button>().onClick.AddListener(() => SelectColor(k)); }
            confirm.Clicked += Confirm; skip.Clicked += Skip;
            countryButton.Clicked += () => ToScreen(SceneNames.Country); genderButton.Clicked += () => ToScreen(SceneNames.Gender);
            cancel.Clicked += Close;
        }

        /// <summary>Shows the dialog with an empty name and the first colour.</summary>
        public void Open(Action<string, int> onConfirm, int startColor = 0)
        {
            Show(onConfirm, null, "", startColor, false);
        }

        /// <summary>The dialog for an existing driver. `onScreen` gets the scene to open for COUNTRY or GENDER; name and colour are saved before.</summary>
        public void OpenEdit(ProfileEntry driver, Action<string, int> onConfirm, Action<string> onScreen)
        {
            countryButton.label.text = "COUNTRY: " + (driver.countryCode.Length > 0 ? CountryData.NameOf(driver.countryCode) : "NONE");
            genderButton.label.text = "GENDER: " + (driver.gender == Gender.Female ? "FEMALE" : driver.gender == Gender.Male ? "MALE" : "NONE");
            Show(onConfirm, onScreen, driver.name, driver.colorIndex, true);
        }

        void Show(Action<string, int> onConfirm, Action<string> onScreen, string text, int color, bool edit)
        {
            Wire(); _onConfirm = onConfirm; _onScreen = onScreen; Layout(edit); input.SetTextWithoutNotify(text); SelectColor(color);
            gameObject.SetActive(true); Refresh(); Sfx.Play(SfxId.UiOpen, 0.7f);
        }

        /// <summary>Edit: a higher panel, the upper part moves up, the buttons move down and the COUNTRY / GENDER row appears between them.</summary>
        void Layout(bool edit)
        {
            if (_edit != edit)
            {
                float d = (edit ? 0.5f : -0.5f) * EditExtraHeight; _edit = edit;
                panel.sizeDelta += new Vector2(0f, 2f * d);
                foreach (var r in upper) r.anchoredPosition += new Vector2(0f, d);
                foreach (var b in new[] { confirm, skip, cancel }) ((RectTransform)b.transform).anchoredPosition -= new Vector2(0f, d);
            }
            titleText.text = edit ? "EDIT DRIVER" : "NEW DRIVER"; confirm.label.text = edit ? "SAVE" : "CONFIRM";
            skip.gameObject.SetActive(!edit); countryButton.gameObject.SetActive(edit); genderButton.gameObject.SetActive(edit);
        }

        public void Close() { if (gameObject.activeSelf) Sfx.Play(SfxId.UiClose, 0.7f); gameObject.SetActive(false); _onConfirm = null; _onScreen = null; }

        public void SetName(string s) { input.text = s; Refresh(); }

        public void SelectColor(int i)
        {
            _color = Mathf.Clamp(i, 0, ProfileService.ColorCount - 1);
            for (int k = 0; k < colorRings.Length; k++) colorRings[k].gameObject.SetActive(k == _color);
        }

        /// <summary>The hint under the name. The field itself refuses other characters and stops at 12, so a player does not see it; CONFIRM is never blocked (<see cref="ProfileService.CleanName"/>).</summary>
        public NameError Refresh()
        {
            var err = ProfileService.ValidateName(input.text, out _);
            errorText.text = err == NameError.TooLong ? "MAX 12 CHARACTERS" : err == NameError.BadCharacter ? "LETTERS, NUMBERS AND SPACES ONLY" : "";
            return err;
        }

        public void Confirm() => Finish(ProfileService.CleanName(input.text));

        /// <summary>SKIP: no name, whatever is typed; the caller uses a random one.</summary>
        public void Skip() => Finish("");

        void Finish(string name)
        {
            var cb = _onConfirm; if (cb == null) return;
            gameObject.SetActive(false); _onConfirm = null; _onScreen = null; Sfx.Play(SfxId.UiClose, 0.7f);
            cb(name, _color);
        }

        void ToScreen(string scene) { var open = _onScreen; Confirm(); open?.Invoke(scene); }
    }
}
