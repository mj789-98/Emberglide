using Emberglide.Core;
using Emberglide.Dragon.Verbs;
using Emberglide.World.Verbs;
using UnityEngine;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Makes the verbs visible and audible, so the Phase 3 gate can be judged (GDD 12.3).
    ///
    /// The gate asks for "at least three DISTINCT uses" per verb, and distinctness is decided
    /// with a controller in hand. Until now the flame was a cone test with nothing to look at
    /// and the roar was silent, so the judgement could not honestly be made.
    ///
    /// A pure OBSERVER, like DragonAnimation. It reads verb state and produces sight and sound;
    /// no verb depends on it, and deleting it changes no behaviour. That matters because the
    /// verbs are the thing under test -- an effects layer that could alter them would
    /// contaminate the gate it exists to enable.
    ///
    /// Everything here is placeholder and sized from the SAME stage data the verbs use, so what
    /// the player sees is what the code actually tests. A flame cone drawn at a prettier angle
    /// than DragonBreath uses would make the gate a lie.
    /// </summary>
    public sealed class DragonVerbEffects : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;

        [Header("Sources")]
        [Tooltip("Particle system for the breath cone. Parented to the mouth by the builder.")]
        [SerializeField] private ParticleSystem _flame;

        [Tooltip("Particle system for the roar pulse. Parented to the dragon.")]
        [SerializeField] private ParticleSystem _roarPulse;

        [Tooltip("Particle system for grab, release and ignition puffs.")]
        [SerializeField] private ParticleSystem _puff;

        [SerializeField] private AudioSource _loopSource;
        [SerializeField] private AudioSource _oneShotSource;

        private DragonBreath _breath;
        private DragonRoar _roar;
        private DragonCarry _carry;

        private AudioClip _flameClip;
        private AudioClip _roarClip;
        private AudioClip _thudClip;
        private AudioClip _wingClip;

        private bool _wasBreathing;
        private bool _wasCarrying;
        private bool _roarWasReady = true;

        private void Awake()
        {
            if (_dragon == null)
            {
                _dragon = GetComponentInParent<DragonController>();
            }

            _flameClip = PlaceholderAudio.Flame();
            _roarClip = PlaceholderAudio.Roar();
            _thudClip = PlaceholderAudio.Thud();
            _wingClip = PlaceholderAudio.WingBeat();

            if (_loopSource != null)
            {
                _loopSource.clip = _flameClip;
                _loopSource.loop = true;
                _loopSource.playOnAwake = false;
            }
        }

        private void OnEnable()
        {
            // The wingbeat cue is frame-accurate and comes free from the sourced clips
            // (DragonAnimationEvents). Subscribing is cheaper and better-timed than guessing
            // the beat from the flight state.
            DragonAnimationEvents events = GetComponentInChildren<DragonAnimationEvents>();

            if (events != null)
            {
                events.SoundCue += OnSoundCue;
            }
        }

        private void OnDisable()
        {
            DragonAnimationEvents events = GetComponentInChildren<DragonAnimationEvents>();

            if (events != null)
            {
                events.SoundCue -= OnSoundCue;
            }
        }

        private void OnSoundCue(AnimationEvent e)
        {
            if (_oneShotSource != null && _wingClip != null && e != null && e.stringParameter.Contains("Wing"))
            {
                _oneShotSource.PlayOneShot(_wingClip, 0.35f);
            }
        }

        private void LateUpdate()
        {
            if (_dragon == null || _dragon.Stage == null)
            {
                return;
            }

            // Resolved late: the verbs are added by the sandbox builder, not guaranteed at Awake.
            _breath ??= _dragon.Breath;
            _roar ??= _dragon.Roar;
            _carry ??= _dragon.Carry;

            UpdateFlame();
            UpdateRoar();
            UpdateCarry();
        }

        private void UpdateFlame()
        {
            if (_breath == null || _flame == null)
            {
                return;
            }

            bool breathing = _breath.IsBreathing;

            if (breathing != _wasBreathing)
            {
                if (breathing)
                {
                    // Shaped from the stage's OWN cone, so what is drawn is what is tested.
                    ParticleSystem.MainModule main = _flame.main;
                    main.startLifetime = 0.28f;
                    main.startSpeed = _dragon.Stage.FireRange / 0.28f;

                    ParticleSystem.ShapeModule shape = _flame.shape;
                    shape.shapeType = ParticleSystemShapeType.Cone;
                    shape.angle = _dragon.Stage.FireConeDegrees * 0.5f;
                    shape.radius = 0.05f;

                    _flame.Play();
                    _loopSource?.Play();
                }
                else
                {
                    _flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                    _loopSource?.Stop();
                }

                _wasBreathing = breathing;
            }

            // Ignition puffs, at whatever the cone actually struck this frame.
            if (breathing && _puff != null && _breath.Struck != null)
            {
                foreach (Burnable target in _breath.Struck)
                {
                    if (target != null)
                    {
                        _puff.transform.position = target.transform.position;
                        _puff.Emit(6);
                    }
                }
            }
        }

        private void UpdateRoar()
        {
            if (_roar == null || _roarPulse == null)
            {
                return;
            }

            // A roar is not exposed as an event, so it is inferred from readiness falling --
            // which is exactly the frame TryRoar succeeded.
            bool ready = _roar.IsReady;

            if (_roarWasReady && !ready)
            {
                ParticleSystem.MainModule main = _roarPulse.main;
                float radius = _dragon.Stage.RoarRadius;
                main.startLifetime = 0.9f;
                main.startSpeed = radius / 0.9f;

                _roarPulse.Emit(48);
                _oneShotSource?.PlayOneShot(_roarClip, 0.8f);
            }

            _roarWasReady = ready;
        }

        private void UpdateCarry()
        {
            if (_carry == null || _puff == null)
            {
                return;
            }

            bool carrying = _carry.IsCarrying;

            if (carrying != _wasCarrying)
            {
                _puff.transform.position = _carry.Held != null
                    ? _carry.Held.transform.position
                    : transform.position;

                _puff.Emit(12);
                _oneShotSource?.PlayOneShot(_thudClip, 0.5f);
                _wasCarrying = carrying;
            }
        }

        public void SetTarget(DragonController dragon)
        {
            _dragon = dragon;
        }
    }
}
