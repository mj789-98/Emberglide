using UnityEngine;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// A herd animal that stampedes away from a roar (GDD 5.4). Grey-box behaviour: the
    /// real wildlife AI is Phase 5, but the verb needs something to be true of the world
    /// now, or "roar scatters herds" is an untested claim.
    /// </summary>
    public sealed class RoarScatter : RoarReceiver
    {
        [SerializeField] private float _fleeSpeed = 7f;
        [SerializeField] private float _fleeSeconds = 3.5f;
        [Tooltip("Below this intensity the animal only looks up. A distant roar should not empty the whole island.")]
        [Range(0f, 1f)]
        [SerializeField] private float _startleThreshold = 0.15f;

        private Rigidbody _rigidbody;
        private Carryable _carryable;
        private Vector3 _fleeDirection;
        private float _fleeUntil;

        public bool IsFleeing => Time.time < _fleeUntil;

        private void Awake()
        {
            // Herd animals are usually carryable too — a goat is the canonical example in
            // GDD 5.3 and 5.4 both. Where a rigidbody exists it has to do the moving, because
            // writing transform.position under a dynamic body fights the solver every step.
            _rigidbody = GetComponent<Rigidbody>();
            _carryable = GetComponent<Carryable>();
        }

        public override void OnRoar(Vector3 origin, float intensity)
        {
            if (intensity < _startleThreshold)
            {
                return;
            }

            Vector3 away = transform.position - origin;
            away.y = 0f;

            // Directly under the dragon there is no meaningful "away", so pick a bearing
            // rather than normalising a zero vector into NaN and freezing the animal.
            _fleeDirection = away.sqrMagnitude > 0.01f
                ? away.normalized
                : Quaternion.Euler(0f, Random.value * 360f, 0f) * Vector3.forward;

            _fleeUntil = Time.time + (_fleeSeconds * intensity);
        }

        private void FixedUpdate()
        {
            // Being carried outranks being frightened.
            if (!IsFleeing || (_carryable != null && _carryable.IsHeld))
            {
                return;
            }

            var facing = Quaternion.LookRotation(_fleeDirection, Vector3.up);

            if (_rigidbody != null && !_rigidbody.isKinematic)
            {
                // Horizontal only: gravity keeps its say over the vertical, so a fleeing goat
                // still falls off the ledge it runs over.
                Vector3 velocity = _rigidbody.linearVelocity;
                _rigidbody.linearVelocity = new Vector3(
                    _fleeDirection.x * _fleeSpeed,
                    velocity.y,
                    _fleeDirection.z * _fleeSpeed);
                _rigidbody.MoveRotation(facing);
                return;
            }

            transform.position += _fleeDirection * (_fleeSpeed * Time.fixedDeltaTime);
            transform.rotation = facing;
        }
    }
}
