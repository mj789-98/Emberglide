namespace Emberglide.Dragon.States
{
    /// <summary>
    /// The payoff half of the dive/soar exchange (GDD 5.1). Speed converts back into
    /// altitude at the stage's soar efficiency — lossy, so chains decay and the player
    /// eventually has to find a thermal or spend stamina. That decay is the whole game
    /// of Pillar 1.
    /// </summary>
    public sealed class SoarState : DragonStateBase
    {
        private const float kExitSpeedRatio = 1.02f;

        public SoarState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Soar;

        public override void Tick(float deltaTime)
        {
            Motor.SetSteering(Input.Steer);
            Motor.SetAerodynamics(
                sinkRate: -Dragon.LiftClimbRate,
                dragScale: 1f,
                speedCeiling: Stage.DiveTerminalSpeed);

            Stamina.Regenerate(Stage.StaminaRegenPerSecond * 0.5f, deltaTime);

            if (TryCommonAirborneTransitions())
            {
                return;
            }

            bool spentEnergy = Motor.SpeedRatio <= kExitSpeedRatio;
            bool levelledOff = Input.Steer.y < DragonFlightConstants.DiveExitStick;
            if (spentEnergy || levelledOff)
            {
                Dragon.ChangeState(DragonStateId.Glide);
            }
        }
    }
}
