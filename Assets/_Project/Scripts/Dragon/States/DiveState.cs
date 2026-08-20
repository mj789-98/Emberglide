namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Wings tuck, altitude becomes speed (GDD 5.1). Diving is how you go fast — the
    /// speed gain is not scripted here, it falls out of the motor's pitch integration.
    /// This state only tucks the wings (lower drag) and stops the glide sink.
    /// </summary>
    public sealed class DiveState : DragonStateBase
    {
        private const float kTuckedDragScale = 0.6f;

        public DiveState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Dive;

        public override void Tick(float deltaTime)
        {
            Motor.SetSteering(Input.Steer);
            Motor.SetAerodynamics(
                sinkRate: 0f,
                dragScale: kTuckedDragScale,
                speedCeiling: Stage.DiveTerminalSpeed);

            // Diving is aerobic — no regen, but no drain either.
            if (Dragon.IsInLift)
            {
                Stamina.Refill();
            }

            if (Dragon.TryDetectLanding())
            {
                return;
            }

            float steerY = Input.Steer.y;

            if (steerY > DragonFlightConstants.DiveExitStick)
            {
                bool hasEnergy = Motor.SpeedRatio > DragonFlightConstants.SoarEntrySpeedRatio;
                Dragon.ChangeState(hasEnergy ? DragonStateId.Soar : DragonStateId.Glide);
                return;
            }

            if (steerY > -DragonFlightConstants.DiveExitStick)
            {
                Dragon.ChangeState(DragonStateId.Glide);
            }
        }
    }
}
