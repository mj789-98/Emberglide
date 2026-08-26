using System;
using System.Collections.Generic;
using UnityEngine;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// Anything the dragon can pick up (GDD 5.3).
    ///
    /// Mass is the whole design. A goat is ~40 kg, so a Hatchling (25 kg limit) cannot
    /// lift one and a Juvenile (120 kg) can — progression falls out of one number, which
    /// is why that number is authored here and nowhere else.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    [DisallowMultipleComponent]
    public sealed class Carryable : MonoBehaviour
    {
        /// <summary>
        /// Every enabled carryable in the scene.
        ///
        /// The dragon picks from this list rather than sweeping physics on every grab
        /// press. A 2 km island holds a few hundred of these, and a squared-distance scan
        /// over a list costs far less on a phone than an OverlapSphere at Ancient's 13 m
        /// grab range — and unlike an overlap it cannot miss an object whose collider is
        /// a hair outside the sphere.
        /// </summary>
        public static readonly List<Carryable> Active = new();

        [Header("Design")]
        [Tooltip("Mass in kg, checked against the stage's max carry mass (GDD 6.1).")]
        [SerializeField] private float _massKg = 10f;
        [Tooltip("Shown in the debug HUD and, later, in the pickup prompt.")]
        [SerializeField] private string _displayName = "Object";

        [Header("Hold pose")]
        [Tooltip("Local position at the talon anchor while carried.")]
        [SerializeField] private Vector3 _holdOffset = Vector3.zero;
        [SerializeField] private Vector3 _holdEuler = Vector3.zero;

        private readonly List<Collider> _colliders = new();

        private Rigidbody _rigidbody;
        private Collider _ignoredAgainst;

        /// <summary>Raised when the dragon latches on, and again when it lets go.</summary>
        public event Action<Carryable> Grabbed;

        public event Action<Carryable> Released;

        public float MassKg => _massKg;
        public string DisplayName => _displayName;
        public bool IsHeld { get; private set; }

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            GetComponentsInChildren(true, _colliders);

            // The authored kg is the truth; the rigidbody follows it so a dropped boulder
            // falls and shoves like the thing the design says it is.
            _rigidbody.mass = Mathf.Max(0.1f, _massKg);
        }

        private void OnEnable()
        {
            Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        /// <summary>
        /// Latches to the talons. The carried body goes kinematic and parents to the anchor
        /// rather than being joint-driven: a spring joint on a body moving at 45 m/s dive
        /// speed oscillates visibly, and precise drops (GDD 5.3) need the object exactly
        /// where the player sees it.
        /// </summary>
        public void Attach(Transform talons, Collider dragonCollider)
        {
            if (IsHeld)
            {
                return;
            }

            IsHeld = true;
            _rigidbody.isKinematic = true;

            // Without this the cargo collides with the dragon carrying it, and since any
            // collision above the stun threshold ends the flight (GDD 5.7), grabbing a
            // boulder at speed would stun you on your own cargo.
            _ignoredAgainst = dragonCollider;
            SetIgnoreDragonCollision(true);

            transform.SetParent(talons, worldPositionStays: false);
            transform.localPosition = _holdOffset;
            transform.localRotation = Quaternion.Euler(_holdEuler);

            Grabbed?.Invoke(this);
        }

        /// <summary>Lets go, handing the cargo the dragon's velocity so drops lead the target.</summary>
        public void Detach(Vector3 releaseVelocity)
        {
            if (!IsHeld)
            {
                return;
            }

            IsHeld = false;
            transform.SetParent(null, worldPositionStays: true);

            _rigidbody.isKinematic = false;
            _rigidbody.linearVelocity = releaseVelocity;
            _rigidbody.angularVelocity = Vector3.zero;

            SetIgnoreDragonCollision(false);
            _ignoredAgainst = null;

            Released?.Invoke(this);
        }

        private void SetIgnoreDragonCollision(bool ignore)
        {
            if (_ignoredAgainst == null)
            {
                return;
            }

            foreach (Collider collider in _colliders)
            {
                if (collider != null)
                {
                    Physics.IgnoreCollision(collider, _ignoredAgainst, ignore);
                }
            }
        }

        private void OnValidate()
        {
            _massKg = Mathf.Max(0.1f, _massKg);
        }
    }
}
