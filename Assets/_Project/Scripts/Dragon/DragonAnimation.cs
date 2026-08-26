using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Drives the sourced model's Animator from the flight state machine (GDD 5.1, 5.6).
    ///
    /// This is deliberately a ONE-WAY read. The animation layer observes
    /// <see cref="DragonController"/> and plays a clip; it never moves the dragon, never reads
    /// input, and nothing in the flight model depends on it existing. Delete this component and
    /// the dragon still flies exactly as before, just as a T-pose.
    ///
    /// That direction matters more than it looks. The sourced pack (Malbers Little Dragons)
    /// ships a complete creature controller of its own -- Animal, MalbersInput, StepsManager --
    /// which is a second, competing flight model attached to the same Rigidbody. Those
    /// components are stripped on import (see DragonModelBuilder); this class is what replaces
    /// them, and it is the only thing that should ever talk to the Animator.
    ///
    /// Clips come from the pack's "In Place" set rather than its Root Motion set, for the same
    /// reason: DragonMotor owns the Rigidbody, and root motion would fight it for control of
    /// the transform.
    /// </summary>
    public sealed class DragonAnimation : MonoBehaviour
    {
        // Animator state names, matching the controller DragonModelBuilder generates.
        public const string StateGlide = "Glide";
        public const string StateFlap = "Flap";
        public const string StateDive = "Dive";
        public const string StateSoar = "Soar";
        public const string StatePerched = "Perched";
        public const string StateStunned = "Stunned";
        public const string StateGroundIdle = "GroundIdle";
        public const string StateGroundTurn = "GroundTurn";
        public const string StateGroundWalk = "GroundWalk";
        public const string StateGroundRun = "GroundRun";

        [SerializeField] private DragonController _controller;
        [SerializeField] private Animator _animator;

        [Tooltip("Blend time between clips, in seconds.")]
        [SerializeField] private float _crossFade = 0.15f;

        [Header("Gait playback")]
        [Tooltip("Ground speed, in m/s, at which the walk clip plays at its authored rate.")]
        [SerializeField] private float _walkReferenceSpeed = 2.2f;

        [Tooltip("Ground speed, in m/s, at which the run clip plays at its authored rate.")]
        [SerializeField] private float _runReferenceSpeed = 7f;

        private string _current;

        private void Reset()
        {
            _controller = GetComponentInParent<DragonController>();
            _animator = GetComponentInChildren<Animator>();
        }

        private void Awake()
        {
            if (_controller == null)
            {
                _controller = GetComponentInParent<DragonController>();
            }

            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>();
            }

            if (_animator != null)
            {
                // Non-negotiable: root motion would move the dragon behind DragonMotor's back.
                _animator.applyRootMotion = false;
            }
        }

        /// <summary>
        /// LateUpdate, so the state read is the settled one. The state machine runs on the
        /// physics clock and can change state more than once in a rendered frame; reading it
        /// here means one crossfade per frame against the state that actually stuck.
        /// </summary>
        private void LateUpdate()
        {
            if (_controller == null || _animator == null || _animator.runtimeAnimatorController == null)
            {
                return;
            }

            string next = Resolve(_controller.CurrentState, _controller.Gait);

            if (next != _current)
            {
                _animator.CrossFadeInFixedTime(next, _crossFade);
                _current = next;
            }

            _animator.speed = PlaybackSpeed(next);
        }

        private static string Resolve(DragonStateId state, GroundGait gait)
        {
            switch (state)
            {
                case DragonStateId.Glide: return StateGlide;
                case DragonStateId.Flap: return StateFlap;
                case DragonStateId.Dive: return StateDive;
                case DragonStateId.Soar: return StateSoar;
                case DragonStateId.Perched: return StatePerched;
                case DragonStateId.Stunned: return StateStunned;

                case DragonStateId.Ground:
                    switch (gait)
                    {
                        case GroundGait.Run: return StateGroundRun;
                        case GroundGait.Walk: return StateGroundWalk;
                        case GroundGait.TurnInPlace: return StateGroundTurn;
                        default: return StateGroundIdle;
                    }

                default: return StateGlide;
            }
        }

        /// <summary>
        /// Scales the walk and run clips to the speed actually being travelled, so the feet do
        /// not skate. Everything else plays at its authored rate -- a wingbeat has a natural
        /// tempo and speeding it up with airspeed reads as panic rather than as effort.
        /// </summary>
        private float PlaybackSpeed(string state)
        {
            if (_controller.Motor == null)
            {
                return 1f;
            }

            if (state == StateGroundWalk)
            {
                return Mathf.Clamp(_controller.Motor.Speed / Mathf.Max(0.1f, _walkReferenceSpeed), 0.4f, 2f);
            }

            if (state == StateGroundRun)
            {
                return Mathf.Clamp(_controller.Motor.Speed / Mathf.Max(0.1f, _runReferenceSpeed), 0.5f, 2f);
            }

            return 1f;
        }
    }
}
