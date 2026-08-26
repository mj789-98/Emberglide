using Emberglide.Core;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Hand-rolled spring arm (GDD 11.3 — deliberately not Cinemachine). Boom length is
    /// per-stage data, and FOV widens with speed so a dive reads as fast without any
    /// post-processing.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class DragonSpringArmCamera : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;

        [Header("Boom")]
        [Tooltip("Boom length is taken from stage data and multiplied by this.")]
        [SerializeField] private float _boomMultiplier = 1f;
        [SerializeField] private float _boomHeightRatio = 0.35f;
        [SerializeField] private float _positionSmoothing = 6f;
        [SerializeField] private float _rotationSmoothing = 8f;

        [Header("Speed feel")]
        [SerializeField] private float _baseFieldOfView = 62f;
        [SerializeField] private float _maxFieldOfView = 88f;
        [Tooltip("Speed ratio (relative to cruise) at which FOV reaches its maximum.")]
        [SerializeField] private float _fovSpeedRatioCap = 2.2f;
        [SerializeField] private float _fovSmoothing = 3f;

        [Header("Free look (GDD 14)")]
        [Tooltip("Component implementing ILookInput — the right-hand drag surface.")]
        [SerializeField] private MonoBehaviour _lookInputSource;
        [Tooltip("Degrees of orbit per one screen-height of drag.")]
        [SerializeField] private float _lookSensitivity = 220f;
        [SerializeField] private float _lookPitchMin = -45f;
        [SerializeField] private float _lookPitchMax = 75f;
        [Tooltip("Seconds after releasing before the camera swings back behind the dragon.")]
        [SerializeField] private float _recentreDelay = 1.1f;
        [SerializeField] private float _recentreSpeed = 2.5f;

        [Header("Collision")]
        [SerializeField] private LayerMask _collisionMask = ~0;
        [SerializeField] private float _collisionProbeRadius = 0.4f;

        /// <summary>Elevation increment tried when the boom is blocked, in degrees.</summary>
        private const float kLiftStepDegrees = 6f;

        /// <summary>How far up the orbit may climb before it gives up and shortens instead.</summary>
        private const float kMaxLiftDegrees = 80f;

        private Camera _camera;
        private Vector3 _smoothedPosition;

        private ILookInput _lookInput;
        private float _lookYaw;
        private float _lookPitch;
        private float _sinceLookReleased;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.fieldOfView = _baseFieldOfView;
            _lookInput = _lookInputSource as ILookInput;

            if (_lookInputSource != null && _lookInput == null)
            {
                Debug.LogError($"{_lookInputSource.GetType().Name} does not implement ILookInput.", this);
            }
        }

        /// <summary>
        /// Orbits the camera from drag input, then swings it back behind the dragon once the
        /// player lets go. The recentre matters more than the look itself: without it a player
        /// who glances sideways is left flying blind until they manually drag back.
        /// </summary>
        private void UpdateFreeLook(float deltaTime)
        {
            if (_lookInput == null)
            {
                return;
            }

            Vector2 delta = _lookInput.ConsumeDelta();

            if (_lookInput.IsLooking)
            {
                _sinceLookReleased = 0f;
                _lookYaw += delta.x * _lookSensitivity;
                // Drag up to raise the camera, which is the convention players expect from
                // a follow camera rather than an FPS one.
                _lookPitch = Mathf.Clamp(_lookPitch + (delta.y * _lookSensitivity), _lookPitchMin, _lookPitchMax);
                _lookYaw = Mathf.Repeat(_lookYaw + 180f, 360f) - 180f;
                return;
            }

            _sinceLookReleased += deltaTime;
            if (_sinceLookReleased < _recentreDelay)
            {
                return;
            }

            float t = 1f - Mathf.Exp(-_recentreSpeed * deltaTime);
            _lookYaw = Mathf.Lerp(_lookYaw, 0f, t);
            _lookPitch = Mathf.Lerp(_lookPitch, 0f, t);
        }

        private void Start()
        {
            if (_dragon != null)
            {
                _smoothedPosition = DesiredPosition(out _);
                transform.position = _smoothedPosition;
            }
        }

        // LateUpdate so the camera always sees the dragon's final position for the frame.
        private void LateUpdate()
        {
            if (_dragon == null || _dragon.Stage == null)
            {
                return;
            }

            float dt = Time.deltaTime;
            UpdateFreeLook(dt);
            Vector3 desired = DesiredPosition(out Vector3 pivot);

            _smoothedPosition = Vector3.Lerp(_smoothedPosition, desired, 1f - Mathf.Exp(-_positionSmoothing * dt));
            transform.position = ResolveCollision(pivot, _smoothedPosition);

            Quaternion lookRotation = Quaternion.LookRotation(pivot - transform.position, Vector3.up);
            transform.rotation = Quaternion.Slerp(transform.rotation, lookRotation, 1f - Mathf.Exp(-_rotationSmoothing * dt));

            UpdateFieldOfView(dt);
        }

        private Vector3 DesiredPosition(out Vector3 pivot)
        {
            Transform target = _dragon.transform;
            float boom = _dragon.Stage.CameraBoomLength * _boomMultiplier;

            pivot = target.position + (Vector3.up * (boom * _boomHeightRatio * 0.5f));

            // Heading FLATTENED into the horizontal plane. Using target.forward raw ties the
            // boom to the dragon's pitch and roll, and since the dragon now lies down onto
            // slopes, standing on a hillside tilted the whole orbit with it -- free look then
            // traced a canted, wobbling arc instead of a circle. Flattening also keeps the
            // horizon steady through hard banks and dives, which is what the previous comment
            // here intended but did not achieve.
            Vector3 flatForward = Vector3.ProjectOnPlane(target.forward, Vector3.up);

            if (flatForward.sqrMagnitude < 0.0001f)
            {
                // Nose straight up or straight down: forward has no horizontal part left, so
                // fall back to the belly direction, which does.
                flatForward = Vector3.ProjectOnPlane(-target.up, Vector3.up);

                if (flatForward.sqrMagnitude < 0.0001f)
                {
                    flatForward = Vector3.forward;
                }
            }

            flatForward.Normalize();

            // Built as a true spherical orbit: an elevation above the horizon and a yaw about
            // world up. Yaw alone now sweeps an exact horizontal circle, and pitch alone sweeps
            // a clean vertical arc, which is what "orbit" is supposed to mean.
            float baseElevation = Mathf.Atan2(_boomHeightRatio, 1f) * Mathf.Rad2Deg;
            float elevation = Mathf.Clamp(baseElevation + _lookPitch, -85f, 85f);
            float elevationRad = elevation * Mathf.Deg2Rad;

            Vector3 direction = (-flatForward * Mathf.Cos(elevationRad)) + (Vector3.up * Mathf.Sin(elevationRad));
            direction = Quaternion.AngleAxis(_lookYaw, Vector3.up) * direction;

            // Length preserved against the old behind+lift vector, so the framing does not
            // change with this fix.
            float length = boom * Mathf.Sqrt(1f + (_boomHeightRatio * _boomHeightRatio));

            return pivot + (direction * length);
        }

        /// <summary>
        /// Keeps the camera out of the scenery while keeping the boom LENGTH constant.
        ///
        /// The old version shortened the boom whenever anything was in the way, which on a
        /// hillside meant the camera lunged in and out as the player swept the orbit --
        /// measured on a 27 degree slope, one 360 degree sweep ran the distance from 6.36m down
        /// to 2.42m and back. Distance changing with bearing is exactly what makes an orbit
        /// feel wrong.
        ///
        /// Climbing the orbit clears the same obstruction without touching the length, which is
        /// also what a camera operator would do. Pulling in survives only as the last resort,
        /// for when even a near-overhead angle is blocked and the alternative is a camera
        /// inside the hill.
        /// </summary>
        private Vector3 ResolveCollision(Vector3 pivot, Vector3 desired)
        {
            Vector3 direction = desired - pivot;
            float distance = direction.magnitude;

            if (distance < 0.01f)
            {
                return desired;
            }

            direction /= distance;

            if (!IsBlocked(pivot, direction, distance))
            {
                return desired;
            }

            // Same length, progressively higher elevation.
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);

            if (flat.sqrMagnitude > 0.0001f)
            {
                flat.Normalize();
                float elevation = Mathf.Asin(Mathf.Clamp(direction.y, -1f, 1f)) * Mathf.Rad2Deg;

                for (float lifted = elevation + kLiftStepDegrees; lifted <= kMaxLiftDegrees; lifted += kLiftStepDegrees)
                {
                    float rad = lifted * Mathf.Deg2Rad;
                    Vector3 candidate = (flat * Mathf.Cos(rad)) + (Vector3.up * Mathf.Sin(rad));

                    if (!IsBlocked(pivot, candidate, distance))
                    {
                        return pivot + (candidate * distance);
                    }
                }
            }

            // Boxed in on every angle: shorten, because the camera has to be somewhere.
            if (Physics.SphereCast(pivot, _collisionProbeRadius, direction, out RaycastHit hit, distance,
                    _collisionMask, QueryTriggerInteraction.Ignore))
            {
                return pivot + (direction * Mathf.Max(0.5f, hit.distance - _collisionProbeRadius));
            }

            return desired;
        }

        private bool IsBlocked(Vector3 pivot, Vector3 direction, float distance)
        {
            return Physics.SphereCast(pivot, _collisionProbeRadius, direction, out _, distance,
                _collisionMask, QueryTriggerInteraction.Ignore);
        }

        private void UpdateFieldOfView(float deltaTime)
        {
            float ratio = Mathf.InverseLerp(1f, _fovSpeedRatioCap, _dragon.Motor.SpeedRatio);
            float target = Mathf.Lerp(_baseFieldOfView, _maxFieldOfView, ratio);
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, target, 1f - Mathf.Exp(-_fovSmoothing * deltaTime));
        }

        public void SetTarget(DragonController dragon)
        {
            _dragon = dragon;
        }
    }
}
