using Emberglide.World.Verbs;
using UnityEngine;

namespace Emberglide.Dragon.Verbs
{
    /// <summary>
    /// The roar (GDD 5.4): free, short cooldown, and the only thing in the game that helps
    /// a stuck player find something.
    ///
    /// The echo hint returns a direction and nothing else. Anything more — an outline, a
    /// marker, a distance readout — would turn Pillar 2 from looking at the island into
    /// holding a button, which is exactly the failure the GDD calls out.
    /// </summary>
    public sealed class DragonRoar : MonoBehaviour
    {
        /// <summary>How long the shimmer stays up. Long enough to turn onto, short enough that re-checking costs another roar.</summary>
        private const float kEchoDisplaySeconds = 3f;

        private DragonController _dragon;
        private float _lastRoarAt = float.NegativeInfinity;
        private float _echoExpiresAt;

        /// <summary>Horizontal unit vector toward the nearest undiscovered find, valid while <see cref="HasEcho"/>.</summary>
        public Vector3 EchoDirection { get; private set; }

        /// <summary>Distance to that find. Not surfaced to the player — it is here for tuning and tests.</summary>
        public float EchoDistance { get; private set; }

        public bool HasEcho => Time.time < _echoExpiresAt;

        public bool IsReady
        {
            get
            {
                DragonStageData stage = _dragon != null ? _dragon.Stage : null;
                return stage != null && Time.time - _lastRoarAt >= stage.RoarCooldownSeconds;
            }
        }

        /// <summary>1 when the roar is ready, dropping to 0 immediately after one. Drives the button fill.</summary>
        public float CooldownNormalised
        {
            get
            {
                DragonStageData stage = _dragon != null ? _dragon.Stage : null;
                if (stage == null)
                {
                    return 0f;
                }

                return Mathf.Clamp01((Time.time - _lastRoarAt) / Mathf.Max(0.01f, stage.RoarCooldownSeconds));
            }
        }

        public void Initialise(DragonController dragon)
        {
            _dragon = dragon;
        }

        public bool TryRoar()
        {
            DragonStageData stage = _dragon != null ? _dragon.Stage : null;
            if (stage == null || !IsReady)
            {
                return false;
            }

            _lastRoarAt = Time.time;

            Vector3 origin = transform.position;
            Notify(origin, stage.RoarRadius);
            UpdateEcho(origin, stage.EchoHintRadius);
            return true;
        }

        private static void Notify(Vector3 origin, float radius)
        {
            float radiusSqr = radius * radius;

            // Iterated backwards because a responder is allowed to disable itself in
            // response — a woken stone dragon swapping to its awake prefab, say — and that
            // removes it from the list mid-loop.
            for (int i = RoarReceiver.Active.Count - 1; i >= 0; i--)
            {
                RoarReceiver receiver = RoarReceiver.Active[i];
                if (receiver == null)
                {
                    continue;
                }

                float sqr = (receiver.transform.position - origin).sqrMagnitude;
                if (sqr > radiusSqr)
                {
                    continue;
                }

                receiver.OnRoar(origin, 1f - (Mathf.Sqrt(sqr) / radius));
            }
        }

        private void UpdateEcho(Vector3 origin, float radius)
        {
            float radiusSqr = radius * radius;
            Discoverable nearest = null;
            float nearestSqr = float.MaxValue;

            for (int i = 0; i < Discoverable.Active.Count; i++)
            {
                Discoverable candidate = Discoverable.Active[i];
                if (candidate == null || candidate.IsDiscovered || !candidate.IsHintable)
                {
                    continue;
                }

                float sqr = (candidate.transform.position - origin).sqrMagnitude;
                if (sqr <= radiusSqr && sqr < nearestSqr)
                {
                    nearest = candidate;
                    nearestSqr = sqr;
                }
            }

            if (nearest == null)
            {
                EchoDirection = Vector3.zero;
                EchoDistance = 0f;
                _echoExpiresAt = 0f;
                return;
            }

            Vector3 to = nearest.transform.position - origin;
            EchoDistance = to.magnitude;

            // Flattened: a vertical component would tell the player the secret is below
            // them, which is most of the answer. The hint is a bearing, not a waypoint.
            to.y = 0f;
            EchoDirection = to.sqrMagnitude > 0.01f ? to.normalized : transform.forward;
            _echoExpiresAt = Time.time + kEchoDisplaySeconds;
        }
    }
}
