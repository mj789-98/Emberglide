using UnityEngine;

namespace Emberglide.UI
{
    /// <summary>
    /// Shows or hides the on-screen control layer (GDD 14).
    ///
    /// The controls drive the same InputActions the keyboard does — they feed a simulated
    /// gamepad through the Input System's on-screen controls, so nothing in the flight state
    /// machine knows or cares which one is being used.
    /// </summary>
    [RequireComponent(typeof(Canvas))]
    public sealed class TouchControlsRoot : MonoBehaviour
    {
#if UNITY_EDITOR
        // Editor-only, and declared that way so a player build does not carry a field it
        // can never read (CS0414).
        [Tooltip("Show the touch layer in the editor too. Flight feel must be judged on a " +
                 "thumb, not a keyboard, so this defaults on.")]
        [SerializeField] private bool _showInEditor = true;
#endif

        [SerializeField] private Canvas _canvas;

        private void Awake()
        {
            if (_canvas == null)
            {
                _canvas = GetComponent<Canvas>();
            }

            Apply(ShouldShow());
        }

        private bool ShouldShow()
        {
            if (Application.isMobilePlatform)
            {
                return true;
            }

#if UNITY_EDITOR
            return _showInEditor;
#else
            return false;
#endif
        }

        /// <summary>Lets a settings screen turn the layer off for gamepad players later.</summary>
        public void Apply(bool visible)
        {
            if (_canvas != null)
            {
                _canvas.enabled = visible;
            }
        }
    }
}
