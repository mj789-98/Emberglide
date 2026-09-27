using Emberglide.Core;
using Unity.Cinemachine;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Drives Cinemachine's orbit from the touch look surface, and widens the lens with speed.
    ///
    /// Replaces the hand-rolled spring arm (GDD decision 20, reversed). The orbit maths is now
    /// Cinemachine's; this class only supplies input and the two behaviours the GDD asks for
    /// that Cinemachine has no opinion about:
    ///
    ///   - auto-recentre after the player lets go (GDD 14), because a player who glances
    ///     sideways must never be left flying blind;
    ///   - FOV widening with speed (GDD 11.3), so a dive reads as fast with no post-processing.
    ///
    /// The rig uses OrbitStyle.Sphere deliberately. ThreeRing varies its radius between the top
    /// and bottom rings, which is the same "distance changes as you sweep round" problem the
    /// old camera had; a sphere holds Radius constant by construction.
    ///
    /// Recentring is done here rather than through InputAxis.Recentering. Cinemachine's own
    /// recentring is driven by its input pipeline, and this class writes the axis Value
    /// directly from a custom touch surface, so both would be writing the same field and
    /// fighting over it.
    /// </summary>
    [RequireComponent(typeof(CinemachineOrbitalFollow))]
    public sealed class DragonCameraLook : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;

        [Tooltip("Component implementing ILookInput — the right-hand drag surface (GDD 14).")]
        [SerializeField] private MonoBehaviour _lookInputSource;

        [Header("Look")]
        [Tooltip("Degrees of yaw per one screen-height of drag.")]
        [SerializeField] private float _yawSensitivity = 220f;

        [Tooltip("Degrees of pitch per one screen-height of drag.")]
        [SerializeField] private float _pitchSensitivity = 140f;

        [Tooltip("Flight-sim style: drag up to aim the camera down. Off by default.")]
        [SerializeField] private bool _invertPitch;

        [Tooltip("Seconds after releasing before the camera swings back behind the dragon.")]
        [SerializeField] private float _recentreDelay = 1.1f;

        [SerializeField] private float _recentreSpeed = 2.5f;

        [Header("Speed feel (GDD 11.3)")]
        [SerializeField] private float _baseFieldOfView = 62f;
        [SerializeField] private float _maxFieldOfView = 88f;

        [Tooltip("Speed ratio (relative to cruise) at which FOV reaches its maximum.")]
        [SerializeField] private float _fovSpeedRatioCap = 2.2f;

        [SerializeField] private float _fovSmoothing = 3f;

        private CinemachineOrbitalFollow _orbit;
        private CinemachineCamera _camera;
        private ILookInput _look;
        private float _sinceReleased;

        private void Awake()
        {
            _orbit = GetComponent<CinemachineOrbitalFollow>();
            _camera = GetComponent<CinemachineCamera>();
            _look = _lookInputSource as ILookInput;

            if (_lookInputSource != null && _look == null)
            {
                Debug.LogError($"{_lookInputSource.GetType().Name} does not implement ILookInput.", this);
            }

            if (_camera != null)
            {
                LensSettings lens = _camera.Lens;
                lens.FieldOfView = _baseFieldOfView;
                _camera.Lens = lens;
            }
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            UpdateLook(dt);
            UpdateFieldOfView(dt);
        }

        private void UpdateLook(float dt)
        {
            if (_look == null)
            {
                return;
            }

            Vector2 delta = _look.ConsumeDelta();

            if (_look.IsLooking)
            {
                _sinceReleased = 0f;

                // Cinemachine clamps and wraps these itself, from the axis Range and Wrap set
                // up by DragonCameraBuilder, so no clamping is needed here.
                _orbit.HorizontalAxis.Value += delta.x * _yawSensitivity;

                // Drag up to look up. VerticalAxis is an ELEVATION -- a bigger value lifts the
                // camera over the dragon and aims it down -- so raising the view means
                // subtracting the drag, not adding it. Adding it read as inverted on device.
                float pitchSign = _invertPitch ? 1f : -1f;
                _orbit.VerticalAxis.Value += delta.y * _pitchSensitivity * pitchSign;
                _orbit.HorizontalAxis.Validate();
                _orbit.VerticalAxis.Validate();
                return;
            }

            _sinceReleased += dt;

            if (_sinceReleased < _recentreDelay)
            {
                return;
            }

            float t = 1f - Mathf.Exp(-_recentreSpeed * dt);
            _orbit.HorizontalAxis.Value = Mathf.LerpAngle(_orbit.HorizontalAxis.Value, _orbit.HorizontalAxis.Center, t);
            _orbit.VerticalAxis.Value = Mathf.Lerp(_orbit.VerticalAxis.Value, _orbit.VerticalAxis.Center, t);
        }

        private void UpdateFieldOfView(float dt)
        {
            if (_camera == null || _dragon == null || _dragon.Motor == null || _dragon.Stage == null)
            {
                return;
            }

            float ratio = Mathf.InverseLerp(1f, _fovSpeedRatioCap, _dragon.Motor.SpeedRatio);
            float target = Mathf.Lerp(_baseFieldOfView, _maxFieldOfView, ratio);

            LensSettings lens = _camera.Lens;
            lens.FieldOfView = Mathf.Lerp(lens.FieldOfView, target, 1f - Mathf.Exp(-_fovSmoothing * dt));
            _camera.Lens = lens;
        }

        public void SetTarget(DragonController dragon)
        {
            _dragon = dragon;
        }
    }
}
