using RealDrive.Navigation;
using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>The minimap as the level manager drives it: the old baked-texture <see cref="MinimapView"/> or the live gameplay-HUD minimap.</summary>
    public interface IMinimapView
    {
        void SetMap(MinimapData map);
        void Show();
        void Hide();
        bool Visible { get; }
        /// <summary>0 = pickup, 1 = drop-off.</summary>
        void SetMarker(int index, bool visible, Vector3 world);
        void SetRoute(NavRoute route, int version);
        void UpdateView(Vector3 playerPos, float yawDeg);
        /// <summary>The route guidance whose next turn the map shows (PROMPT_64).</summary>
        void SetGuide(NavigationService nav);
    }
}
