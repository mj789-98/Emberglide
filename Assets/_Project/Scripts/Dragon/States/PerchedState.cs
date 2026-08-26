using UnityEngine;

namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Landed idle (GDD 5.1). Refills stamina fully and is where stage-up ceremonies
    /// happen in Phase 4. Moving the stick hands off to <see cref="GroundState"/>.
    /// </summary>
    public sealed class PerchedState : DragonStateBase
    {
        private const float kWakeStickDeflection = 0.2f;

        public PerchedState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Perched;

        public override void Enter()
        {
            base.Enter();
            Motor.SetFlightEnabled(false);
            Motor.SetGroundMotion(Vector3.zero, Motor.YawDegrees, GroundNormal());
            Stamina.Refill();
        }

        public override void Exit()
        {
            Motor.SetFlightEnabled(true);
        }

        /// <summary>
        /// Surface under the dragon, so a perched dragon lies along a slope instead of standing
        /// level on it with one end of its body in the air. Same reason as GroundState.
        /// </summary>
        private Vector3 GroundNormal()
        {
            return Motor.IsGrounded(out RaycastHit hit) ? hit.normal : Vector3.up;
        }

        public override void Tick(float deltaTime)
        {
            Motor.SetGroundMotion(Vector3.zero, Motor.YawDegrees, GroundNormal());

            if (Input.FlapHeld)
            {
                Dragon.TakeOff();
                return;
            }

            if (Input.Steer.magnitude > kWakeStickDeflection)
            {
                Dragon.ChangeState(DragonStateId.Ground);
            }
        }
    }
}
