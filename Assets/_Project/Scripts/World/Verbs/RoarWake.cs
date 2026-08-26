using System;
using UnityEngine;
using UnityEngine.Events;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// Something a roar wakes exactly once — the stone dragons on the cliffs of GDD 5.4,
    /// and the general-purpose "shout at it and it happens" hook for grey-box wiring.
    /// </summary>
    public sealed class RoarWake : RoarReceiver
    {
        [Tooltip("Roar intensity required. High values mean you have to get close and mean it.")]
        [Range(0f, 1f)]
        [SerializeField] private float _requiredIntensity = 0.5f;
        [SerializeField] private UnityEvent _onWoken;

        /// <summary>Code-side counterpart to the inspector event, for wiring built from script.</summary>
        public event Action<RoarWake> Woken;

        public bool IsAwake { get; private set; }

        public override void OnRoar(Vector3 origin, float intensity)
        {
            if (IsAwake || intensity < _requiredIntensity)
            {
                return;
            }

            IsAwake = true;
            _onWoken?.Invoke();
            Woken?.Invoke(this);
        }
    }
}
