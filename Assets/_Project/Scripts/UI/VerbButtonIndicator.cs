using Emberglide.Dragon;
using Emberglide.Dragon.Verbs;
using UnityEngine;
using UnityEngine.UI;

namespace Emberglide.UI
{
    /// <summary>Which verb a <see cref="VerbButtonIndicator"/> reports on.</summary>
    public enum VerbMeter
    {
        /// <summary>A drainable pool with a lockout: shows how much is left, and where the relight point is.</summary>
        Fire,

        /// <summary>A discrete cooldown: shows how long until it can be used again.</summary>
        Roar
    }

    /// <summary>
    /// Reports a verb's readiness on its own touch button (GDD 5.2, 5.4, 14).
    ///
    /// Deliberately NOT the same treatment as the flap stamina bar. Flap is held for seconds at
    /// a time and wants a continuous precise read, so it keeps its side bar. Fire and roar are
    /// glance-and-go, and putting their state on the control removes the eye travel entirely.
    ///
    /// THE ARC AVOIDS THE THUMB. A full ring is the obvious shape and it is partly wrong here:
    /// in landscape the right thumb approaches this cluster from the bottom-right and covers
    /// the button exactly while fire is held, which is the one moment the fuel reading matters.
    /// The gauge is a partial arc across the top instead, so the whole of it stays visible with
    /// a thumb on the button.
    ///
    /// QUIET WHEN NOMINAL. At full fuel or off cooldown the arc fades almost out. Four buttons
    /// each carrying a permanently animating ring would compete with the dragon, which is the
    /// one thing the player has to keep track of — the same reason the speed lines are emitted
    /// from a ring rather than across the middle of the screen.
    ///
    /// A pure OBSERVER: it reads verb state and draws. No verb depends on it.
    /// </summary>
    public sealed class VerbButtonIndicator : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;
        [SerializeField] private VerbMeter _verb = VerbMeter.Fire;

        [Header("Parts")]
        [Tooltip("Dim arc showing the gauge's full span.")]
        [SerializeField] private Image _track;

        [Tooltip("Bright arc showing the current value.")]
        [SerializeField] private Image _fill;

        [Tooltip("Marker at the lockout threshold. Fire only; leave empty for roar.")]
        [SerializeField] private RectTransform _thresholdTick;

        [Tooltip("The button's own graphic, dimmed while the verb is unavailable.")]
        [SerializeField] private Image _buttonImage;

        [SerializeField] private CanvasGroup _group;

        [Header("Shape")]
        [Tooltip("Fraction of a full circle the gauge spans. 0.55 is ~198 degrees, starting at the left and sweeping over the top.")]
        [SerializeField, Range(0.15f, 1f)] private float _arcSpan = 0.55f;

        [Tooltip("Radius of the tick from the button centre, as a fraction of the button's width.")]
        [SerializeField] private float _tickRadius = 0.43f;

        [Header("Colours")]
        [SerializeField] private Color _readyColor = new Color(1f, 0.78f, 0.35f);
        [SerializeField] private Color _lowColor = new Color(0.95f, 0.35f, 0.22f);
        [SerializeField] private Color _lockedColor = new Color(0.55f, 0.58f, 0.66f);

        [Header("Feel")]
        [Tooltip("Arc opacity when the verb is fully ready and there is nothing to say.")]
        [SerializeField, Range(0f, 1f)] private float _idleAlpha = 0.14f;

        [Tooltip("Seconds the ready flash takes to decay.")]
        [SerializeField] private float _flashDecay = 2.5f;

        [SerializeField] private float _buttonDimAlpha = 0.28f;

        private float _flash;
        private bool _wasAvailable = true;
        private float _buttonBaseAlpha = 0.55f;
        private bool _tickPlaced;

