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
            var art = SlantArt.Need();
            var dim = UiFactory.CreateImage("CreateDialog", parent, Color.black); UiFactory.Stretch(dim.rectTransform);
            var d = dim.gameObject.AddComponent<CreateProfileDialog>();
            UIBackground.Build(dim.transform, BackgroundId.SharedRoad, t.backgroundGradient); SlantDialog.Dim(dim.transform, SlantDialog.Shade);
            var c = new Vector2(0.5f, 0.5f);
            var panel = SlantDialog.Box(art, "Panel", dim.transform, Vector2.zero, new Vector2(740f, 560f) * SlantKit.U);

            d.titleText = SlantDialog.Title(art, panel.transform, "NEW DRIVER", 30f, 26f, 680f, 72f, 64f);

            // name field
            var outline = SlantKit.Pic("NameFieldOutline", panel.transform, null, SlantKit.Gold); SlantKit.Put(outline.rectTransform, 80f, 134f, 580f, 84f);
            var field = SlantKit.Pic("NameField", panel.transform, null, SlantKit.Hex(0x05070d)); field.raycastTarget = true; SlantKit.Put(field.rectTransform, 81.6f, 135.6f, 576.8f, 80.8f);
            var viewport = UiFactory.CreateRect("TextViewport", field.transform); UiFactory.Stretch(viewport); viewport.offsetMin = new Vector2(34f, 8f); viewport.offsetMax = new Vector2(-34f, -8f);
            viewport.gameObject.AddComponent<RectMask2D>();
            var txt = SlantKit.Text(art, "Text", viewport, "", SlantWeight.Bold, 36f, Color.white); UiFactory.Stretch(txt.rectTransform); txt.fontStyle = FontStyles.Normal; txt.enableAutoSizing = false; txt.raycastTarget = true;
            var ph = SlantKit.Text(art, "Placeholder", viewport, "ENTER NAME", SlantWeight.Bold, 36f, SlantKit.Hex(0x59637a)); UiFactory.Stretch(ph.rectTransform);
            d.input = field.gameObject.AddComponent<TMP_InputField>();
            d.input.textViewport = viewport; d.input.textComponent = txt; d.input.placeholder = ph; d.input.targetGraphic = field; d.input.transition = Selectable.Transition.None;
            d.input.characterLimit = ProfileService.MaxNameLength; d.input.lineType = TMP_InputField.LineType.SingleLine; d.input.contentType = TMP_InputField.ContentType.Standard;
            d.input.caretColor = Color.white; d.input.customCaretColor = true; d.input.selectionColor = new Color(1f, 0.76f, 0.1f, 0.45f);
            d.input.richText = false; d.input.pointSize = txt.fontSize;

            d.errorText = SlantDialog.Line(art, "Error", panel.transform, "", 40f, 220f, 660f, 28f, 20f, SlantKit.Hex(0xff7a6c), 1f);
            var lbl = SlantDialog.Line(art, "ColorLabel", panel.transform, "AVATAR COLOUR", 120f, 246f, 500f, 32f, 22f, SlantKit.Gold, 5f);

            for (int i = 0; i < ProfileService.ColorCount; i++)
            {
                float x = 149f + i * 96f, y = 329f;   // centres, layout pixels
                var at = new Vector2(x, -y) * SlantKit.U;
                var ring = SlantKit.Pic("Ring" + i, panel.transform, art.dotRing); UiFactory.Place(ring.rectTransform, new Vector2(0f, 1f), c, at, new Vector2(102f, 102f));
                var dot = SlantKit.Pic("Color" + i, panel.transform, t.circle, ProfileFlow.ColorFor(i)); dot.raycastTarget = true; UiFactory.Place(dot.rectTransform, new Vector2(0f, 1f), c, at, new Vector2(78f, 78f));
                dot.raycastPadding = new Vector4(-9f, -9f, -9f, -9f);
                var gloss = SlantKit.Pic("Gloss", dot.transform, art.dotGloss); UiFactory.Stretch(gloss.rectTransform);
                var btn = dot.gameObject.AddComponent<Button>(); btn.targetGraphic = dot; btn.transition = Selectable.Transition.None;
                d.colorDots[i] = dot; d.colorRings[i] = ring;
            }

            var upper = new System.Collections.Generic.List<RectTransform>(); foreach (RectTransform r in panel.transform) upper.Add(r);
            // hung from the middle of the panel, so that the higher edit layout can move them
            var half0 = panel.rectTransform.sizeDelta * 0.5f;
            foreach (var r in upper) { var at = r.anchoredPosition; r.anchorMin = r.anchorMax = c; r.anchoredPosition = new Vector2(at.x - half0.x, at.y + half0.y); }
            d.panel = panel.rectTransform; d.upper = upper.ToArray();

            // the buttons hang from the middle of the panel: the edit layout moves them down
            UIButton Make(string name, string label, SlantDialog.Look look, float x, float w, float size, Sprite icon = null)
            {
                var b = SlantDialog.Button(art, name, panel.transform, label, look, x, 436f, w, 82f, size, icon);
                var r = (RectTransform)b.transform; var at = r.anchoredPosition; var half = panel.rectTransform.sizeDelta * 0.5f;
                r.anchorMin = r.anchorMax = c; r.anchoredPosition = new Vector2(at.x - half.x, at.y + half.y); return b;
            }
            d.confirm = Make("Confirm", "CONFIRM", SlantDialog.Look.Gold, 50f, 300f, 42f, art.iconCheck);
            d.skip = Make("Skip", "SKIP", SlantDialog.Look.Dark, 368f, 150f, 34f);
            d.cancel = Make("Cancel", "CANCEL", SlantDialog.Look.Red, 536f, 160f, 34f);
            SlantDialog.Shine(t, art, d.confirm);
            // COUNTRY and GENDER of an existing driver
            UIButton Row(string name, string label, float x, float w)
            {
                var b = SlantDialog.Button(art, name, panel.transform, label, SlantDialog.Look.Dark, 0f, 0f, w, 68f, 32f);
                var r = (RectTransform)b.transform; r.anchorMin = r.anchorMax = c; r.anchoredPosition = new Vector2(x, -125f); return b;
            }
            d.countryButton = Row("Country", "COUNTRY", -155f, 376f);
            d.genderButton = Row("Gender", "GENDER", 245f, 232f);
            d.countryButton.gameObject.SetActive(false); d.genderButton.gameObject.SetActive(false);
            var appear = dim.gameObject.AddComponent<SlantAppear>(); appear.target = panel.rectTransform; appear.group = panel.gameObject.AddComponent<CanvasGroup>();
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
