using System;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace RealDrive.UI
{
        /// <summary>Card: rounded blue-purple gradient frame, green "MODE 01" tag, green outline when selected, dimmed with a lock when locked.</summary>
        public sealed class Card : MonoBehaviour
        {
            public Image frame, dim; public Image lockIcon; [SerializeField] UITheme _t;
            public void Init(UITheme t, Image f, Image d, Image l) { _t = t; frame = f; dim = d; lockIcon = l; }
            public void SetSelected(bool s) { frame.sprite = s ? _t.cardFrameSelected : _t.cardFrame; }
            public void SetLocked(bool locked) { dim.gameObject.SetActive(locked); lockIcon.gameObject.SetActive(locked); }
        }
}
