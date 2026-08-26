using Emberglide.Core;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Every tunable number for one growth stage (GDD 6.1). Per GDD 11.4 no gameplay
    /// value is ever hard-coded in a MonoBehaviour — it all lives here.
    /// </summary>
    [CreateAssetMenu(fileName = "DragonStage_", menuName = "Emberglide/Dragon Stage Data")]
    public sealed class DragonStageData : ScriptableObject
    {
        [Header("Identity")]
        [SerializeField] private DragonStage _stage = DragonStage.Hatchling;
        [SerializeField] private int _xpThreshold;
        [SerializeField] private BreathElement _unlockedBreath = BreathElement.Ember;

        [Header("Size")]
        [Tooltip("Uniform model scale. Hatchling is 1.0 and 2.0 m nose-to-tail.")]
        [SerializeField] private float _scale = 1f;
        [SerializeField] private float _bodyLengthMetres = 2f;
        [SerializeField] private float _wingspanMetres = 2.8f;
        [SerializeField] private float _colliderRadius = 0.6f;

        [Header("Flight — speed")]
        [Tooltip("Equilibrium speed in level glide. Drag trims toward this value.")]
        [SerializeField] private float _cruiseSpeed = 18f;
        [Tooltip("Terminal speed in a full vertical dive. Drag is derived from this.")]
        [SerializeField] private float _diveTerminalSpeed = 45f;
        [Tooltip("Floor on speed so the dragon can never truly stall — there is no death (GDD 5.7).")]
        [SerializeField] private float _minSpeed = 6f;

        [Header("Flight — attitude")]
        [SerializeField] private float _yawRateDegrees = 120f;
        [SerializeField] private float _maxBankDegrees = 65f;
        [SerializeField] private float _bankRateDegrees = 180f;
        [SerializeField] private float _maxPitchDegrees = 70f;
        [SerializeField] private float _pitchRateDegrees = 110f;

        [Header("Flight — energy")]
        [Tooltip("Altitude lost per second in a level glide. Cruise 18 / sink 3 is a 6:1 glide ratio.")]
        [SerializeField] private float _glideSinkRate = 3f;
        [Tooltip("Speed lost per unit of altitude gained is divided by this. Below 1 makes the dive-soar exchange lossy (GDD 5.1).")]
        [Range(0.4f, 1f)]
        [SerializeField] private float _soarEfficiency = 0.75f;
        [Tooltip("Climb rate while flapping, in m/s.")]
        [SerializeField] private float _flapClimbRate = 7f;
        [Tooltip("Forward acceleration burst while flapping, in m/s^2.")]
        [SerializeField] private float _flapForwardImpulse = 9f;

        [Header("Stamina")]
        [SerializeField] private float _maxStamina = 100f;
        [SerializeField] private float _flapStaminaPerSecond = 34f;
        [SerializeField] private float _staminaRegenPerSecond = 12f;

        [Header("Ground (GDD 5.6)")]
        [SerializeField] private float _walkSpeed = 2.2f;
        [SerializeField] private float _runSpeed = 6f;
        [SerializeField] private float _groundTurnRateDegrees = 160f;

        [Header("Verbs — Phase 3")]
        [SerializeField] private float _fireRange = 8f;
        [SerializeField] private float _fireConeDegrees = 22f;
        [Tooltip("Fire meter capacity. Separate from stamina so breathing never costs you the ability to flap home (GDD 5.2).")]
        [SerializeField] private float _maxFire = 100f;
        [Tooltip("Meter drained per second of continuous flame.")]
        [SerializeField] private float _fireCostPerSecond = 30f;
        [SerializeField] private float _fireRegenPerSecond = 10f;
        [Tooltip("Roughly the dragon's own body length. Grabbing is a contact action, not a ranged one.")]
        [SerializeField] private float _grabRangeMetres = 3.5f;
        [SerializeField] private float _maxCarryMassKg = 25f;
        [SerializeField] private float _roarRadius = 60f;
        [Tooltip("Short by design (GDD 5.4) — the roar costs no resource, so the cooldown is the only thing stopping it being held.")]
        [SerializeField] private float _roarCooldownSeconds = 3f;
        [Tooltip("Echo hint reach. GDD 5.4 fixes this at ~150 m for every stage: a bigger dragon should not be better at finding secrets.")]
        [SerializeField] private float _echoHintRadius = 150f;

        [Header("Camera")]
        [SerializeField] private float _cameraBoomLength = 6f;

        [Header("Collision (GDD 5.7)")]
        [Tooltip("Relative impact speed above which the dragon tumbles and drops cargo.")]
        [SerializeField] private float _stunImpactSpeed = 22f;
        [SerializeField] private float _stunDuration = 1.4f;
        [Tooltip("Approach speed below which a landing is clean rather than a crash.")]
        [SerializeField] private float _safeLandingSpeed = 12f;

        public DragonStage Stage => _stage;
        public int XpThreshold => _xpThreshold;
        public BreathElement UnlockedBreath => _unlockedBreath;

        public float Scale => _scale;
        public float BodyLengthMetres => _bodyLengthMetres;
        public float WingspanMetres => _wingspanMetres;
        public float ColliderRadius => _colliderRadius;

        public float CruiseSpeed => _cruiseSpeed;
        public float DiveTerminalSpeed => _diveTerminalSpeed;
        public float MinSpeed => _minSpeed;

        public float YawRateDegrees => _yawRateDegrees;
        public float MaxBankDegrees => _maxBankDegrees;
        public float BankRateDegrees => _bankRateDegrees;
        public float MaxPitchDegrees => _maxPitchDegrees;
        public float PitchRateDegrees => _pitchRateDegrees;

        public float GlideSinkRate => _glideSinkRate;
        public float SoarEfficiency => _soarEfficiency;
        public float FlapClimbRate => _flapClimbRate;
        public float FlapForwardImpulse => _flapForwardImpulse;

        public float MaxStamina => _maxStamina;
        public float FlapStaminaPerSecond => _flapStaminaPerSecond;
        public float StaminaRegenPerSecond => _staminaRegenPerSecond;

        public float WalkSpeed => _walkSpeed;
        public float RunSpeed => _runSpeed;
        public float GroundTurnRateDegrees => _groundTurnRateDegrees;

        public float FireRange => _fireRange;
        public float FireConeDegrees => _fireConeDegrees;
        public float MaxFire => _maxFire;
        public float FireCostPerSecond => _fireCostPerSecond;
        public float FireRegenPerSecond => _fireRegenPerSecond;
        public float GrabRangeMetres => _grabRangeMetres;
        public float MaxCarryMassKg => _maxCarryMassKg;
        public float RoarRadius => _roarRadius;
        public float RoarCooldownSeconds => _roarCooldownSeconds;
        public float EchoHintRadius => _echoHintRadius;

        public float CameraBoomLength => _cameraBoomLength;

        public float StunImpactSpeed => _stunImpactSpeed;
        public float StunDuration => _stunDuration;
        public float SafeLandingSpeed => _safeLandingSpeed;

        /// <summary>
        /// Drag is derived, not authored, so the cruise and dive-terminal figures in the
        /// GDD 6.1 table are honoured exactly. At a full vertical dive gravity contributes
        /// +g and drag must cancel it precisely at terminal speed:
        ///     k * (terminal^2 - cruise^2) = g
        /// Authoring this by hand would silently drift away from the table.
        /// </summary>
        public float DragCoefficient
        {
            get
            {
                float spread = (_diveTerminalSpeed * _diveTerminalSpeed) - (_cruiseSpeed * _cruiseSpeed);
                return spread <= 1f ? 0f : DragonFlightConstants.Gravity / spread;
            }
        }

        private void OnValidate()
        {
            _diveTerminalSpeed = Mathf.Max(_diveTerminalSpeed, _cruiseSpeed + 1f);
            _minSpeed = Mathf.Clamp(_minSpeed, 0f, _cruiseSpeed);
        }
    }
}
