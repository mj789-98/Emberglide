using System;
using UnityEngine;
using UnityEngine.Events;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// A volume that notices a carryable being put down inside it — the "drop objects on
    /// targets" and "deliver items for challenges" uses of GDD 5.3.
    ///
    /// Listens for the drop rather than for the overlap, because carrying something through
    /// a delivery point at 30 m/s should not count as a delivery.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public sealed class DropTarget : MonoBehaviour
    {
        [Tooltip("Only accepts cargo at or above this mass. A boulder-on-a-pressure-plate needs a boulder.")]
        [SerializeField] private float _minimumMassKg;
        [Tooltip("Keeps firing for repeat deliveries. Off for one-shot puzzle plates.")]
        [SerializeField] private bool _repeatable;
        [SerializeField] private UnityEvent _onDelivered;

        private readonly System.Collections.Generic.HashSet<Carryable> _inside = new();

        /// <summary>Code-side counterpart to the inspector event, for wiring built from script.</summary>
        public event Action<Carryable> Delivered;

        public bool IsSatisfied { get; private set; }

        private void Reset()
        {
            GetComponent<Collider>().isTrigger = true;
        }

        private void OnTriggerEnter(Collider other)
        {
            Carryable carryable = other.GetComponentInParent<Carryable>();
            if (carryable == null || !_inside.Add(carryable))
            {
                return;
            }

            carryable.Released += OnCargoReleased;

            // Already loose when it entered — thrown in, or rolled in on its own.
            if (!carryable.IsHeld)
            {
                Accept(carryable);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            Carryable carryable = other.GetComponentInParent<Carryable>();
            if (carryable == null || !_inside.Remove(carryable))
            {
                return;
            }

            carryable.Released -= OnCargoReleased;
        }

        private void OnCargoReleased(Carryable carryable)
        {
            if (_inside.Contains(carryable))
            {
                Accept(carryable);
            }
        }

        private void Accept(Carryable carryable)
        {
            if (IsSatisfied && !_repeatable)
            {
                return;
            }

            if (carryable.MassKg < _minimumMassKg)
            {
                return;
            }

            IsSatisfied = true;
            _onDelivered?.Invoke();
            Delivered?.Invoke(carryable);
        }

        private void OnDisable()
        {
            foreach (Carryable carryable in _inside)
            {
                if (carryable != null)
                {
                    carryable.Released -= OnCargoReleased;
                }
            }

            _inside.Clear();
        }
    }
}
