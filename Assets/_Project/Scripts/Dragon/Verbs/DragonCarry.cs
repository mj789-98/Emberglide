using Emberglide.World.Verbs;
using UnityEngine;

namespace Emberglide.Dragon.Verbs
{
    /// <summary>
    /// Grab and carry (GDD 5.3). An explicit button, never proximity auto-grab: deliberate
    /// pickup and precise drops both matter too much to have the game guess.
    ///
    /// Carrying is not free — the load feeds straight into the flight model as extra sink
    /// and a slower turn, which is what makes hauling a boulder a route-planning problem
    /// rather than a cosmetic state.
    /// </summary>
    public sealed class DragonCarry : MonoBehaviour
    {
        /// <summary>A little slack past the stage grab range, so a pickup that visually connects is not rejected by centimetres.</summary>
        private const float kRangeTolerance = 1.15f;

        [Tooltip("Anchor the cargo hangs from. Falls back to the dragon root if unset.")]
        [SerializeField] private Transform _talons;
        [Tooltip("The dragon's own body collider, so cargo does not collide with its carrier.")]
        [SerializeField] private Collider _bodyCollider;

        private DragonController _dragon;

        public Carryable Held { get; private set; }

        /// <summary>The nearest thing that was in range but over the stage carry limit. Feeds the "too heavy" HUD line.</summary>
        public Carryable TooHeavy { get; private set; }

        public bool IsCarrying => Held != null;

        /// <summary>Cargo mass as a fraction of the stage limit. 0 when empty, 1 at maximum load.</summary>
        public float LoadRatio
        {
            get
            {
                if (Held == null || _dragon == null || _dragon.Stage == null)
                {
                    return 0f;
                }

                return Mathf.Clamp01(Held.MassKg / Mathf.Max(0.1f, _dragon.Stage.MaxCarryMassKg));
            }
        }

        /// <summary>
        /// The talon anchor on the sourced rig, or null if the rig is not attached.
        ///
        /// Searched depth-first by name. Falling back to the dragon's root still works -- cargo
        /// just hangs off the pivot instead of the feet, which is what it did before a rig
        /// existed at all (GDD 12.3) -- so a missing anchor degrades rather than breaks.
        /// </summary>
        private static Transform FindAnchor(Transform root)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == kAnchorName)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>Name DragonModelBuilder gives the anchor it creates on the rig.</summary>
        public const string kAnchorName = "TalonAnchor";

        public void Initialise(DragonController dragon, Collider bodyCollider)
        {
            _dragon = dragon;

            if (_talons == null)
            {
                // Found by name rather than assigned in the inspector, because this component
                // is added at runtime and so has no inspector to assign in. DragonModelBuilder
                // creates the anchor on the rig; see the note there for where it sits.
                _talons = FindAnchor(transform) ?? transform;
            }

            if (_bodyCollider == null)
            {
                _bodyCollider = bodyCollider;
            }
        }

        public void Tick(bool grabPressed)
        {
            if (grabPressed)
            {
                if (IsCarrying)
                {
                    Drop();
                }
                else
                {
                    TryGrab();
                }
            }

            // Re-declared every step, the same way states re-declare their intent to the
            // motor, so a drop takes effect on the very next integration.
            _dragon.Motor.SetCarryLoad(LoadRatio);
        }

        public bool TryGrab()
        {
            DragonStageData stage = _dragon != null ? _dragon.Stage : null;
            if (stage == null || IsCarrying)
            {
                return false;
            }

            float range = stage.GrabRangeMetres * kRangeTolerance;
            float rangeSqr = range * range;
            Vector3 here = _talons.position;

            Carryable best = null;
            float bestSqr = float.MaxValue;
            Carryable heaviestNear = null;
            float heaviestNearSqr = float.MaxValue;

            for (int i = 0; i < Carryable.Active.Count; i++)
            {
                Carryable candidate = Carryable.Active[i];
                if (candidate == null || candidate.IsHeld)
                {
                    continue;
                }

                float sqr = (candidate.transform.position - here).sqrMagnitude;
                if (sqr > rangeSqr)
                {
                    continue;
                }

                // Facing is deliberately not tested. The grab range is roughly the dragon's
                // own body length, so "in range" already means "touching it", and demanding
                // a facing angle on top of that makes pickups fail for no visible reason.
                if (candidate.MassKg > stage.MaxCarryMassKg)
                {
                    if (sqr < heaviestNearSqr)
                    {
                        heaviestNear = candidate;
                        heaviestNearSqr = sqr;
                    }

                    continue;
                }

                if (sqr < bestSqr)
                {
                    best = candidate;
                    bestSqr = sqr;
                }
            }

            TooHeavy = best == null ? heaviestNear : null;

            if (best == null)
            {
                return false;
            }

            Held = best;
            Held.Attach(_talons, _bodyCollider);
            return true;
        }

        /// <summary>Releases the cargo with the dragon velocity, so a drop leads the target the way the player expects.</summary>
        public void Drop()
        {
            if (Held == null)
            {
                return;
            }

            Held.Detach(_dragon.Motor.Velocity);
            Held = null;
            _dragon.Motor.SetCarryLoad(0f);
        }
    }
}
