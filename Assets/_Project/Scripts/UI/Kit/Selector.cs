using System;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace RealDrive.UI
{
        /// <summary>Selector: a few small buttons in a row, the active one red.</summary>
        public sealed class Selector : MonoBehaviour
        {
            public Image[] items; public int Index { get; private set; } public event Action<int> Changed; [SerializeField] UITheme _t;
            public void Init(UITheme t, Image[] i) { _t = t; items = i; }
            public void Select(int index, bool notify = true) { if (_t == null) _t = UITheme.Load(); Index = index; for (int k = 0; k < items.Length; k++) items[k].sprite = k == index ? _t.selectorOn : _t.selectorOff; if (notify) Changed?.Invoke(index); }
        }
}
