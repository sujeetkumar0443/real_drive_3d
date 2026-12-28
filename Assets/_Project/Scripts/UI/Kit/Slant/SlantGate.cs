using UnityEngine;

namespace RealDrive.UI
{
    /// <summary>A button that has not appeared yet cannot be tapped: its group lets taps through until `at` seconds after the screen appeared.</summary>
    public sealed class SlantGate : MonoBehaviour, ISlantTimed
    {
        public CanvasGroup group; public float at;
        public void Step(float time) { bool on = time >= at; if (group != null && group.blocksRaycasts != on) group.blocksRaycasts = on; }
    }
}
