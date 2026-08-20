namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Default flight state (GDD 5.1): slowly loses altitude, maintains speed.
    /// Stamina regenerates here, which is what makes gliding the resting state.
    /// </summary>
    public sealed class GlideState : DragonStateBase
    {
        public GlideState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Glide;

        public override void Tick(float deltaTime)
        {
            Motor.SetSteering(Input.Steer);
            Motor.SetAerodynamics(
                sinkRate: Stage.GlideSinkRate - Dragon.LiftClimbRate,
                dragScale: 1f,
                speedCeiling: Stage.DiveTerminalSpeed);

            Stamina.Regenerate(Stage.StaminaRegenPerSecond, deltaTime);

            if (TryCommonAirborneTransitions())
            {
                return;
            }

            // A deliberate pull-up while still carrying dive speed is a Soar, not a climb.
            bool pullingUp = Input.Steer.y > DragonFlightConstants.DiveExitStick;
            bool hasEnergy = Motor.SpeedRatio > DragonFlightConstants.SoarEntrySpeedRatio;
            if (pullingUp && hasEnergy)
            {
                Dragon.ChangeState(DragonStateId.Soar);
            }
        }
    }
}
