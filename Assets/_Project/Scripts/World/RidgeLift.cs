using UnityEngine;

namespace Emberglide.World
{
    /// <summary>
    /// Wind hitting a cliff has nowhere to go but up, producing a band of lift that hugs the
    /// face (GDD 5.1). Unlike a thermal you do not circle in it — you fly along it, which
    /// makes cliffs into highways and gives the coastline a reason to be flown.
    ///
    /// Lift is strongest against the face and fades outward and with height, so hugging the
    /// rock is rewarded and the skill is readable without any UI.
    /// </summary>
    [RequireComponent(typeof(BoxCollider))]
    public sealed class RidgeLift : MonoBehaviour, ILiftSource
    {
        [SerializeField] private float _climbRate = 7f;

        [Tooltip("Size of the lift band. Local +Z is 'out from the face'; lift fades along it.")]
        [SerializeField] private Vector3 _size = new Vector3(400f, 180f, 120f);

        [Tooltip("Fraction of the band's height over which lift fades out at the top.")]
        [Range(0.05f, 1f)]
        [SerializeField] private float _topFalloff = 0.35f;

        private BoxCollider _collider;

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
                _collider = GetComponent<BoxCollider>();
            }

            if (_collider == null)
            {
                return;
            }

            _collider.isTrigger = true;
            _collider.size = _size;
            _collider.center = new Vector3(0f, _size.y * 0.5f, _size.z * 0.5f);
        }

        public float ClimbRateAt(Vector3 worldPosition)
        {
            Vector3 local = transform.InverseTransformPoint(worldPosition);

            // Outward from the face: full strength at the rock, nothing at the far edge.
            float outward = Mathf.Clamp01(local.z / Mathf.Max(0.01f, _size.z));
            float faceFactor = Mathf.SmoothStep(1f, 0f, outward);

            // Height: full strength low down, fading as the band runs out of cliff.
            float height = Mathf.Clamp01(local.y / Mathf.Max(0.01f, _size.y));
            float topStart = 1f - _topFalloff;
            float heightFactor = height <= topStart
                ? 1f
                : Mathf.SmoothStep(1f, 0f, (height - topStart) / _topFalloff);

            // Along the face lift is even — that is what makes it a highway rather than a column.
            float along = Mathf.Abs(local.x) / Mathf.Max(0.01f, _size.x * 0.5f);
            if (along > 1f || local.y < 0f || local.z < 0f || local.z > _size.z)
            {
                return 0f;
            }

            return _climbRate * faceFactor * heightFactor;
        }

        private void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.4f, 0.8f, 1f, 0.5f);
            Gizmos.matrix = transform.localToWorldMatrix;
            Gizmos.DrawWireCube(new Vector3(0f, _size.y * 0.5f, _size.z * 0.5f), _size);

            // Arrows showing which way the band lifts, so placement is obvious in the Scene view.
            Gizmos.color = new Color(0.4f, 0.9f, 1f, 0.9f);
            for (int i = -1; i <= 1; i++)
            {
                var basePoint = new Vector3(_size.x * 0.3f * i, 0f, _size.z * 0.15f);
                Gizmos.DrawLine(basePoint, basePoint + (Vector3.up * _size.y * 0.6f));
            }
        }
    }
}
