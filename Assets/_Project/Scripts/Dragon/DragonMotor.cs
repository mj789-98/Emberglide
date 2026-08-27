using System;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Integrates the GDD 5.1 flight model. States do not move the dragon themselves —
    /// they set the per-step parameters here and the physics does the rest, which is
    /// what makes the dive/soar energy exchange emergent rather than faked.
    /// </summary>
    [RequireComponent(typeof(Rigidbody))]
    public sealed class DragonMotor : MonoBehaviour
    {
        [SerializeField] private LayerMask _groundMask = ~0;

        private Rigidbody _rigidbody;

        // Attitude, tracked in degrees so the state machine can reason about it directly.
        private float _yawDegrees;
        private float _pitchDegrees;
        private float _bankDegrees;
        private Vector3 _groundNormal = Vector3.up;

        /// <summary>Identity, not default(Quaternion) -- see the note in GroundStep.</summary>
        private Quaternion _groundOrientation = Quaternion.identity;

        /// <summary>False until the body has been laid onto a surface at least once.</summary>
        private bool _hasGroundOrientation;

        /// <summary>How fast the body settles onto a new surface angle, per second.</summary>
        private const float kGroundAlignRate = 12f;

        /// <summary>Ceiling on the ground-snap correction, m/s. Keeps a ledge a fall, not a yank.</summary>
        private const float kMaxSnapSpeed = 6f;

        private float _speed;
        private bool _isTumbling;

        // Cargo mass as a fraction of the stage limit (GDD 5.3). Owned by the motor rather
        // than by the carry component because it is an aerodynamic property of the dragon,
        // and the flight model must not have to ask anything else what it weighs.
        private float _carryLoad;

        // Perched and Ground drive velocity directly instead of through the flight model.
        private bool _flightEnabled = true;
        private Vector3 _groundVelocity;

        // Magnitude of the velocity we asked for last step, to tell "blocked by the world"
        // apart from "has not been driven yet".
        private float _commandedSpeed;

        // Per-step parameters, written by the active state before each FixedUpdate.
        private Vector2 _steerInput;
        private float _thrustAcceleration;
        private float _sinkRate;
        private float _dragScale = 1f;
        private float _speedCeiling;
        private bool _steeringEnabled = true;

        private DragonStageData _stage;

        /// <summary>Raised on any collision, with the relative impact speed. GDD 5.7 turns this into a stun.</summary>
        public event Action<float, Vector3> Collided;

        public float Speed => _speed;
        public float PitchDegrees => _pitchDegrees;
        public float BankDegrees => _bankDegrees;
        public float YawDegrees => _yawDegrees;
        public bool IsTumbling => _isTumbling;
        public float CarryLoad => _carryLoad;
        public Vector3 Velocity => _rigidbody != null ? _rigidbody.linearVelocity : Vector3.zero;

        /// <summary>Speed as a multiple of the stage's cruise speed. Drives camera FOV and wind FX.</summary>
        public float SpeedRatio => _stage == null ? 0f : _speed / Mathf.Max(1f, _stage.CruiseSpeed);

        /// <summary>
        /// Surface angle under the dragon, from the downward ray rather than the sphere cast.
        /// Callers deciding what the ground IS want this; the sphere cast's normal is taken at
        /// the point the sphere touches, which on a slope is up-slope and steeper.
        /// </summary>
        public Vector3 GroundNormal => _groundNormal;

        private void Awake()
        {
            _rigidbody = GetComponent<Rigidbody>();
            _rigidbody.useGravity = false;
            _rigidbody.interpolation = RigidbodyInterpolation.Interpolate;
            _rigidbody.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _rigidbody.constraints = RigidbodyConstraints.FreezeRotation;

            Vector3 euler = transform.eulerAngles;
            _yawDegrees = euler.y;
        }

        public void Configure(DragonStageData stage)
        {
            _stage = stage;
            _speedCeiling = stage.DiveTerminalSpeed;
            _speed = Mathf.Max(_speed, stage.CruiseSpeed);
        }

        /// <summary>Called by the active state each frame. Resets to sane defaults after every physics step.</summary>
        public void SetSteering(Vector2 steer, bool enabled = true)
        {
            _steerInput = steer;
            _steeringEnabled = enabled;
        }

        public void SetAerodynamics(float sinkRate, float dragScale, float speedCeiling)
        {
            _sinkRate = sinkRate;
            _dragScale = Mathf.Max(0f, dragScale);
            _speedCeiling = Mathf.Max(1f, speedCeiling);
        }

        /// <summary>0 when empty, 1 at the stage's maximum carry mass. Heavy cargo sinks faster and turns wider.</summary>
        public void SetCarryLoad(float load01)
        {
            _carryLoad = Mathf.Clamp01(load01);
        }

        public void AddThrust(float acceleration)
        {
            _thrustAcceleration += acceleration;
        }

        /// <summary>
        /// Is there ground within reach. Tolerant by design -- this is the question the state
        /// machine asks, not a height measurement. Use <see cref="GroundNormal"/> for the
        /// surface angle and ProbeSurface for the height.
        ///
        /// The cast starts TWO radii up, not one. Unity's SphereCast reports nothing at all
        /// when the sphere overlaps a collider at its start, and at one radius the sphere's
        /// underside sat 0.06m above the feet -- fine while the dragon hovered, fatal once it
        /// actually rested on the ground, because on any slope the terrain rising up-slope
        /// clipped the sphere. Measured on a 27 degree slope: raycast hit at 0.600, sphere at
        /// radius 0.54 returned FALSE, and the same cast at radius 0.40 hit cleanly. The dragon
        /// then read as airborne every step, flipped to Glide, fought back to Ground, and
        /// jerked on the spot without moving.
        ///
        /// Starting higher and reaching further keeps the reach below the feet identical:
        /// it was radius - 1.6*radius = -0.6*radius, and it is now 2*radius - 2.6*radius.
        /// </summary>
        public bool IsGrounded(out RaycastHit hit)
        {
            float radius = _stage != null ? _stage.ColliderRadius : 0.6f;
            Vector3 origin = transform.position + (Vector3.up * radius * 2f);
            float probe = radius * (DragonFlightConstants.GroundProbeRadii + 1f);
            return Physics.SphereCast(origin, radius * 0.9f, Vector3.down, out hit, probe, _groundMask,
                QueryTriggerInteraction.Ignore);
        }

        /// <summary>
        /// Hands velocity control to the caller for the grounded states (GDD 5.6). The flight
        /// integrator is skipped entirely rather than fought with, so a perched dragon does
        /// not quietly accumulate airspeed.
        /// </summary>
        public void SetFlightEnabled(bool enabled)
        {
            _flightEnabled = enabled;
            _commandedSpeed = 0f;
            if (!enabled)
            {
                _groundVelocity = Vector3.zero;
            }
        }

        /// <summary>
        /// Ground movement. Only the horizontal command comes from the caller -- the surface
        /// itself is probed here, in FixedUpdate, because that is where it is needed and a
        /// normal sampled a frame earlier is already stale by the time it is used.
        /// </summary>
        public void SetGroundMotion(Vector3 velocity, float yawDegrees)
        {
            _groundVelocity = velocity;
            _yawDegrees = yawDegrees;
            _pitchDegrees = 0f;
            _bankDegrees = 0f;
        }

        /// <summary>
        /// Surface height and normal DIRECTLY under the dragon.
        ///
        /// A ray, not a sphere, and that distinction cost a long hunt. IsGrounded sphere-casts,
        /// which is right for "is there ground near me" but wrong for "how high is the ground":
        /// a SphereCast reports where the SPHERE first touches, and on a slope that contact
        /// sits up-slope of the dragon. Measured on a 29 degree slope, the sphere reported the
        /// surface 0.15m higher than a ray straight down did, and the dragon's true height
        /// error was 0.618m against a correction limit of one radius, 0.6 -- so the snap
        /// declared it a ledge, handed back to gravity, and the dragon hovered half a metre up
        /// bouncing between the two. That was the shake, and gravity sliding it downhill while
        /// the player held uphill was why it could not climb.
        ///
        /// Cast from a radius above the feet so the ray starts outside the terrain, and reach
        /// three radii so a step down is still found.
        /// </summary>
        private bool ProbeSurface(float radius, out Vector3 point, out Vector3 normal)
        {
            Vector3 origin = transform.position + (Vector3.up * radius);

            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, radius * 3f, _groundMask,
                    QueryTriggerInteraction.Ignore))
            {
                point = hit.point;
                normal = hit.normal;
                return true;
            }

            point = transform.position;
            normal = Vector3.up;
            return false;
        }

        /// <summary>
        /// Moves the dragon along the ground, and holds it ON the ground rather than letting
        /// the collision solver sort it out.
        ///
        /// The previous version added gravity to the vertical velocity every step and left the
        /// solver to push back out. Measured at rest that leaves a standing linearVelocity of
        /// about -0.48 m/s: the dragon falls into the terrain and is ejected, every physics
        /// step, forever. On flat ground it is small enough to miss. On a slope the ejection is
        /// along the surface normal, so it becomes a sideways shove as well -- which is both the
        /// vibration and the slow slide downhill an idle dragon showed.
        ///
        /// Snapping instead of colliding also stabilises the body angle. The alignment below
        /// follows the probe normal, and while the dragon was bouncing that normal changed every
        /// step, so the body chased it and never settled.
        /// </summary>
        private void GroundStep(float dt)
        {
            Vector3 horizontal = new Vector3(_groundVelocity.x, 0f, _groundVelocity.z);
            float radius = _stage != null ? _stage.ColliderRadius : 0.6f;

            if (ProbeSurface(radius, out Vector3 surfacePoint, out Vector3 surfaceNormal))
            {
                _groundNormal = surfaceNormal;

                // Along the surface, never into it. Without the projection, walking downhill
                // drives the dragon into the slope and walking uphill lifts it off.
                //
                // Re-normalised to the commanded speed, because projecting a horizontal vector
                // onto an incline SHORTENS it: measured on a 25 degree slope, a commanded
                // 2.5 m/s walked at 2.17. That makes WalkSpeed mean different things on
                // different ground, and it desyncs DragonAnimation, which scales the walk clip
                // by Speed -- the feet would slide on every slope.
                Vector3 along = Vector3.ProjectOnPlane(horizontal, surfaceNormal);

                if (along.sqrMagnitude > 0.000001f)
                {
                    along = along.normalized * horizontal.magnitude;
                }

                // Straight to the surface height under the dragon. ProbeSurface returns the
                // point directly beneath, so this is a plain difference -- no plane projection
                // and no correction limit to trip over.
                float error = surfacePoint.y - transform.position.y;
                along.y += Mathf.Clamp(error / Mathf.Max(dt, 0.0001f), -kMaxSnapSpeed, kMaxSnapSpeed);

                _rigidbody.linearVelocity = along;
            }
            else
            {
                // Nothing under us: fall. The state machine decides when that becomes Glide.
                horizontal.y = _rigidbody.linearVelocity.y - (DragonFlightConstants.Gravity * dt);
                _rigidbody.linearVelocity = horizontal;
                _groundNormal = Vector3.up;
            }

            // Heading laid onto the surface, NOT the surface tilt applied on top of a heading.
            //
            // FromToRotation(up, normal) * Euler(0, yaw, 0) was the obvious composition and is
            // wrong: it rotates the already-yawed body about Cross(up, normal), which swings
            // the forward vector off the bearing that was asked for. The dragon then walks on
            // one heading while pointing at another, and reading its transform back to steer
            // by compounds the error every step -- commanded straight uphill, it wandered
            // across the slope and drifted down.
            //
            // Projecting the desired forward onto the surface keeps the bearing exact and lets
            // the normal supply only the tilt.
            Vector3 desiredForward = Quaternion.Euler(0f, _yawDegrees, 0f) * Vector3.forward;
            Vector3 forwardOnSurface = Vector3.ProjectOnPlane(desiredForward, _groundNormal);

            if (forwardOnSurface.sqrMagnitude < 0.000001f)
            {
                forwardOnSurface = desiredForward;
            }

            Quaternion onSurface = Quaternion.LookRotation(forwardOnSurface.normalized, _groundNormal);

            // A bool, NOT a comparison against default(Quaternion).
            //
            // default(Quaternion) is (0,0,0,0) -- the ZERO quaternion, which has length 0 and is
            // not a rotation at all. Worse, Unity's Quaternion == compares by dot product rather
            // than by component, and Dot((0,0,0,0),(0,0,0,0)) is 0, so "_groundOrientation ==
            // default" is FALSE even when the field really is default. The first-frame branch
            // therefore never ran, every step slerped FROM a zero quaternion, and the result was
            // non-unit -- which is what MoveRotation rejects with "Rotation quaternions must be
            // unit length".
            _groundOrientation = _hasGroundOrientation
                ? Quaternion.Slerp(_groundOrientation, onSurface, 1f - Mathf.Exp(-kGroundAlignRate * dt))
                : onSurface;

            _hasGroundOrientation = true;
            _rigidbody.MoveRotation(_groundOrientation.normalized);

            // Reported from the horizontal command, which after the re-normalisation above is
            // also the speed actually travelled along the surface.
            _speed = horizontal.magnitude;
        }

        private void FixedUpdate()
        {
            if (_stage == null || _isTumbling)
            {
                return;
            }

            if (!_flightEnabled)
            {
                GroundStep(Time.fixedDeltaTime);
                return;
            }

            float dt = Time.fixedDeltaTime;

            // If the world blocked us last step, the tracked airspeed is a fiction. Bleeding it
            // back toward reality is what stops a dragon grinding along a cliff at cruise speed
            // forever. Compared against what we actually commanded, not against _speed, so the
            // first step after spawning or taking off is not mistaken for a collision.
            float achieved = _rigidbody.linearVelocity.magnitude;
            if (_commandedSpeed > 0.01f && achieved < _commandedSpeed * 0.5f)
            {
                _speed = Mathf.Max(_stage.MinSpeed, achieved);
            }

            IntegrateAttitude(dt);
            IntegrateSpeed(dt);

            float sink = _sinkRate
                         + (_carryLoad * _stage.GlideSinkRate * DragonFlightConstants.CarrySinkPenalty);

            Vector3 commanded = (transform.forward * _speed) + (Vector3.down * sink);
            _rigidbody.linearVelocity = commanded;
            _commandedSpeed = commanded.magnitude;

            // Consumed — states re-declare their intent every frame.
            _thrustAcceleration = 0f;
        }

        /// <summary>
        /// Bank-to-turn. The stick rolls the dragon and yaw is derived from the bank angle,
        /// scaled by speed. This is the single biggest reason flight reads as flight rather
        /// than as a floating camera.
        /// </summary>
        private void IntegrateAttitude(float dt)
        {
            if (_steeringEnabled)
            {
                float bankTarget = -_steerInput.x * _stage.MaxBankDegrees;
                _bankDegrees = Mathf.MoveTowards(_bankDegrees, bankTarget, _stage.BankRateDegrees * dt);

                float pitchTarget = _steerInput.y * _stage.MaxPitchDegrees;
                _pitchDegrees = Mathf.MoveTowards(_pitchDegrees, pitchTarget, _stage.PitchRateDegrees * dt);
            }
            else
            {
                _bankDegrees = Mathf.MoveTowards(_bankDegrees, 0f, _stage.BankRateDegrees * dt);
                _pitchDegrees = Mathf.MoveTowards(_pitchDegrees, 0f, _stage.PitchRateDegrees * dt);
            }

            float speedFactor = Mathf.Clamp(_speed / Mathf.Max(1f, _stage.CruiseSpeed), 0.35f, 1.6f);
            float loadFactor = 1f - (_carryLoad * DragonFlightConstants.CarryYawPenalty);
            float yawRate = -Mathf.Sin(_bankDegrees * Mathf.Deg2Rad) * _stage.YawRateDegrees * speedFactor * loadFactor;
            _yawDegrees += yawRate * dt;

            // Unity's x-euler is nose-down-positive, so a nose-up pitch is negated here.
            _rigidbody.MoveRotation(Quaternion.Euler(-_pitchDegrees, _yawDegrees, _bankDegrees));
        }

        /// <summary>
        /// Speed comes from pitch, not from the state. Nose down and gravity feeds the
        /// dragon speed; nose up and it pays speed back for altitude at a lossy rate.
        /// Drag trims toward cruise so level flight holds its speed (GDD 5.1).
        /// </summary>
        private void IntegrateSpeed(float dt)
        {
            float sinPitch = transform.forward.y;

            float gravityTerm = -DragonFlightConstants.Gravity * sinPitch;
            if (sinPitch > 0f)
            {
                // Climbing costs more speed than a perfect exchange would — this is the
                // 0.75 soar efficiency, and it is why dive-soar chains eventually decay.
                gravityTerm /= Mathf.Max(0.1f, _stage.SoarEfficiency);
            }

            float cruise = _stage.CruiseSpeed;
            float dragTerm = -_stage.DragCoefficient * _dragScale * ((_speed * _speed) - (cruise * cruise));

            _speed += (gravityTerm + dragTerm + _thrustAcceleration) * dt;
            _speed = Mathf.Clamp(_speed, _stage.MinSpeed, _speedCeiling);
        }

        /// <summary>Hands control to the physics engine for the GDD 5.7 tumble.</summary>
        public void EnterTumble(Vector3 impulse)
        {
            _isTumbling = true;
            _rigidbody.useGravity = true;
            _rigidbody.constraints = RigidbodyConstraints.None;
            _rigidbody.AddForce(impulse, ForceMode.VelocityChange);
            _rigidbody.AddTorque(UnityEngine.Random.insideUnitSphere * 4f, ForceMode.VelocityChange);
        }

        public void ExitTumble()
        {
            _isTumbling = false;
            _commandedSpeed = 0f;
            _rigidbody.useGravity = false;
            _rigidbody.constraints = RigidbodyConstraints.FreezeRotation;
            _rigidbody.angularVelocity = Vector3.zero;

            // Recover a clean attitude from wherever the tumble left us.
            _yawDegrees = transform.eulerAngles.y;
            _pitchDegrees = 0f;
            _groundNormal = Vector3.up;
            _groundOrientation = Quaternion.identity;
            _hasGroundOrientation = false;
            _bankDegrees = 0f;
            _speed = Mathf.Max(_stage != null ? _stage.MinSpeed : 6f, _rigidbody.linearVelocity.magnitude * 0.5f);
        }

        /// <summary>Places the dragon without fighting the integrator. Used by the grey-box spawn and by perching.</summary>
        public void Teleport(Vector3 position, float yawDegrees)
        {
            _yawDegrees = yawDegrees;
            _pitchDegrees = 0f;
            _bankDegrees = 0f;
            _rigidbody.position = position;
            _rigidbody.rotation = Quaternion.Euler(0f, yawDegrees, 0f);
            transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yawDegrees, 0f));
            _rigidbody.linearVelocity = Vector3.zero;
            _commandedSpeed = 0f;
        }

        public void SetSpeed(float speed)
        {
            _speed = Mathf.Clamp(speed, _stage != null ? _stage.MinSpeed : 0f, _speedCeiling);
        }

        private void OnCollisionEnter(Collision collision)
        {
            Collided?.Invoke(collision.relativeVelocity.magnitude, collision.GetContact(0).normal);
        }
    }
}
