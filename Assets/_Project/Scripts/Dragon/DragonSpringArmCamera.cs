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

        [Header("Collision")]
        [SerializeField] private LayerMask _collisionMask = ~0;
        [SerializeField] private float _collisionProbeRadius = 0.4f;

        private Camera _camera;
        private Vector3 _smoothedPosition;

        private void Awake()
        {
            _camera = GetComponent<Camera>();
            _camera.fieldOfView = _baseFieldOfView;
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

            // Behind along the dragon's forward axis, lifted by a fraction of the boom.
            // Using world-up rather than the dragon's up keeps the horizon stable through
            // hard banks, which is the difference between readable flight and nausea.
            Vector3 behind = -target.forward * boom;
            Vector3 lift = Vector3.up * (boom * _boomHeightRatio);
            return pivot + behind + lift;
        }

        private Vector3 ResolveCollision(Vector3 pivot, Vector3 desired)
        {
            Vector3 direction = desired - pivot;
            float distance = direction.magnitude;
            if (distance < 0.01f)
            {
                return desired;
            }

            direction /= distance;

            if (Physics.SphereCast(pivot, _collisionProbeRadius, direction, out RaycastHit hit, distance,
                    _collisionMask, QueryTriggerInteraction.Ignore))
            {
                return pivot + (direction * Mathf.Max(0.5f, hit.distance - _collisionProbeRadius));
            }

            return desired;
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
