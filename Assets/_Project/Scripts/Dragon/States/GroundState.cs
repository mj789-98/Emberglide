using UnityEngine;

namespace Emberglide.Dragon.States
{
    /// <summary>
    /// Ground locomotion (GDD 5.6). Deliberately unglamorous — dragons are awkward on
    /// land, and walking should always feel like the slow way to travel.
    ///
    /// The awkwardness is authored, not accidental: acceleration is slow, turning while
    /// moving is slower than turning on the spot, and anything steeper than a ramp has to
    /// be flown up. Every one of those makes the wings the answer, which is the point.
    /// </summary>
    public sealed class GroundState : DragonStateBase
    {
        private const float kIdleStickDeflection = 0.15f;
        private const float kIdleGraceSeconds = 0.35f;

        /// <summary>Forward stick past which the dragon commits to walking rather than pivoting.</summary>
        private const float kWalkStickDeflection = 0.2f;

        /// <summary>Seconds to reach full gait speed, and to stop. A dragon has mass; it does not start and stop like a cursor.</summary>
        private const float kAccelerationSeconds = 0.55f;
        private const float kBrakingSeconds = 0.3f;

        /// <summary>Turning on the spot is quicker than turning under way — that difference is what makes the two read as different moves.</summary>
        private const float kTurnInPlaceScale = 1.4f;
        private const float kTurnUnderWayScale = 0.65f;

        /// <summary>
        /// Steepest slope the dragon will walk up. Above this it slides rather than climbs,
        /// which stops the ground controller quietly becoming a way to scale the caldera
        /// wall that GDD 5.1 wants you to work ridge lift for.
        /// </summary>
        private const float kSlopeLimitDegrees = 42f;

        /// <summary>Grace before an unsupported dragon starts flying. Long enough to cross a gap in the terrain collider, short enough that walking off a cliff reads as falling.</summary>
        private const float kCoyoteSeconds = 0.25f;

        private float _idleFor;
        private float _airborneFor;
        private float _speed;

        public GroundState(DragonController dragon) : base(dragon)
        {
        }

        public override DragonStateId Id => DragonStateId.Ground;

        public override void Enter()
        {
            base.Enter();
            _idleFor = 0f;
            _airborneFor = 0f;
            _speed = 0f;
            Motor.SetFlightEnabled(false);
        }

        public override void Exit()
        {
            Motor.SetFlightEnabled(true);
            Dragon.ReportGait(GroundGait.Idle);
            _groundNormal = Motor.IsGrounded(out RaycastHit landed) ? landed.normal : Vector3.up;
        }

        /// <summary>Surface under the dragon, from the ground probe. Up until the first probe.</summary>
        private Vector3 _groundNormal = Vector3.up;

        public override void Tick(float deltaTime)
        {
            if (Input.FlapHeld)
            {
                Dragon.TakeOff();
                return;
            }

            if (LostTheGround(deltaTime))
            {
                Dragon.ChangeState(DragonStateId.Glide);
                return;
            }

            Vector2 steer = Input.Steer;
            float forwardInput = Mathf.Clamp01(steer.y);
            bool walking = forwardInput > kWalkStickDeflection;

            float turnScale = walking ? kTurnUnderWayScale : kTurnInPlaceScale;
            float yaw = Motor.YawDegrees + (steer.x * Stage.GroundTurnRateDegrees * turnScale * deltaTime);

            float targetSpeed = walking
                ? forwardInput * (Input.SprintHeld ? Stage.RunSpeed : Stage.WalkSpeed)
                : 0f;

            // Ramped rather than assigned, so a dragon breaking into a run looks like it is
            // getting under way rather than teleporting up to speed.
            float ramp = targetSpeed > _speed
                ? Stage.RunSpeed / kAccelerationSeconds
                : Stage.RunSpeed / kBrakingSeconds;
            _speed = Mathf.MoveTowards(_speed, targetSpeed, ramp * deltaTime);

            Vector3 heading = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
            Motor.SetGroundMotion(heading * BlockedBySlope(heading, _speed), yaw, _groundNormal);

            Dragon.ReportGait(ClassifyGait(steer, walking));

            Stamina.Regenerate(Stage.StaminaRegenPerSecond * 1.5f, deltaTime);

            _idleFor = steer.magnitude > kIdleStickDeflection ? 0f : _idleFor + deltaTime;
            if (_idleFor > kIdleGraceSeconds)
            {
                Dragon.ChangeState(DragonStateId.Perched);
            }
        }

        private GroundGait ClassifyGait(Vector2 steer, bool walking)
        {
            if (walking)
            {
                return Input.SprintHeld ? GroundGait.Run : GroundGait.Walk;
            }

            return Mathf.Abs(steer.x) > kIdleStickDeflection ? GroundGait.TurnInPlace : GroundGait.Idle;
        }

        /// <summary>
        /// Zeroes the commanded speed when the ground ahead is too steep to walk. Checked
        /// against the surface under the dragon rather than by probing ahead: the terrain
        /// under a dragon standing at the foot of a cliff is already the cliff.
        /// </summary>
        private float BlockedBySlope(Vector3 heading, float speed)
        {
            if (speed <= 0.01f || !Motor.IsGrounded(out RaycastHit hit))
            {
                return speed;
            }

            if (Vector3.Angle(hit.normal, Vector3.up) <= kSlopeLimitDegrees)
            {
                return speed;
            }

            // Only climbing is barred. Walking down an over-steep face stays allowed, because
            // blocking both directions would pin the dragon to whatever slope it slid onto.
            // A surface normal tilts toward the downhill side, so its horizontal component
            // is the downhill bearing.
            Vector3 downhill = Vector3.ProjectOnPlane(hit.normal, Vector3.up);
            return Vector3.Dot(heading, downhill) > 0f ? speed : 0f;
        }

        private bool LostTheGround(float deltaTime)
        {
            if (Motor.IsGrounded(out RaycastHit hit))
            {
                // Kept so the body can be laid down onto the surface. This probe already runs
                // every tick, so the normal is free -- it was simply being discarded.
                _groundNormal = hit.normal;
                _airborneFor = 0f;
                return false;
            }

            _airborneFor += deltaTime;
            return _airborneFor > kCoyoteSeconds;
        }
    }
}
