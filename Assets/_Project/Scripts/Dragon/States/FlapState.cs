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
            // Stamina is a tax on FAST flapping, not on clawing up from a slow start — but it
            // RAMPS rather than switching on at a threshold. Charging nothing below a speed
            // ratio is exploitable: flap climb is a constant vertical rate independent of speed,
            // while pitching up bleeds speed hard, so holding flap nose-up parks the dragon near
            // MinSpeed (0.33x cruise at Hatchling), permanently under the threshold, climbing
            // ~12 m/s for free. A ramp has no floor to sit underneath.
            float costScale = UnityEngine.Mathf.Lerp(
                DragonFlightConstants.FlapMinCostScale,
                1f,
                UnityEngine.Mathf.InverseLerp(
                    DragonFlightConstants.FlapCheapSpeedRatio,
                    DragonFlightConstants.SoarEntrySpeedRatio,
                    Motor.SpeedRatio));

            bool hasStamina = Stamina.TrySpend(Stage.FlapStaminaPerSecond * costScale, deltaTime);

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
