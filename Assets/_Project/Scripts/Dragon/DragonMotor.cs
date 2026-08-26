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
        private Quaternion _groundOrientation;

        /// <summary>How fast the body settles onto a new surface angle, per second.</summary>
        private const float kGroundAlignRate = 12f;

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

        public bool IsGrounded(out RaycastHit hit)
        {
            float radius = _stage != null ? _stage.ColliderRadius : 0.6f;
            float probe = radius * DragonFlightConstants.GroundProbeRadii;
            Vector3 origin = transform.position + (Vector3.up * radius);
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
        /// Ground movement, and the surface it is happening on.
        ///
        /// The normal is not decoration. The body collider is a capsule lying along the
        /// dragon's forward axis, so on a slope a level dragon rests on the uphill end of that
        /// capsule and the rest of it hangs in the air -- the longer the body, the worse it
        /// looks, and at Ancient the capsule is long. Tilting to the surface puts the whole
        /// underside on the ground, which is both what a walking animal does and what stops
        /// the float.
        /// </summary>
        public void SetGroundMotion(Vector3 velocity, float yawDegrees, Vector3 groundNormal)
        {
            _groundVelocity = velocity;
            _yawDegrees = yawDegrees;
            _pitchDegrees = 0f;
            _bankDegrees = 0f;
            _groundNormal = groundNormal.sqrMagnitude > 0.001f ? groundNormal.normalized : Vector3.up;
        }

        private void FixedUpdate()
        {
            if (_stage == null || _isTumbling)
            {
                return;
            }

            if (!_flightEnabled)
            {
                // Gravity still applies on the ground so slopes and ledges behave.
                _groundVelocity.y = _rigidbody.linearVelocity.y - (DragonFlightConstants.Gravity * Time.fixedDeltaTime);
                _rigidbody.linearVelocity = _groundVelocity;
                // Heading first, then lie it down onto the surface. Smoothed rather than
                // snapped: the normal changes abruptly at terrain triangle edges, and applying
                // it raw makes the dragon twitch as it walks across them.
                Quaternion heading = Quaternion.Euler(0f, _yawDegrees, 0f);
                Quaternion onSurface = Quaternion.FromToRotation(Vector3.up, _groundNormal) * heading;
                _groundOrientation = _groundOrientation == default
                    ? onSurface
                    : Quaternion.Slerp(_groundOrientation, onSurface, 1f - Mathf.Exp(-kGroundAlignRate * Time.fixedDeltaTime));

                _rigidbody.MoveRotation(_groundOrientation);
                _speed = new Vector3(_groundVelocity.x, 0f, _groundVelocity.z).magnitude;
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
            _groundOrientation = default;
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
