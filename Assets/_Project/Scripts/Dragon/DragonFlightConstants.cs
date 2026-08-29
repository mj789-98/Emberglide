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

        /// <summary>
        /// Speed ratio at or below which a flap costs the least stamina it ever will. Between
        /// this and <see cref="SoarEntrySpeedRatio"/> the cost ramps up to the stage's full rate.
        ///
        /// A ramp, not a threshold. Making slow flapping outright free looks equivalent and is
        /// not: flap climb is a constant vertical rate that does not depend on speed, while
        /// pitching up bleeds speed hard, so a nose-up hold parks the dragon near MinSpeed --
        /// permanently under any threshold -- and climbs forever for nothing. At Hatchling that
        /// is roughly 12 m/s of free altitude, which is precisely the free climb button GDD 5.1
        /// says would collapse Pillar 1.
        /// </summary>
        public const float FlapCheapSpeedRatio = 0.4f;

        /// <summary>Fraction of the stage flap cost still charged at <see cref="FlapCheapSpeedRatio"/>.</summary>
        public const float FlapMinCostScale = 0.35f;

        /// <summary>Ground probe distance, in collider radii.</summary>
        public const float GroundProbeRadii = 1.6f;

        /// <summary>
        /// Extra sink at maximum cargo load, as a multiple of the stage's glide sink rate.
        /// At 1.2 a fully loaded dragon sinks 2.2x as fast, which turns a long haul into a
        /// route you have to plan lift into rather than a straight line.
        ///
        /// Not per-stage: the load fed in here is already normalised against the stage's
        /// max carry mass (GDD 6.1), so the *feel* of being fully loaded is deliberately
        /// identical at every size. What changes with stage is what counts as full.
        /// </summary>
        public const float CarrySinkPenalty = 1.2f;

        /// <summary>Fraction of the yaw rate lost at maximum cargo load. Heavy cargo widens the turn.</summary>
        public const float CarryYawPenalty = 0.5f;
    }
}
