using Emberglide.Core;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Emberglide.UI
{
    /// <summary>
    /// An invisible drag surface covering the right half of the screen. Dragging it orbits
    /// the camera around the dragon; it never touches flight.
    ///
    /// It sits behind the Flap/Fire/Roar/Grab cluster in the hierarchy, so a press that
    /// lands on a button goes to the button and only empty space becomes a look drag.
    /// </summary>
    public sealed class FreeLookArea : MonoBehaviour, ILookInput, IDragHandler, IPointerDownHandler, IPointerUpHandler
    {
        private Vector2 _accumulated;
        private int _activePointerId = int.MinValue;

        public bool IsLooking { get; private set; }

        public Vector2 ConsumeDelta()
        {
            Vector2 delta = _accumulated;
            _accumulated = Vector2.zero;
            return delta;
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            // First finger down wins. Without this a second thumb landing on the look area
            // would fight the first for control of the camera.
            if (IsLooking)
            {
                return;
            }

            _activePointerId = eventData.pointerId;
            IsLooking = true;
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData.pointerId != _activePointerId)
            {
                return;
            }

            // Normalised to screen height so the same swipe gives the same rotation on a
            // 720p phone and a tablet.
            float scale = 1f / Mathf.Max(1f, Screen.height);
            _accumulated += eventData.delta * scale;
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.pointerId != _activePointerId)
            {
                return;
            }

            _activePointerId = int.MinValue;
            IsLooking = false;
        }

        private void OnDisable()
        {
            IsLooking = false;
            _accumulated = Vector2.zero;
            _activePointerId = int.MinValue;
        }
    }
}