        private void Awake()
        {
            if (_dragon == null)
            {
                GameObject player = GameObject.FindGameObjectWithTag("Player");
                _dragon = player != null ? player.GetComponent<DragonController>() : null;
            }

            if (_buttonImage != null)
            {
                _buttonBaseAlpha = _buttonImage.color.a;
            }

            ApplySpan();
        }

        private void OnValidate()
        {
            ApplySpan();
        }

        /// <summary>
        /// The track is drawn at the gauge's span, and the fill is a fraction OF that span —
        /// so a value of 1 lands exactly at the end of the visible arc rather than at the top
        /// of an invisible full circle.
        /// </summary>
        private void ApplySpan()
        {
            if (_track != null)
            {
                _track.fillAmount = _arcSpan;
            }

            PositionTick();
        }

        private void PositionTick()
        {
            if (_thresholdTick == null || _verb != VerbMeter.Fire)
            {
                return;
            }

            var parent = _thresholdTick.parent as RectTransform;
            float width = parent != null ? parent.rect.width : 100f;

            // Radial360 from the Left origin sweeping clockwise starts at 9 o'clock and runs
            // over the top, so the angle measured from straight up is (turn * 360) - 90.
            float turn = DragonBreath.RefireRatio * _arcSpan;
            float degrees = (turn * 360f) - 90f;
            float radians = degrees * Mathf.Deg2Rad;

            _thresholdTick.anchoredPosition = new Vector2(
                Mathf.Sin(radians) * width * _tickRadius,
                Mathf.Cos(radians) * width * _tickRadius);

            _thresholdTick.localRotation = Quaternion.Euler(0f, 0f, -degrees);
        }

        private void LateUpdate()
        {
            if (_dragon == null || _fill == null)
            {
                return;
            }

            if (!TryRead(out float value, out bool available))
            {
                return;
            }

            _fill.fillAmount = value * _arcSpan;

            // Locked out is its own state, not just "low". Holding the button here does
            // nothing, and a gauge that only shrank would read as a button that stopped working.
            Color colour = !available
                ? _lockedColor
                : Color.Lerp(_lowColor, _readyColor, Mathf.InverseLerp(0.15f, 0.6f, value));

            _fill.color = colour;

            if (available && !_wasAvailable)
            {
                _flash = 1f;
            }

            _wasAvailable = available;
            _flash = Mathf.Max(0f, _flash - (Time.unscaledDeltaTime * _flashDecay));

            if (_group != null)
            {
                bool nominal = available && value >= 0.999f;
                float target = nominal ? _idleAlpha : 1f;
                _group.alpha = Mathf.Clamp01(Mathf.Max(target, _flash));
            }

            if (_buttonImage != null)
            {
                Color c = _buttonImage.color;
                c.a = available ? _buttonBaseAlpha : _buttonBaseAlpha * _buttonDimAlpha;
                _buttonImage.color = c;
            }

            if (_thresholdTick != null)
            {
                // Placed on the first frame rather than in Awake: the tick is positioned from
                // the parent rect's width, and Awake runs before the canvas has laid anything
                // out, so that read comes back as whatever the rect was authored at.
                if (!_tickPlaced)
                {
                    PositionTick();
                    _tickPlaced = true;
                }

                // The mark only means something while it is the thing standing between the
                // player and firing again.
                _thresholdTick.gameObject.SetActive(!available);
            }
        }

        private bool TryRead(out float value, out bool available)
        {
            value = 0f;
            available = true;

            switch (_verb)
            {
                case VerbMeter.Fire:
                    DragonBreath breath = _dragon.Breath;

                    if (breath == null)
                    {
                        return false;
                    }

                    value = breath.FuelNormalised;
                    available = !breath.IsRecovering;
                    return true;

                case VerbMeter.Roar:
                    DragonRoar roar = _dragon.Roar;

                    if (roar == null)
                    {
                        return false;
                    }

                    value = roar.CooldownNormalised;
                    available = roar.IsReady;
                    return true;

                default:
                    return false;
            }
        }
    }
}
