using UnityEngine;

namespace Emberglide.World.Verbs
{
    /// <summary>
    /// Placeholder read-out for a <see cref="Burnable"/> (GDD 12.3). Deliberately crude, like
    /// the rest of the Phase 3 effects: it exists so the verb can be JUDGED, not shipped.
    ///
    /// It shows the FUSE, not just the result. <see cref="Burnable"/> needs a continuous second
    /// or more of flame before it lights, and without a visible charge the player holding the
    /// button has no way to tell "I am hitting this and it is working" apart from "I am missing".
    /// On a touchscreen, where the cone is locked to the dragon's forward vector and cannot be
    /// aimed independently, that difference is the entire skill of the verb.
    ///
    /// A pure OBSERVER: it reads the Burnable and drives visuals. Deleting it changes nothing
    /// about whether the brazier lights, or what lighting it triggers.
    /// </summary>
    [RequireComponent(typeof(Burnable))]
    [DisallowMultipleComponent]
    public sealed class BrazierVisual : MonoBehaviour
    {
        [Tooltip("Light that grows as the fuse fills and snaps to full when lit.")]
        [SerializeField] private Light _light;

        [Tooltip("Flame particles. Emission scales with heat; runs continuously once lit.")]
        [SerializeField] private ParticleSystem _flame;

        [Tooltip("Bowl renderer, tinted from cold to hot as the fuse fills.")]
        [SerializeField] private Renderer _bowl;

        [Header("Look")]
        [SerializeField] private Color _coldColor = new Color(0.28f, 0.26f, 0.24f);
        [SerializeField] private Color _hotColor = new Color(1f, 0.42f, 0.12f);
        [SerializeField] private float _litLightRange = 14f;
        [SerializeField] private float _litLightIntensity = 3.2f;
        [SerializeField] private float _litEmissionRate = 55f;

        private Burnable _burnable;
        private MaterialPropertyBlock _block;
        private static readonly int kBaseColor = Shader.PropertyToID("_BaseColor");

        private void Awake()
        {
            _burnable = GetComponent<Burnable>();

            // A property block rather than a material instance. Every brazier shares one
            // material, and touching Renderer.material would silently clone it per object --
            // which on a field of braziers is a draw call each and a leak on scene unload.
            _block = new MaterialPropertyBlock();
        }

        private void LateUpdate()
        {
            if (_burnable == null)
            {
                return;
            }

            // Lit reads as fully hot even though the fuse stops accumulating at 1.
            float heat = _burnable.IsLit ? 1f : _burnable.HeatNormalised;

            if (_bowl != null)
            {
                _bowl.GetPropertyBlock(_block);
                _block.SetColor(kBaseColor, Color.Lerp(_coldColor, _hotColor, heat));
                _bowl.SetPropertyBlock(_block);
            }

            if (_light != null)
            {
                _light.enabled = heat > 0.01f;
                _light.range = _litLightRange * Mathf.Max(0.2f, heat);
                _light.intensity = _litLightIntensity * heat;
            }

            if (_flame == null)
            {
                return;
            }

            ParticleSystem.EmissionModule emission = _flame.emission;
            emission.rateOverTime = _litEmissionRate * heat;

            // Play/Stop rather than leaving it running at rate 0: a stopped system costs no
            // simulation at all, and an unlit brazier is the common case on a populated map.
            if (heat > 0.01f && !_flame.isPlaying)
            {
                _flame.Play();
            }
            else if (heat <= 0.01f && _flame.isPlaying)
            {
                _flame.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            }
        }
    }
}
