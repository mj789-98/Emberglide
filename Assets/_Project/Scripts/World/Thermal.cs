using UnityEngine;

namespace Emberglide.World
{
    /// <summary>
    /// A rising column of hot air (GDD 5.1). Free sustained climb and an instant stamina
    /// refill — the reward for learning to read the island's air rather than holding flap.
    /// Placed by hand over hot rock, volcanic vents and open fields.
    /// </summary>
    [RequireComponent(typeof(CapsuleCollider))]
    public sealed class Thermal : MonoBehaviour, ILiftSource
    {
        [SerializeField] private float _climbRate = 6f;
        [SerializeField] private float _radius = 60f;
        [SerializeField] private float _height = 350f;

        [Tooltip("Climb falls off toward the column edge so the player has to centre themselves.")]
        [SerializeField] private bool _falloffTowardEdge = true;

        private CapsuleCollider _collider;

        public float ClimbRate => _climbRate;

        private void Awake()
        {
            ApplyShape();
        }

        private void OnValidate()
        {
            ApplyShape();
        }

        private void ApplyShape()
        {
            if (_collider == null)
            {
                _collider = GetComponent<CapsuleCollider>();
            }

            if (_collider == null)
            {
                return;
            }

            _collider.isTrigger = true;
            _collider.direction = 1; // Y axis
            _collider.radius = _radius;
            _collider.height = _height;
            _collider.center = new Vector3(0f, _height * 0.5f, 0f);
        }

        /// <summary>Climb rate at a world position, tapering to zero at the column edge.</summary>
        public float ClimbRateAt(Vector3 worldPosition)
        {
            if (!_falloffTowardEdge)
            {
                return _climbRate;
            }

            Vector3 axis = transform.position;
            float planarDistance = Vector2.Distance(
                new Vector2(worldPosition.x, worldPosition.z),
                new Vector2(axis.x, axis.z));

            float t = Mathf.Clamp01(1f - (planarDistance / Mathf.Max(0.01f, _radius)));
            return _climbRate * Mathf.SmoothStep(0f, 1f, t);
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(1f, 0.55f, 0.15f, 0.35f);
            Vector3 basePosition = transform.position;

            for (int i = 0; i <= 6; i++)
            {
                float y = (_height / 6f) * i;
                DrawCircle(basePosition + (Vector3.up * y), _radius);
            }
        }

        private static void DrawCircle(Vector3 centre, float radius, int segments = 24)
        {
            Vector3 previous = centre + (Vector3.right * radius);
            for (int i = 1; i <= segments; i++)
            {
                float angle = (i / (float)segments) * Mathf.PI * 2f;
                Vector3 next = centre + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                Gizmos.DrawLine(previous, next);
                previous = next;
            }
        }
    }
}
