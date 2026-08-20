using System.Collections.Generic;
using Emberglide.Dragon.States;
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

        public DragonMotor Motor { get; private set; }
        public DragonInput Input { get; private set; }
        public DragonStamina Stamina { get; private set; }

        public DragonStageData Stage => _stage;
        public DragonStateId CurrentState => _machine.CurrentId;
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

            if (IsInLift)
            {
                Stamina.Refill();
            }
        }

        public void ChangeState(DragonStateId id)
        {
            _machine.Request(id);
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

        /// <summary>Phase 3 (GDD 5.3). A stun drops cargo; there is nothing to drop yet.</summary>
        public void DropCarriedObject()
        {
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
