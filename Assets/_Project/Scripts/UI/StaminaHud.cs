using Emberglide.Dragon;
using UnityEngine;
using UnityEngine.UI;

namespace Emberglide.UI
{
    /// <summary>
    /// Flap stamina bar (GDD 11.4). Lives on the HUD that replaces the Phase 1 IMGUI
    /// readout. It listens to <see cref="DragonController"/> and renders the stamina
    /// value against the recovery threshold the stamina component uses to re-enable
    /// flapping after a depletion, so the player can see both "how much do I have" and
    /// "how much until I can flap again" at a glance.
    /// </summary>
    public sealed class StaminaHud : MonoBehaviour
    {
        [Tooltip("Dragon to read stamina from. Found on the Player tag when not wired in the inspector.")]
        [SerializeField] private DragonController _dragon;

        [Tooltip("Slider whose fill reports stamina. Leave min 0, max 1; the bar interpolates 0-1.")]
        [SerializeField] private Slider _bar;

        [Tooltip("Fill image that changes tint as stamina drains.")]
        [SerializeField] private Image _fill;

        [Tooltip("Optional handle on the bar marking the re-enable threshold.")]
        [SerializeField] private RectTransform _thresholdHandle;

        [Header("Colours")]
        [SerializeField] private Color _fullColor = new Color(0.29f, 0.76f, 0.42f);
        [SerializeField] private Color _okColor = new Color(0.93f, 0.66f, 0.28f);
        [SerializeField] private Color _lowColor = new Color(0.87f, 0.27f, 0.27f);

        /// <summary>
        /// Threshold under which the bar reads "low". Read from <see cref="DragonStamina"/>
        /// rather than restated here: the marker's whole claim is "you can flap again at this
        /// point", so a second literal that drifts from the real one makes the HUD lie about
        /// the only thing it is for.
        /// </summary>
        private const float kLowThreshold = DragonStamina.RecoverRatio;

        private void Awake()
        {
            if (_dragon == null)
            {
                GameObject dragon = GameObject.FindGameObjectWithTag("Player");
                _dragon = dragon != null ? dragon.GetComponent<DragonController>() : null;
            }

            if (_bar != null)
            {
                _bar.minValue = 0f;
                _bar.maxValue = 1f;
            }

            PositionThreshold();
        }

        private void LateUpdate()
        {
            if (_dragon == null || _dragon.Stamina == null || _bar == null)
            {
                return;
            }

            float value = _dragon.Stamina.Normalised;
            _bar.value = value;

            if (_fill != null)
            {
                _fill.color = value <= kLowThreshold
                    ? _lowColor
                    : (value < 0.95f ? _okColor : _fullColor);
            }
        }

        /// <summary>Latches the threshold marker to the recovery fraction without leaking a transform lookup each frame.</summary>
        private void PositionThreshold()
        {
            if (_thresholdHandle == null)
            {
                return;
            }

            Vector2 anchor = _thresholdHandle.anchorMin;
            anchor.x = kLowThreshold;
            _thresholdHandle.anchorMin = anchor;
            _thresholdHandle.anchorMax = anchor;
        }
    }
}
