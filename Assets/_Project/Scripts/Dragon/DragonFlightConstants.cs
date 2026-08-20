namespace Emberglide.Dragon
{
    /// <summary>
    /// Constants shared by the flight model. Anything a designer would want to tune
    /// belongs in <see cref="DragonStageData"/> instead — these are physics, not taste.
    /// </summary>
    public static class DragonFlightConstants
    {
        /// <summary>
        /// Gravity as the flight model experiences it. Deliberately not Physics.gravity:
        /// the dragon is a glider driven by a bespoke integrator, and coupling the two
        /// would mean a project-settings change silently retunes flight feel.
        /// </summary>
        public const float Gravity = 9.81f;

        /// <summary>Stick deflection past which Glide becomes Dive or Soar.</summary>
        public const float DiveEntryStick = 0.55f;

        /// <summary>Stick deflection under which Dive or Soar falls back to Glide.</summary>
        public const float DiveExitStick = 0.25f;

        /// <summary>Speed above cruise, as a multiplier, required for a Soar to be worth the name.</summary>
        public const float SoarEntrySpeedRatio = 1.15f;

        /// <summary>Ground probe distance, in collider radii.</summary>
        public const float GroundProbeRadii = 1.6f;
    }
}
