using System;
using System.Collections.Generic;
using Emberglide.Core;
using UnityEngine;
using UnityEngine.Events;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// The only thing fire breath interacts with (GDD 5.2). There is deliberately no fire
    /// spread simulation: a burnable is a switch with a fuse, and everything the verb can
    /// do in the world is authored by wiring that switch to something.
    ///
    /// The required element is what makes GDD 5.5 gating work — a Frost-locked burnable is
    /// simply unreachable until the Juvenile stage unlocks Frost, with no separate lock
    /// system to maintain.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class Burnable : MonoBehaviour
    {
        /// <summary>Every enabled burnable. See <see cref="Carryable.Active"/> for why this is a list.</summary>
        public static readonly List<Burnable> Active = new();

        private const float kIgnitionScanInterval = 0.2f;

        [Header("Design")]
        [Tooltip("Which breath opens this. Frost and Storm entries are the GDD 5.5 gates.")]
        [SerializeField] private BreathElement _requiredElement = BreathElement.Ember;
        [Tooltip("Seconds of continuous flame needed to light it.")]
        [SerializeField] private float _secondsToIgnite = 1.2f;
        [Tooltip("Heat bled off per second when the flame stops. Below the fuse length so a brief break is forgiving.")]
        [SerializeField] private float _heatDecayPerSecond = 0.6f;
        [Tooltip("Can be put out and lit again. Braziers stay lit; scorch fields regrow.")]
        [SerializeField] private bool _relightable;

        [Header("Aim assist")]
        [Tooltip("Radius the auto-aim treats this as occupying. Big targets should be easy to hit on a touchscreen.")]
        [SerializeField] private float _targetRadius = 1f;

        [Header("Spread by contact")]
        [Tooltip("Once lit, ignites other burnables within this radius. 0 disables it. A burning log carried to an unlit brazier is the GDD 5.3 cross-verb use.")]
        [SerializeField] private float _ignitesOthersWithin;

        [Space]
        [Tooltip("Wire the actual world change here — open a gate, reveal a cave, enable a collectible.")]
        [SerializeField] private UnityEvent _onLit;
        [SerializeField] private UnityEvent _onExtinguished;

        private float _heat;
        private float _nextIgnitionScan;

        public event Action<Burnable> Lit;

        public BreathElement RequiredElement => _requiredElement;
        public bool IsLit { get; private set; }
        public float TargetRadius => _targetRadius;

        /// <summary>0 to 1 along the fuse. Drives the char/glow shader and the debug HUD.</summary>
        public float HeatNormalised => Mathf.Clamp01(_heat / Mathf.Max(0.01f, _secondsToIgnite));

        /// <summary>True if breathing at this could still change anything — the auto-aim ignores the rest.</summary>
        public bool IsValidTarget(BreathElement element)
        {
            return element == _requiredElement && (!IsLit || _relightable);
        }

        private void OnEnable()
        {
            Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        /// <summary>Called by <c>DragonBreath</c> for every frame the flame is on this object.</summary>
        public void ApplyHeat(BreathElement element, float deltaTime)
        {
            if (!IsValidTarget(element))
            {
                return;
            }

            _heat += deltaTime;
            if (_heat >= _secondsToIgnite)
            {
                Light();
            }
        }

        public void Light()
        {
            if (IsLit && !_relightable)
            {
                return;
            }

            _heat = 0f;
            IsLit = true;
            _onLit?.Invoke();
            Lit?.Invoke(this);
        }

        public void Extinguish()
        {
            if (!IsLit)
            {
                return;
            }

            IsLit = false;
            _heat = 0f;
            _onExtinguished?.Invoke();
        }

        private void Update()
        {
            if (!IsLit && _heat > 0f)
            {
                _heat = Mathf.Max(0f, _heat - (_heatDecayPerSecond * Time.deltaTime));
            }

            if (IsLit && _ignitesOthersWithin > 0f && Time.time >= _nextIgnitionScan)
            {
                _nextIgnitionScan = Time.time + kIgnitionScanInterval;
                SpreadByContact();
            }
        }

        /// <summary>
        /// Proximity rather than collision events: a carried log is kinematic and parented to
        /// the dragon, and kinematic-versus-static contacts are exactly the case Unity does
        /// not reliably report. A distance check always fires.
        /// </summary>
        private void SpreadByContact()
        {
            float radiusSqr = _ignitesOthersWithin * _ignitesOthersWithin;
            Vector3 here = transform.position;

            // Backwards, because lighting a burnable can switch its own object off — a thorn
            // wall that burns away is the whole point — and that removes it from this list
            // while we are walking it.
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                Burnable other = Active[i];
                if (other == this || other == null || other.IsLit)
                {
                    continue;
                }

                if (other._requiredElement == _requiredElement
                    && (other.transform.position - here).sqrMagnitude <= radiusSqr)
                {
                    other.Light();
                }
            }
        }

        private void OnValidate()
        {
            _secondsToIgnite = Mathf.Max(0.05f, _secondsToIgnite);
            _targetRadius = Mathf.Max(0.1f, _targetRadius);
        }
    }
}
