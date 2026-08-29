using UnityEngine;
using UnityEngine.Rendering;

namespace Emberglide.Dragon
{
    /// <summary>
    /// Wind streaks that rush past the camera as the dragon gets fast (GDD 11.3, 5.6).
    ///
    /// Lives on the RENDERING camera, not on the camera rig. Lake_Playtest has a "DragonCamera"
    /// object that carries the rig scripts and no Camera component at all; the actual Camera is
    /// "Main Camera". Attaching to the rig would build the streaks around an object that never
    /// draws anything. RequireComponent(Camera) is what enforces that.
    ///
    /// A pure OBSERVER, like DragonAnimation and DragonVerbEffects. It reads speed and draws;
    /// it never touches the Rigidbody, never reads input, and deleting it changes no behaviour.
    /// That matters because speed is a thing the flight model owns -- an effect that could nudge
    /// it would make the feel impossible to tune.
    ///
    /// PARTICLES, NOT POST-PROCESSING. A radial blur is the obvious way to sell speed and it is
    /// ruled out: GDD 11.3 allows "colour grading + a cheap bloom" and nothing else, because
    /// every extra full-screen pass is bandwidth the Android target does not have. Stretched
    /// billboards cost a few hundred transparent quads and no passes at all.
    ///
    /// The streaks are emitted from a RING, not a disc, so they stay in the periphery. Filling
    /// the middle of the screen would put them over the dragon, which is the one thing the
    /// player needs to keep track of while moving quickly.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    public sealed class DragonSpeedLines : MonoBehaviour
    {
        [SerializeField] private DragonController _dragon;

        [Header("Speed window")]
        [Tooltip("Speed ratio at which streaks begin. Defaults to the same threshold the flight "
                 + "model already uses for 'this dragon has energy', so the effect appears exactly "
                 + "when the game considers you fast.")]
        [SerializeField] private float _startRatio = DragonFlightConstants.SoarEntrySpeedRatio;

        [Tooltip("Speed ratio at which the effect is at full strength.")]
        [SerializeField] private float _fullRatio = 2.2f;

        [Header("Look")]
        [SerializeField] private int _maxRate = 320;

        // The ring has to straddle the FRAME EDGE, not sit inside it. At 5 m over 26 m ahead
        // the streaks only reached 11 degrees off-axis against a 31 degree half-FOV, so they
        // bunched around the middle of the screen with the dragon. 9-19 m spans 19-36 degrees,
        // which puts the band across the edge where peripheral motion belongs.
        [Tooltip("Inner radius of the emission ring, in metres. Keeps streaks off the dragon.")]
        [SerializeField] private float _innerRadius = 9f;

        [SerializeField] private float _ringThickness = 10f;

        [Tooltip("How far ahead of the camera streaks spawn before rushing back past it.")]
        [SerializeField] private float _spawnAhead = 26f;

        [Tooltip("Streak travel speed, added on top of the camera's own motion.")]
        [SerializeField] private float _streakSpeed = 55f;

        [Tooltip("Seconds to ease the effect in and out, so gusts do not pop.")]
        [SerializeField] private float _smoothing = 6f;

        [Tooltip("How quickly the streaks re-centre on the dragon. Low values lag behind on hard "
                 + "turns, which reads as the wind taking a moment to catch up.")]
        [SerializeField] private float _aimSmoothing = 12f;

        [Header("Diagnostics")]
        [Tooltip("Log what the effect is actually doing, once a second. The effect is invisible "
                 + "when it is off, which makes 'it ran and stayed quiet' and 'it never ran' look "
                 + "identical from the game view.")]
        [SerializeField] private bool _logDiagnostics = true;

        private ParticleSystem _system;
        private ParticleSystem.EmissionModule _emission;
        private ParticleSystem.MainModule _main;
        private Renderer _dragonRenderer;
        private float _strength;
        private float _nextLogTime;

        private void Reset()
        {
            _dragon = FindAnyObjectByType<DragonController>();
        }

        private void Awake()
        {
            if (_dragon == null)
            {
                _dragon = FindAnyObjectByType<DragonController>();
            }

            if (_dragon != null)
            {
                _dragonRenderer = _dragon.GetComponentInChildren<SkinnedMeshRenderer>();

                if (_dragonRenderer == null)
                {
                    _dragonRenderer = _dragon.GetComponentInChildren<Renderer>();
                }
            }

            Build();

            Material mat = _system == null
                ? null
                : _system.GetComponent<ParticleSystemRenderer>().sharedMaterial;

            // Logged unconditionally, not behind the diagnostics flag. This one line separates
            // "the effect ran and stayed quiet" from "the component was never in the scene",
            // which is exactly the ambiguity that made the last attempt impossible to diagnose.
            Debug.Log($"[SpeedLines] Awake on '{name}'. "
                      + $"dragon={(_dragon == null ? "NOT FOUND" : _dragon.name)}, "
                      + $"system={(_system == null ? "NULL" : _system.name)}, "
                      + $"shader={(mat == null || mat.shader == null ? "NULL" : mat.shader.name)}, "
                      + $"window={_startRatio:0.00}-{_fullRatio:0.00}x, maxRate={_maxRate}, "
                      + $"ring={_innerRadius:0.0}-{_innerRadius + _ringThickness:0.0}m @ {_spawnAhead:0.0}m",
                      this);
        }

        private void Build()
        {
            Transform existing = transform.Find("SpeedLines");

            if (existing != null)
            {
                _system = existing.GetComponent<ParticleSystem>();
            }

            if (_system == null)
            {
                var go = new GameObject("SpeedLines");
                go.transform.SetParent(transform, false);
                _system = go.AddComponent<ParticleSystem>();
            }

            _main = _system.main;
            // Expire ~4 m short of the camera rather than sweeping through it. A stretched
            // billboard passing the near plane subtends a huge angle and reads as a white wedge
            // across the screen, which is what the first pass looked like.
            _main.startLifetime = Mathf.Max(0.05f, (_spawnAhead - 4f) / Mathf.Max(1f, _streakSpeed));
            _main.startSpeed = -_streakSpeed;   // negative: toward the camera, then past it
            _main.startSize = 0.10f;   // this is the streak WIDTH; 0.35 gave white planks
            _main.startColor = new Color(1f, 1f, 1f, 0.7f);
            _main.maxParticles = 400;
            _main.playOnAwake = true;

            // LOCAL space, so the ring stays locked to the camera as it swings around the
            // dragon. In world space the streaks would be left behind the moment the player
            // turned, which reads as the world sliding rather than as wind.
            _main.simulationSpace = ParticleSystemSimulationSpace.Local;

            _emission = _system.emission;
            _emission.rateOverTime = 0f;

            // A ring ahead of the camera. Emitting from a full disc would draw streaks straight
            // across the dragon.
            ParticleSystem.ShapeModule shape = _system.shape;
            shape.shapeType = ParticleSystemShapeType.Donut;
            shape.radius = _innerRadius + _ringThickness * 0.5f;
            shape.donutRadius = _ringThickness * 0.5f;
            shape.position = new Vector3(0f, 0f, _spawnAhead);

            // NO rotation. Unity's Donut already lies in the XY plane with its hole down +Z, so
            // it encircles the camera's forward axis as-is. Rotating it -90 on X tipped it flat,
            // and every streak came out of the top of the frame.
            shape.rotation = Vector3.zero;

            ParticleSystem.ColorOverLifetimeModule fade = _system.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f),
                        new GradientAlphaKey(1f, 0.7f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = _system.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.14f;     // length follows actual speed
            renderer.lengthScale = 0.8f;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.alignment = ParticleSystemRenderSpace.View;

            // Assigned UNCONDITIONALLY. Guarding on "sharedMaterial == null" is a trap: a
            // ParticleSystem created through the Editor comes with Unity's Default-ParticleSystem
            // material already attached, which is a BUILT-IN pipeline shader. It is not null, so
            // the guard skips, and the streaks then render magenta or not at all under URP --
            // the same trap the imported dragon and water materials fell into.
            if (renderer.sharedMaterial == null || renderer.sharedMaterial.name != "SpeedLine")
            {
                renderer.sharedMaterial = BuildMaterial();
            }
        }

        /// <summary>
        /// Additive unlit streak material.
        ///
        /// The blend state is written out by hand. Setting _Surface and _Blend alone does NOT
        /// make a URP material transparent -- those two floats are inputs to the material
        /// inspector, and it is the inspector that then writes _SrcBlend/_DstBlend/_ZWrite and
        /// the surface keyword. Nothing runs that inspector on a material built in code, so a
        /// material configured only through _Surface stays fully OPAQUE, and the streaks draw
        /// as solid white bars with depth write still on.
        /// </summary>
        private static Material BuildMaterial()
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");

            if (shader == null)
            {
                Debug.LogError("[SpeedLines] URP particle shader not found; streaks will not render.");
                return null;
            }

            var mat = new Material(shader) { name = "SpeedLine" };

            mat.SetFloat("_Surface", 1f);                       // transparent
            mat.SetFloat("_Blend", 1f);                         // additive
            mat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)BlendMode.One);
            mat.SetFloat("_ZWrite", 0f);
            mat.SetFloat("_AlphaClip", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.DisableKeyword("_ALPHATEST_ON");
            mat.DisableKeyword("_ALPHAPREMULTIPLY_ON");
            mat.SetShaderPassEnabled("ShadowCaster", false);
            mat.renderQueue = (int)RenderQueue.Transparent;

            mat.SetColor("_BaseColor", Color.white);
            mat.SetTexture("_BaseMap", BuildStreakTexture());

            return mat;
        }

        /// <summary>
        /// A soft streak: bright down the middle, fading to nothing at both ends and both edges.
        /// An untextured quad has hard corners, and under additive blending a hard-cornered white
        /// rectangle reads as a solid plank rather than as moving air.
        /// </summary>
        private static Texture2D BuildStreakTexture()
        {
            const int width = 64;
            const int height = 8;

            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false)
            {
                name = "SpeedLineStreak",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
                hideFlags = HideFlags.HideAndDontSave
            };

            var pixels = new Color32[width * height];

            for (int y = 0; y < height; y++)
            {
                // Distance from the centre line: 0 in the middle, 1 at the edge.
                float dy = Mathf.Abs((y + 0.5f) / height * 2f - 1f);
                float across = 1f - dy * dy;

                for (int x = 0; x < width; x++)
                {
                    float dx = Mathf.Abs((x + 0.5f) / width * 2f - 1f);
                    float along = Mathf.SmoothStep(1f, 0f, dx);
                    byte a = (byte)Mathf.RoundToInt(Mathf.Clamp01(along * across) * 255f);
                    pixels[y * width + x] = new Color32(255, 255, 255, a);
                }
            }

            tex.SetPixels32(pixels);
            tex.Apply(false, false);

            return tex;
        }

        /// <summary>
        /// Points the emission ring at the DRAGON rather than down the camera's forward axis.
        ///
        /// The ring is built around local +Z, so left alone it converges on the exact centre of
        /// the screen. The camera rig deliberately does not frame the dragon there -- it sits
        /// high in frame so the player can see the ground ahead -- which put the vanishing point
        /// below the dragon and made the streaks look like they belonged to something else.
        ///
        /// Re-aiming the child transform rotates the shape and the particle velocities together,
        /// so nothing else in the setup has to know about it. Slerped rather than snapped: the
        /// dragon's screen position wobbles slightly every frame, and a hard-locked vanishing
        /// point transmits that wobble to every streak at once.
        /// </summary>
        private void AimAtDragon()
        {
            Vector3 focus = _dragonRenderer != null
                ? _dragonRenderer.bounds.center
                : _dragon.transform.position;

            Vector3 toDragon = focus - transform.position;

            if (toDragon.sqrMagnitude < 0.01f)
            {
                return;
            }

            Transform ring = _system.transform;
            var wanted = Quaternion.LookRotation(toDragon.normalized, transform.up);

            ring.rotation = Quaternion.Slerp(
                ring.rotation, wanted, 1f - Mathf.Exp(-_aimSmoothing * Time.deltaTime));
        }

        private void LateUpdate()
        {
            if (_dragon == null || _dragon.Motor == null || _system == null)
            {
                if (_logDiagnostics && Time.unscaledTime >= _nextLogTime)
                {
                    _nextLogTime = Time.unscaledTime + 1f;
                    Debug.LogWarning($"[SpeedLines] idle: dragon={(_dragon == null ? "null" : "ok")}, "
                                     + $"motor={(_dragon == null || _dragon.Motor == null ? "null" : "ok")}, "
                                     + $"system={(_system == null ? "null" : "ok")}", this);
                }

                return;
            }

            AimAtDragon();

            float ratio = _dragon.Motor.SpeedRatio;
            float target = Mathf.Clamp01(Mathf.InverseLerp(_startRatio, _fullRatio, ratio));

            // Grounded or tumbling, kill it outright: streaks while skidding along the floor
            // read as a bug, not as speed.
            bool suppressed = _dragon.CurrentState == DragonStateId.Ground ||
                              _dragon.CurrentState == DragonStateId.Perched ||
                              _dragon.Motor.IsTumbling;

            if (suppressed)
            {
                target = 0f;
            }

            _strength = Mathf.Lerp(_strength, target, 1f - Mathf.Exp(-_smoothing * Time.deltaTime));

            _emission.rateOverTime = _maxRate * _strength;

            Color c = _main.startColor.color;
            c.a = 0.7f * _strength;
            _main.startColor = c;

            if (_logDiagnostics && Time.unscaledTime >= _nextLogTime)
            {
                _nextLogTime = Time.unscaledTime + 1f;
                Debug.Log($"[SpeedLines] ratio={ratio:0.00}x state={_dragon.CurrentState} "
                          + $"suppressed={suppressed} target={target:0.00} strength={_strength:0.00} "
                          + $"aimOff={Vector3.Angle(transform.forward, _system.transform.forward):0.0}deg "
                          + $"rate={_maxRate * _strength:0}/s alive={_system.particleCount} "
                          + $"emitting={_system.isEmitting} playing={_system.isPlaying}", this);
            }
        }
    }
}
