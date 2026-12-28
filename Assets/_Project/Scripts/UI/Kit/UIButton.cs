using System;
using RealDrive.Core;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// Slanted glossy kit button: variant sprites (normal / pressed / disabled), pressed scale animation, optional icon, click-sound hook and a click event.
    /// The scale animation does no work at rest. The component must stay enabled, otherwise the EventSystem never delivers clicks to it.
    /// </summary>
    [RequireComponent(typeof(Image))]
    public sealed class UIButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler, IPointerClickHandler
    {
        /// <summary>Hook for the click sound (set once by the audio code); called on every click of any button.</summary>
        public static Action<UIButton> ClickSound;

        public event Action Clicked;
        public TextMeshProUGUI label;
        public Image icon;
        [Tooltip("Only on the big main buttons (see KitFactory.Button).")] public UIShimmer shimmer;

        [SerializeField] ButtonSet _set;
        [SerializeField] ButtonVariant _variant;
        Image _image;
        RectTransform _rt;
        bool _interactable = true, _down;
        float _scale = 1f;
        const float PressedScale = 0.94f, Speed = 14f;

        public ButtonVariant Variant => _variant;
        /// <summary>For picture buttons: which part the button plays (main, plain, cancel).</summary>
        public void Mark(ButtonVariant variant) => _variant = variant;
        public bool Interactable { get => _interactable; set { _interactable = value; Apply(); } }

        public void Setup(UITheme theme, ButtonVariant variant, string text, UiIcon iconId = UiIcon.None)
        {
            _image = GetComponent<Image>(); _rt = (RectTransform)transform;
            _variant = variant; _set = theme.Button(variant);
            _image.type = Image.Type.Sliced; _image.raycastTarget = true;
            if (label == null) label = KitFactory.Text(theme, "Label", transform, text, theme.buttonTextSize, TextAlignmentOptions.Center, true);
            else label.text = text;
            label.fontSize = _rt.sizeDelta.y < KitFactory.LargeButtonHeight ? theme.smallSize - 2 : theme.buttonTextSize;
            var lr = label.rectTransform; UiFactory.Stretch(lr);
            // long labels shrink (to at least 60% of the size) instead of running over the slanted edge; margins keep the text inside the face
            label.enableAutoSizing = true; label.fontSizeMax = label.fontSize; label.fontSizeMin = label.fontSize * 0.6f;
            bool large = _rt.sizeDelta.y >= KitFactory.LargeButtonHeight;
            lr.offsetMin = new Vector2(large ? 46f : 40f, 0f); lr.offsetMax = new Vector2(large ? -46f : -40f, 0f);
            if (iconId != UiIcon.None)
            {
                if (icon == null) { icon = UiFactory.CreateImage("Icon", transform, Color.white); icon.raycastTarget = false; icon.preserveAspect = true; }
                icon.sprite = theme.Icon(iconId);
                var ir = icon.rectTransform; ir.pivot = new Vector2(0.5f, 0.5f);
                if (string.IsNullOrEmpty(text))
                {
                    // icon-only button: icon is 55% of the button height, centred in the face (a little above centre: the 3D band is under the face)
                    ir.anchorMin = ir.anchorMax = new Vector2(0.5f, 0.5f); ir.anchoredPosition = new Vector2(0f, _rt.sizeDelta.y * 0.04f);
                    float s = _rt.sizeDelta.y * 0.55f; ir.sizeDelta = new Vector2(s, s);
                }
                else
                {
                    ir.anchorMin = ir.anchorMax = new Vector2(0f, 0.5f); ir.anchoredPosition = new Vector2(62f, 2f); ir.sizeDelta = new Vector2(56f, 56f);
                    lr.offsetMin = new Vector2(104f, 0f);
                }
            }
            Apply();
        }

        /// <summary>Swaps the normal / pressed / disabled sprites of a set-up button (extra colour variants such as the Pause screen's indigo SETTINGS and the toggle buttons).</summary>
        public void UseSet(Sprite normal, Sprite pressed, Sprite disabled = null)
        {
            _set = new ButtonSet { normal = normal, pressed = pressed != null ? pressed : normal, disabled = disabled != null ? disabled : normal };
            Apply();
        }

        /// <summary>Plain sprite button (menu cards): the given sprites, no label or icon is created. Assign `label` yourself if you want the dim-on-disable.</summary>
        public void SetupSprites(Sprite normal, Sprite pressed = null, Sprite disabled = null)
        {
            _image = GetComponent<Image>(); _rt = (RectTransform)transform;
            _set = new ButtonSet { normal = normal, pressed = pressed != null ? pressed : normal, disabled = disabled != null ? disabled : normal };
            _image.sprite = normal; _image.type = Image.Type.Simple; _image.preserveAspect = false; _image.raycastTarget = true;
        }

        void Apply()
        {
            if (_image == null) return;
            _image.sprite = !_interactable ? _set.disabled : (_down ? _set.pressed : _set.normal);
            if (label != null) label.alpha = _interactable ? 1f : 0.55f;
            if (shimmer != null) shimmer.Suppressed = !_interactable;
        }

        public void OnPointerDown(PointerEventData e) { if (!_interactable) return; _down = true; Apply(); }
        public void OnPointerUp(PointerEventData e) { _down = false; Apply(); }
        public void OnPointerExit(PointerEventData e) { _down = false; Apply(); }
        public void OnPointerClick(PointerEventData e) { if (!_interactable || Ads.InputBlocked) return; ClickSound?.Invoke(this); Clicked?.Invoke(); }

        /// <summary>Invoke the click from code (tests / back button).</summary>
        public void Click() { if (_interactable && !Ads.InputBlocked) { ClickSound?.Invoke(this); Clicked?.Invoke(); } }

        void Update()
        {
            float target = _down && _interactable ? PressedScale : 1f;
            if (Mathf.Approximately(_scale, target)) return;   // idle: nothing to do. NEVER disable this component: a disabled behaviour receives no pointer events (ExecuteEvents skips it)
            _scale = Mathf.MoveTowards(_scale, target, Speed * 0.1f * Time.unscaledDeltaTime);
            _rt.localScale = new Vector3(_scale, _scale, 1f);
        }

        void Awake() { _image = GetComponent<Image>(); _rt = (RectTransform)transform; }
    }
}

