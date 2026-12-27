using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>What the level manager tells the mission part of a HUD (the gameplay HUD, or the old placeholder bar when the new HUD is not in the scene).</summary>
    public interface IMissionHud
    {
        void Show(string title);
        void Hide();
        void SetCountdown(int n);
        void SetObjective(string text);
        void SetTrip(int index, int count);
        /// <summary>Seconds left in this trip.</summary>
        void SetTimer(float secondsLeft);
        /// <summary>Live mood 0-100; active = false before boarding (the bar shows 100 and greys out).</summary>
        void SetMood(float mood, bool active);
        void ShowDrop(float percent);
        /// <summary>Target of the current leg: its world position, the distance to show (route length when known) and where the arrow should point (`guide`, the next navigation point; equal to the target when there is no route).</summary>
        void SetTarget(bool hasTarget, Vector3 worldTarget, float metres, bool pickup, Vector3 guide);
        /// <summary>PROMPT_63: the passenger gets in (pickup) or the car stands at the drop-off: the progress ring (0-1) takes the place of arrow and distance. paused = the car moved away, the ring stands still.</summary>
        void SetZone(bool show, float progress, bool pickup, bool paused);
    }
}
