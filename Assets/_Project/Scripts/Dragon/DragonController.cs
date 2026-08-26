using System.Collections.Generic;
using Emberglide.Dragon.States;
using Emberglide.Dragon.Verbs;
using Emberglide.World;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// The hub that owns the dragon's input, motor, stamina and state machine, and the
    /// stage data that tunes all of them. Everything else about the dragon hangs off this.
    /// </summary>
    [RequireComponent(typeof(DragonMotor))]
    public sealed class DragonController : MonoBehaviour
    {
        [Header("Stage data (GDD 6.1)")]
        [Tooltip("One entry per DragonStage, in ascending order.")]
        [SerializeField] private DragonStageData[] _stages = new DragonStageData[4];
        [SerializeField] private DragonStage _startingStage = DragonStage.Hatchling;

        [Header("Scene references")]
        [Tooltip("Child transform holding the visual model. Scaled per stage; never scale the rigidbody root.")]
        [SerializeField] private Transform _modelRoot;
        [SerializeField] private CapsuleCollider _bodyCollider;

        private readonly HashSet<ILiftSource> _activeLift = new();
        private readonly DragonStateMachine _machine = new();

        private DragonStageData _stage;

        // Latched in Update, consumed in FixedUpdate. WasPressedThisFrame is a *frame*
        // question, and FixedUpdate may run twice in a frame or not at all — reading it
        // there directly would silently eat grabs on a slow frame and double them on a fast
        // one. Everything else the dragon does already runs on the physics clock, so the
        // presses are queued to meet it rather than moving the verbs off it.
        private bool _grabQueued;
        private bool _roarQueued;

        public DragonMotor Motor { get; private set; }
        public DragonInput Input { get; private set; }
        public DragonStamina Stamina { get; private set; }

        public DragonCarry Carry { get; private set; }
        public DragonBreath Breath { get; private set; }
        public DragonRoar Roar { get; private set; }

        public DragonStageData Stage => _stage;
        public DragonStateId CurrentState => _machine.CurrentId;

        /// <summary>What the legs are doing (GDD 5.6). Meaningless unless <see cref="CurrentState"/> is Ground.</summary>
        public GroundGait Gait { get; private set; }
        public Vector3 LastImpactNormal { get; private set; } = Vector3.up;

        public bool IsInLift => _activeLift.Count > 0;

        /// <summary>Strongest climb from any lift source the dragon is currently inside.</summary>
        public float LiftClimbRate
        {
            get
            {
                float climb = 0f;
                foreach (ILiftSource source in _activeLift)
                {
                    if (source != null)
                    {
                        climb = Mathf.Max(climb, source.ClimbRateAt(transform.position));
                    }
                }

                return climb;
            }
        }

        private void Awake()
        {
            Motor = GetComponent<DragonMotor>();
            Input = new DragonInput();

            ApplyStage(_startingStage);
            Stamina = new DragonStamina(_stage.MaxStamina);

            SetUpVerbs();

            _machine.Register(new GlideState(this));
            _machine.Register(new FlapState(this));
            _machine.Register(new DiveState(this));
            _machine.Register(new SoarState(this));
            _machine.Register(new PerchedState(this));
            _machine.Register(new GroundState(this));
            _machine.Register(new StunnedState(this));
        }

        private void OnEnable()
        {
            Input.Enable();
            Motor.Collided += OnMotorCollided;
            _machine.Start(DragonStateId.Glide);
        }

        private void Update()
        {
            if (Input.GrabPressed)
            {
                _grabQueued = true;
            }

            if (Input.RoarPressed)
            {
                _roarQueued = true;
            }
        }

        private void OnDisable()
        {
            Input.Disable();
            Motor.Collided -= OnMotorCollided;
        }

        private void OnDestroy()
        {
            Input?.Dispose();
        }

        // The whole state machine runs on the physics clock so a state's intent is never
        // stale by the time the motor integrates it.
        private void FixedUpdate()
        {
            _machine.Tick(Time.fixedDeltaTime);
            TickVerbs(Time.fixedDeltaTime);

            if (IsInLift)
            {
                Stamina.Refill();
            }
        }

        /// <summary>
        /// The Phase 3 verbs (GDD 5.2-5.4) are separate components so each one can be read,
        /// tuned and disabled on its own, but they are added here rather than authored on
        /// the prefab: a dragon without them is not a dragon, and a missing component would
        /// show up as a verb that quietly does nothing.
        /// </summary>
        private void SetUpVerbs()
        {
            Carry = Ensure<DragonCarry>();
            Breath = Ensure<DragonBreath>();
            Roar = Ensure<DragonRoar>();
            Ensure<DragonDiscovery>();

            Carry.Initialise(this, _bodyCollider);
            Breath.Initialise(this);
            Roar.Initialise(this);
        }

        private T Ensure<T>() where T : Component
        {
            T existing = GetComponent<T>();
            return existing != null ? existing : gameObject.AddComponent<T>();
        }

        /// <summary>
        /// Verbs are usable from every state except Stunned, on the ground as much as in the
        /// air — a dragon that cannot breathe fire while perched at a brazier would make the
        /// most obvious use of the verb the one that does not work.
        /// </summary>
        private void TickVerbs(float deltaTime)
        {
            bool stunned = _machine.CurrentId == DragonStateId.Stunned;

            bool grab = _grabQueued && !stunned;
            bool roar = _roarQueued && !stunned;
            _grabQueued = false;
            _roarQueued = false;

            Breath.Tick(deltaTime, !stunned && Input.FireHeld);
            Carry.Tick(grab);

            if (roar)
            {
                Roar.TryRoar();
            }
        }

        public void ChangeState(DragonStateId id)
        {
            _machine.Request(id);
        }

        /// <summary>Called by <see cref="GroundState"/> each step. The animator will read <see cref="Gait"/> once there is a rig to drive.</summary>
        public void ReportGait(GroundGait gait)
        {
            Gait = gait;
        }

        /// <summary>
        /// Applies a stage's data to the motor, collider and model scale. Called on spawn
        /// and at every stage-up (GDD 6.4).
        /// </summary>
        public void ApplyStage(DragonStage stage)
        {
            DragonStageData data = FindStageData(stage);
            if (data == null)
            {
                Debug.LogError($"No DragonStageData assigned for {stage}.", this);
                return;
            }

            _stage = data;

            if (Motor == null)
            {
                Motor = GetComponent<DragonMotor>();
            }

            Motor.Configure(_stage);
            Stamina?.SetMax(_stage.MaxStamina);

            if (_modelRoot != null)
            {
                _modelRoot.localScale = Vector3.one * _stage.Scale;
            }

            if (_bodyCollider != null)
            {
                _bodyCollider.radius = _stage.ColliderRadius;
                _bodyCollider.height = Mathf.Max(_stage.BodyLengthMetres, _stage.ColliderRadius * 2f);
                _bodyCollider.direction = 2; // Along the dragon's forward axis.

                // Centre lifted by exactly one radius, so the BOTTOM of the capsule sits on the
                // transform origin -- which is where the model's feet are.
                //
                // Two things depend on that and disagreed with each other before:
                //
                //   Physics rests the dragon on the capsule. With the centre at zero the
                //   capsule's lowest point was a full radius BELOW the origin, so the body came
                //   to rest a radius up in the air and the model floated over the ground.
                //
                //   DragonMotor.IsGrounded casts from origin + up*radius, downward by
                //   1.6 radii. That assumes the feet are AT the origin. Resting a radius high
                //   put the ground 0.6 below the origin and the cast ended at 0.36 below, so
                //   the probe missed the ground the dragon was standing on and the dragon never
                //   registered as grounded.
                //
                // Derived from the radius rather than typed in, because ApplyStage rewrites the
                // radius per stage: a hand-set centre is correct at exactly one size and wrong
                // at the other three.
                _bodyCollider.center = new Vector3(0f, _stage.ColliderRadius, 0f);
            }
        }

        private DragonStageData FindStageData(DragonStage stage)
        {
            foreach (DragonStageData candidate in _stages)
            {
                if (candidate != null && candidate.Stage == stage)
                {
                    return candidate;
                }
            }

            return null;
        }

        /// <summary>
        /// Landing skill check (GDD 5.1): touching down under the stage's safe approach
        /// speed perches cleanly. Above it, the collision handler turns it into a stun.
        /// </summary>
        public bool TryDetectLanding()
        {
            if (Motor.Speed > _stage.SafeLandingSpeed)
            {
                return false;
            }

            if (!Motor.IsGrounded(out _))
            {
                return false;
            }

            ChangeState(DragonStateId.Perched);
            return true;
        }

        public void TakeOff()
        {
            Motor.SetFlightEnabled(true);
            Motor.SetSpeed(_stage.CruiseSpeed * 0.6f);
            ChangeState(DragonStateId.Flap);
        }

        /// <summary>A hard impact drops whatever you were carrying (GDD 5.7).</summary>
        public void DropCarriedObject()
        {
            Carry?.Drop();
        }

        private void OnMotorCollided(float impactSpeed, Vector3 normal)
        {
            if (_machine.CurrentId == DragonStateId.Stunned)
            {
                return;
            }

            if (impactSpeed < _stage.StunImpactSpeed)
            {
                // A graze scrubs speed rather than ending the flight. Without this, clipping
                // scenery below the stun threshold just wedges the dragon against it.
                Motor.SetSpeed(Motor.Speed * 0.5f);
                return;
            }

            LastImpactNormal = normal;
            ChangeState(DragonStateId.Stunned);
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.TryGetComponent(out ILiftSource source))
            {
                _activeLift.Add(source);
            }
        }

        private void OnTriggerExit(Collider other)
        {
            if (other.TryGetComponent(out ILiftSource source))
            {
                _activeLift.Remove(source);
            }
        }
    }
}
