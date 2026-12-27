using UnityEngine;
using UnityEngine.EventSystems;

namespace RealDrive.UI
{
    /// <summary>Clickable (transparent, >= 90 px high) hit area of one <see cref="SegmentedSelector"/> option.</summary>
    public sealed class SegmentedOption : MonoBehaviour, IPointerClickHandler
    {
        public SegmentedSelector owner; public int index;
        public void OnPointerClick(PointerEventData e) { if (owner != null) owner.Pick(index); }
    }
}
