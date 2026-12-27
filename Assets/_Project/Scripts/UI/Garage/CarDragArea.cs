using UnityEngine;
using UnityEngine.EventSystems;

namespace RealDrive.UI
{
    /// <summary>Full-screen transparent area BEHIND the garage buttons: drags that start here turn the car. Only the first finger counts; vertical movement is ignored.</summary>
    public sealed class CarDragArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IInitializePotentialDragHandler, IDragHandler
    {
        public GarageCarViewer viewer;
        const int None = int.MinValue;
        int _pointer = None;

        public bool Dragging => _pointer != None;

        public void OnPointerDown(PointerEventData e)
        {
            if (_pointer != None || viewer == null) return;
            _pointer = e.pointerId;
            viewer.Rotator.ScreenWidth = Screen.width;
            viewer.Rotator.OnPress();
        }

        public void OnInitializePotentialDrag(PointerEventData e) { e.useDragThreshold = false; }

        public void OnDrag(PointerEventData e)
        {
            if (e.pointerId != _pointer || viewer == null) return;
            viewer.Rotator.OnDrag(e.delta.x);
        }

        public void OnPointerUp(PointerEventData e)
        {
            if (e.pointerId != _pointer) return;
            Release();
        }

        void Release()
        {
            _pointer = None;
            if (viewer != null) viewer.Rotator.OnRelease();
        }

        void OnDisable() { if (_pointer != None) Release(); }
    }
}
