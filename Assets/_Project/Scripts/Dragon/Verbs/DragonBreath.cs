using System.Collections.Generic;
using Emberglide.Core;
using Emberglide.World.Verbs;
using UnityEngine;

namespace Emberglide.Dragon.Verbs
{
    /// <summary>
    /// Fire breath (GDD 5.2): a held cone locked to the dragon's forward vector, burning a
    /// separate meter that regenerates over time.
    ///
    /// The cone is locked forward on purpose — on a touchscreen the player has one thumb on
    /// the steering stick and one on the button, so there is no third input to aim with.
    /// The auto-aim assist below is what makes that playable rather than fiddly.
    /// </summary>
    public sealed class DragonBreath : MonoBehaviour
    {
        /// <summary>
        /// How far past the visual cone the assist will reach for a single best target,
        /// as a multiple of the half-angle. Generous enough to forgive a touchscreen, small
        /// enough that it never fires sideways at something the player was not looking at.
        /// </summary>
        private const float kAimAssistFactor = 2.2f;

        private const float kMaxAssistHalfAngle = 55f;

        /// <summary>
        /// Fraction of the meter that must regenerate after running dry before the flame
        /// relights, so an empty meter does not stutter on and off.
        ///
        /// PUBLIC because the button indicator marks it. Without that mark, "I have a little
        /// fuel" and "I have fuel but the game will not let me use it" look identical on the
        /// HUD, and the button reads as broken — the same reason the stamina bar draws
        /// <see cref="DragonStamina.RecoverRatio"/>.
        /// </summary>
        public const float RefireRatio = 0.15f;

        /// <summary>Cap on simultaneous targets, so a hedge of thorn bushes cannot spike the frame with raycasts.</summary>
        private const int kMaxTargets = 4;

        [Tooltip("Where the flame starts. Falls back to the body's nose if unset.")]
        [SerializeField] private Transform _mouth;
        [Tooltip("What blocks the flame. Must exclude the Dragon layer or the dragon shadows itself.")]
        [SerializeField] private LayerMask _occluderMask = ~0;

        private readonly List<Burnable> _struck = new();

        private DragonController _dragon;
        private float _fuel;
        private bool _recovering;

        public bool IsBreathing { get; private set; }

        /// <summary>0 to 1 fire meter, for the HUD.</summary>
        public float FuelNormalised => _dragon?.Stage == null ? 0f : Mathf.Clamp01(_fuel / Mathf.Max(1f, _dragon.Stage.MaxFire));

        /// <summary>
        /// True while the meter has run dry and has not yet climbed back past
        /// <see cref="RefireRatio"/>. Distinct from "empty": holding the button in this state
        /// does nothing, and the HUD has to say so or the button reads as broken.
        /// </summary>
        public bool IsRecovering => _recovering;

        /// <summary>Burnables the flame reached this step. Read by the debug HUD; drives VFX later.</summary>
        public IReadOnlyList<Burnable> Struck => _struck;

        public BreathElement Element => _dragon?.Stage != null ? _dragon.Stage.UnlockedBreath : BreathElement.Ember;

        public void Initialise(DragonController dragon)
        {
            _dragon = dragon;
            _fuel = dragon.Stage != null ? dragon.Stage.MaxFire : 0f;

            // The flame starts at the nose, which is inside the dragon's own collider, and
            // Physics.queriesStartInColliders defaults to true — so without this the very
            // first line-of-sight cast hits the dragon and nothing is ever burnable.
            _occluderMask = (int)_occluderMask & ~(1 << dragon.gameObject.layer);
        }

        /// <summary>Driven from the controller's FixedUpdate so the cone is tested against the same tick the motor moved on.</summary>
        public void Tick(float deltaTime, bool held)
        {
            _struck.Clear();
            IsBreathing = false;

            DragonStageData stage = _dragon != null ? _dragon.Stage : null;
            if (stage == null)
            {
                return;
            }

            if (_recovering && _fuel >= stage.MaxFire * RefireRatio)
            {
                _recovering = false;
            }

            if (!held || _recovering)
            {
                _fuel = Mathf.Min(stage.MaxFire, _fuel + (stage.FireRegenPerSecond * deltaTime));
                return;
            }

            _fuel -= stage.FireCostPerSecond * deltaTime;
            if (_fuel <= 0f)
            {
                _fuel = 0f;
                _recovering = true;
                return;
            }

            IsBreathing = true;
            Strike(stage, deltaTime);
        }

        private void Strike(DragonStageData stage, float deltaTime)
        {
            Vector3 origin = _mouth != null
                ? _mouth.position
                : transform.position + (transform.forward * stage.ColliderRadius);
            Vector3 forward = transform.forward;

            float halfAngle = stage.FireConeDegrees * 0.5f;
            float assistAngle = Mathf.Min(halfAngle * kAimAssistFactor, kMaxAssistHalfAngle);
            BreathElement element = stage.UnlockedBreath;

            Burnable assisted = null;
            float assistedAngle = float.MaxValue;

            for (int i = 0; i < Burnable.Active.Count; i++)
            {
                Burnable burnable = Burnable.Active[i];
                if (burnable == null || !burnable.IsValidTarget(element))
                {
                    continue;
                }

                Vector3 to = burnable.transform.position - origin;
                float distance = to.magnitude;
                if (distance > stage.FireRange + burnable.TargetRadius)
                {
                    continue;
                }

                // Measure to the near edge of the target, not its pivot. A 4 m thorn wall you
                // are standing next to would otherwise read as "off to the side" at the exact
                // moment it fills the screen.
                float angle = Vector3.Angle(forward, to)
                              - (Mathf.Atan2(burnable.TargetRadius, Mathf.Max(0.1f, distance)) * Mathf.Rad2Deg);

                if (angle <= halfAngle)
                {
                    if (_struck.Count < kMaxTargets && HasLineOfSight(origin, burnable, distance))
                    {
                        _struck.Add(burnable);
                    }
                }
                else if (angle <= assistAngle && angle < assistedAngle)
                {
                    assisted = burnable;
                    assistedAngle = angle;
                }
            }

            // The assist is a fallback, never an addition: if anything is genuinely in the
            // cone, that is what the player aimed at and the assist stays out of it.
            if (_struck.Count == 0 && assisted != null
                && HasLineOfSight(origin, assisted, Vector3.Distance(origin, assisted.transform.position)))
            {
                _struck.Add(assisted);
            }

            for (int i = 0; i < _struck.Count; i++)
            {
                _struck[i].ApplyHeat(element, deltaTime);
            }
        }

        /// <summary>Stops the flame passing through hills and gates. One cast per candidate, capped by <see cref="kMaxTargets"/>.</summary>
        private bool HasLineOfSight(Vector3 origin, Burnable burnable, float distance)
        {
            Vector3 target = burnable.transform.position;
            if (!Physics.Linecast(origin, target, out RaycastHit hit, _occluderMask, QueryTriggerInteraction.Ignore))
            {
                return true;
            }

            // Hitting the burnable's own collider is a clear shot, not an obstruction.
            return hit.collider.GetComponentInParent<Burnable>() == burnable
                   || hit.distance >= distance - burnable.TargetRadius;
        }
    }
}
