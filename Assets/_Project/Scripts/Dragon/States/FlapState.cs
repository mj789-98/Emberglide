namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Costly climb (GDD 5.1). The only way to gain altitude without a thermal or a
    /// dive to trade in — and it is deliberately expensive, because a free climb button
    /// would collapse Pillar 1.
    /// </summary>
    public sealed class FlapState : DragonStateBase
    {
        public FlapState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Flap;

        public override void Enter()
        {
            base.Enter();
            Motor.SetFlightEnabled(true);
            Motor.SetSpeed(UnityEngine.Mathf.Max(Motor.Speed, Stage.MinSpeed));
        }

        public override void Tick(float deltaTime)
        {
            bool hasStamina = Stamina.TrySpend(Stage.FlapStaminaPerSecond, deltaTime);

            Motor.SetSteering(Input.Steer);
            Motor.SetAerodynamics(
                sinkRate: -Stage.FlapClimbRate - Dragon.LiftClimbRate,
                dragScale: 1f,
                speedCeiling: Stage.DiveTerminalSpeed);
            Motor.AddThrust(Stage.FlapForwardImpulse);

            if (Input.Steer.y < -DragonFlightConstants.DiveEntryStick)
            {
                Dragon.ChangeState(DragonStateId.Dive);
                return;
            }

            if (!Input.FlapHeld || !hasStamina)
            {
                Dragon.ChangeState(DragonStateId.Glide);
            }
        }
    }
}
