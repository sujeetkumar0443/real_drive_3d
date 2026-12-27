using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace RealDrive.UI
{
    /// <summary>
    /// A button that is "held" while at least one pointer is down on it. Each touch has its own pointer id,
    /// so several HoldButtons can be held at the same time (steer + gas + handbrake = multi-touch).
    /// </summary>
    public sealed class HoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        readonly HashSet<int> _pointers = new HashSet<int>();
        Image _image;
        Color _idle, _held;

        public bool IsHeld => _pointers.Count > 0;

        public void Setup(Image image, Color idle, Color held)
        {
            _image = image; _idle = idle; _held = held;
            Refresh();
        }

        public void OnPointerDown(PointerEventData e) { _pointers.Add(e.pointerId); Refresh(); }
        public void OnPointerUp(PointerEventData e) { _pointers.Remove(e.pointerId); Refresh(); }
        public void OnPointerExit(PointerEventData e) { _pointers.Remove(e.pointerId); Refresh(); }
        void OnDisable() { _pointers.Clear(); Refresh(); }

        void Refresh()
        {
            if (_image != null) _image.color = IsHeld ? _held : _idle;
        }
    }
}
