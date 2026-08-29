using Emberglide.World;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Splash and spray when the dragon meets water (GDD 8, and the "water skim" trick in the
    /// GDD 10 XP table).
    ///
    /// A pure OBSERVER, like DragonSpeedLines and DragonVerbEffects. It reads position and
    /// draws; it never touches the Rigidbody or the motor. Water resistance is deliberately NOT
    /// here — slowing the dragon is the flight model's business, and an effect that could nudge
    /// speed would make the feel impossible to tune. See the class remarks in DragonSpeedLines.
    ///
    /// Surface crossing is detected by SAMPLING, not by trigger callbacks. A trigger reports
    /// that entry happened, not where the surface was; at 34 m/s the dragon travels 0.57 m per
    /// frame, so a splash placed at the dragon's position on the event frame sits visibly under
    /// or over the water rather than on it.
    /// </summary>
    public sealed class DragonWater : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;

        [Tooltip("Burst when the dragon breaks the surface. Emitted at the crossing point, not at the dragon.")]
        [SerializeField] private ParticleSystem _splash;

        [Tooltip("Continuous spray while skimming just above the water at speed.")]
        [SerializeField] private ParticleSystem _spray;

        [Tooltip("Flat ring spreading across the surface at the impact point. Optional.")]
        [SerializeField] private ParticleSystem _ripple;

        [SerializeField] private AudioSource _source;

        [Header("Tuning")]
        [Tooltip("Height above the surface within which a fast dragon throws spray.")]
        [SerializeField] private float _skimHeight = 2.5f;

        [Tooltip("Speed ratio below which neither splash nor spray is worth drawing.")]
        [SerializeField] private float _minSpeedRatio = 0.35f;

        [Tooltip("Particles in a splash at full impact speed.")]
        [SerializeField] private int _splashParticles = 90;

        [Tooltip("Vertical speed, m/s, that counts as a full-strength impact.")]
        [SerializeField] private float _hardImpactSpeed = 24f;

        [SerializeField] private float _sprayRate = 70f;

        private WaterVolume _water;
        private bool _wasSubmerged;
        private Vector3 _lastPosition;
        private AudioClip _splashClip;

        private void Reset()
        {
            _dragon = GetComponentInParent<DragonController>();
        }

        private void Awake()
        {
            if (_dragon == null)
            {
                _dragon = GetComponentInParent<DragonController>() ?? FindAnyObjectByType<DragonController>();
            }

            _lastPosition = transform.position;
            _splashClip = Core.PlaceholderAudio.Thud();
        }

        private void LateUpdate()
        {
            if (_dragon == null || _dragon.Motor == null)
            {
                return;
            }

            Vector3 position = transform.position;
            _water = WaterVolume.At(position);

            if (_water == null)
            {
                _wasSubmerged = false;
                StopSpray();
                _lastPosition = position;
                return;
            }

            float surfaceY = _water.SurfaceY;
            bool submerged = position.y <= surfaceY;

            if (submerged != _wasSubmerged)
            {
                Splash(position, surfaceY, entering: submerged);
                _wasSubmerged = submerged;
            }

            UpdateSpray(position, surfaceY, submerged);

            _lastPosition = position;
        }

        /// <summary>
        /// Burst at the point the path actually crossed the plane, interpolated between last
        /// frame and this one, so the splash lands on the water rather than wherever the dragon
        /// had already travelled to.
        /// </summary>
        private void Splash(Vector3 position, float surfaceY, bool entering)
        {
            if (_splash == null)
            {
                return;
            }

            Vector3 delta = position - _lastPosition;
            float verticalSpeed = Mathf.Abs(delta.y) / Mathf.Max(0.0001f, Time.deltaTime);

            Vector3 crossing = position;

            if (Mathf.Abs(delta.y) > 0.0001f)
            {
                float t = Mathf.Clamp01((surfaceY - _lastPosition.y) / delta.y);
                crossing = Vector3.Lerp(_lastPosition, position, t);
            }

            crossing.y = surfaceY;

            float strength = Mathf.Clamp01(verticalSpeed / Mathf.Max(1f, _hardImpactSpeed));

            // Leaving the water throws less than hitting it, but never nothing: a dragon
            // surfacing with no spray at all reads as the water not being there.
            float scale = entering ? Mathf.Max(0.25f, strength) : Mathf.Max(0.15f, strength * 0.5f);

            _splash.transform.position = crossing;
            _splash.Emit(Mathf.Max(4, Mathf.RoundToInt(_splashParticles * scale)));

            // The ripple is what actually says "water" — droplets in the air could be anything,
            // but a ring spreading flat across a surface could not be anything else. Entry only:
            // a dragon leaving the water has already made its ring on the way in.
            if (_ripple != null && entering)
            {
                _ripple.transform.position = crossing;

                ParticleSystem.MainModule rippleMain = _ripple.main;
                rippleMain.startSize = Mathf.Lerp(6f, 22f, scale);

                _ripple.Emit(1);
            }

            if (_source != null && _splashClip != null)
            {
                _source.transform.position = crossing;
                _source.PlayOneShot(_splashClip, Mathf.Clamp01(0.25f + (scale * 0.75f)));
            }
        }

        private void UpdateSpray(Vector3 position, float surfaceY, bool submerged)
        {
            if (_spray == null)
            {
                return;
            }

            float height = position.y - surfaceY;
            bool skimming = !submerged
                            && height >= 0f
                            && height <= _skimHeight
                            && _dragon.Motor.SpeedRatio >= _minSpeedRatio;

            if (!skimming)
            {
                StopSpray();
                return;
            }

            // Spray rides the SURFACE under the dragon, not the dragon. Water thrown up by a
            // skim comes off the water; parented to the body it would trail through the air at
            // whatever altitude the dragon happened to be.
            Vector3 at = position;
            at.y = surfaceY;
            _spray.transform.position = at;

            // Fades out with height, so clearing the surface tapers off instead of cutting.
            float closeness = 1f - Mathf.Clamp01(height / Mathf.Max(0.01f, _skimHeight));

            ParticleSystem.EmissionModule emission = _spray.emission;
            emission.rateOverTime = _sprayRate * closeness * Mathf.Clamp01(_dragon.Motor.SpeedRatio);

            if (!_spray.isPlaying)
            {
                _spray.Play();
            }
        }

        private void StopSpray()
        {
            if (_spray != null && _spray.isPlaying)
            {
                _spray.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
