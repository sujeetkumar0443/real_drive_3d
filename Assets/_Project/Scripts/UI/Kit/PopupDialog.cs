using System;
using RealDrive.Core;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace RealDrive.UI
{
        /// <summary>Message dialog with two buttons (YES green / NO orange). Returns the root; assign the actions on the returned component.</summary>
        public sealed class PopupDialog : MonoBehaviour
        {
            public TextMeshProUGUI message, titleText; public UIButton yes, no;
            public void Show(string title, string text, Action onYes, Action onNo = null)
            {
                titleText.text = title; message.text = text; gameObject.SetActive(true); Sfx.Play(SfxId.UiOpen, 0.7f);
                yes.Clicked -= _y; no.Clicked -= _n; _y = () => { Hide(); onYes?.Invoke(); }; _n = () => { Hide(); onNo?.Invoke(); };
                yes.Clicked += _y; no.Clicked += _n;
            }
            Action _y, _n;

            /// <summary>Closes without an answer (with the close sound when it was open).</summary>
            public void Hide() { if (!gameObject.activeSelf) return; gameObject.SetActive(false); Sfx.Play(SfxId.UiClose, 0.7f); }
        }
}
