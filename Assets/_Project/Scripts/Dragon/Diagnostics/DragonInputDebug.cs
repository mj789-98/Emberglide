using UnityEngine;

namespace Emberglide.Dragon.Diagnostics
{
    /// <summary>
    /// Reports raw input as it arrives, so a touch layout can be verified by thumb.
    ///
    /// All four GDD 14 buttons now drive a verb, so this is no longer proving that a dead
    /// button registered. It stays because it separates "the touch control missed my thumb"
    /// from "the verb found nothing to act on" — two failures that look identical in play.
    ///
    /// Deliberately NOT editor-only: the whole point is to read it in a device build. Remove
    /// the component at Phase 7.
    /// </summary>
    public sealed class DragonInputDebug : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;

        [Tooltip("Write every press and release to the console. Turn off once the layout is confirmed.")]
        [SerializeField] private bool _logToConsole = true;

        [Tooltip("How long a tap stays lit on the HUD readout, in seconds.")]
        [SerializeField] private float _flashDuration = 0.35f;

        private bool _flapWasHeld;
        private bool _fireWasHeld;

        private float _roarFlash;
        private float _grabFlash;

        public Vector2 Steer { get; private set; }
        public bool FlapHeld { get; private set; }
        public bool FireHeld { get; private set; }
        public bool RoarFlashing => _roarFlash > 0f;
        public bool GrabFlashing => _grabFlash > 0f;

        private void Awake()
        {
            if (_dragon == null)
            {
                _dragon = GetComponent<DragonController>();
            }
        }

        // Update rather than FixedUpdate: WasPressedThisFrame is frame-scoped, and polling it
        // on the physics clock would miss or double-count taps.
        private void Update()
        {
            if (_dragon == null || _dragon.Input == null)
            {
                return;
            }

            DragonInput input = _dragon.Input;

            Steer = input.Steer;
            FlapHeld = input.FlapHeld;
            FireHeld = input.FireHeld;

            ReportHold("FLAP", FlapHeld, ref _flapWasHeld, " -> drives Flap state");
            ReportHold("FIRE", FireHeld, ref _fireWasHeld, " -> breath cone");

            if (input.RoarPressed)
            {
                _roarFlash = _flashDuration;
                Log("ROAR tapped");
            }

            if (input.GrabPressed)
            {
                _grabFlash = _flashDuration;
                Log("GRAB tapped");
            }

            _roarFlash = Mathf.Max(0f, _roarFlash - Time.unscaledDeltaTime);
            _grabFlash = Mathf.Max(0f, _grabFlash - Time.unscaledDeltaTime);
        }

        private void ReportHold(string label, bool held, ref bool wasHeld, string note)
        {
            if (held == wasHeld)
            {
                return;
            }

            wasHeld = held;
            Log(held ? label + " pressed" + note : label + " released");
        }

        private void Log(string message)
        {
            if (_logToConsole)
            {
                Debug.Log("[Input] " + message);
            }
        }
    }
}
