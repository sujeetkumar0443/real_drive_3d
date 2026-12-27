using System;
using TMPro;
using UnityEngine.UI;
using UnityEngine;

namespace RealDrive.UI
{
        /// <summary>Dark navy band with a light cyan bottom line: red square BACK button, avatar + name + level, coin pill with plus button.</summary>
        public sealed class TopBar : MonoBehaviour
        {
            public UIButton back; public Button plus; public TextMeshProUGUI playerName, level, coins;
            public void SetCoins(int n) { coins.text = n.ToString("N0"); }
            public void SetProfile(string name, string levelText) { playerName.text = name; level.text = levelText; }
        }
}
