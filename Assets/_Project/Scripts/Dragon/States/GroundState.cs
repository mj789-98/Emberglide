using UnityEngine;

namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Ground locomotion (GDD 5.6). Deliberately unglamorous — dragons are awkward on
    /// land, and walking should always feel like the slow way to travel.
    /// </summary>
    public sealed class GroundState : DragonStateBase
    {
        private const float kIdleStickDeflection = 0.15f;
        private const float kIdleGraceSeconds = 0.35f;

        private float _idleFor;

        public GroundState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Ground;

        public override void Enter()
        {
            base.Enter();
            _idleFor = 0f;
            Motor.SetFlightEnabled(false);
        }

        public override void Exit()
        {
            Motor.SetFlightEnabled(true);
        }

        public override void Tick(float deltaTime)
        {
            if (Input.FlapHeld)
            {
                Dragon.TakeOff();
                return;
            }

            Vector2 steer = Input.Steer;

            float yaw = Motor.YawDegrees + (steer.x * Stage.GroundTurnRateDegrees * deltaTime);
            float forwardInput = Mathf.Clamp01(steer.y);
            float speed = Input.SprintHeld ? Stage.RunSpeed : Stage.WalkSpeed;

            Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Motor.SetGroundMotion(heading * (forwardInput * speed), yaw);

            Stamina.Regenerate(Stage.StaminaRegenPerSecond * 1.5f, deltaTime);

            _idleFor = steer.magnitude > kIdleStickDeflection ? 0f : _idleFor + deltaTime;
            if (_idleFor > kIdleGraceSeconds)
            {
                Dragon.ChangeState(DragonStateId.Perched);
            }
        }
    }
}
