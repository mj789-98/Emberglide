using Emberglide.Dragon;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Builds the placeholder VFX and audio for the verbs (GDD 12.3).
    ///
    /// Deliberately crude. These exist so the Phase 3 gate can be JUDGED, not so it can be
    /// shipped -- Phase 7 owns real VFX and audio. Unlit billboard particles and synthesised
    /// sound read as obviously temporary, which is the honest signal to give.
    /// </summary>
    public static class VerbEffectsBuilder
    {
        private const string kEffectsName = "VerbEffects";

        [MenuItem("Emberglide/Phase 3/Build Verb Effects", priority = 82)]
        public static void Build()
        {
            var dragon = Object.FindFirstObjectByType<DragonController>();
            if (dragon == null)
            {
                Debug.LogError("No DragonController in the open scene. Open Island_2km.");
                return;
            }

            Undo.RegisterFullObjectHierarchyUndo(dragon.gameObject, "Build verb effects");

            Transform root = dragon.transform.Find(kEffectsName);
            if (root == null)
            {
                var holder = new GameObject(kEffectsName);
                Undo.RegisterCreatedObjectUndo(holder, "Verb effects root");
                holder.transform.SetParent(dragon.transform, false);
                root = holder.transform;
            }

            // The flame rides the head bone, so the cone leaves the mouth rather than the
            // dragon's pivot. Falls back to the root if the rig is not attached yet.
            Transform mouth = FindBone(dragon.transform, "Head") ?? dragon.transform;

            // Sweep the WHOLE dragon for old effect objects before rebuilding. MakeSystem only
            // looks under the VerbEffects root, but the flame is reparented to the head bone
            // straight after it is made -- so every rebuild left the previous flame in place and
            // added another. Four had accumulated, one of them still on the pre-fix opaque
            // material, which is its own reason the fire looked wrong.
            PurgeStale(dragon.transform, "Flame", "RoarPulse", "RoarRing", "Puff");

            Material dotMat = PlaceholderArt.ParticleAdditive("Placeholder_ParticleDot", PlaceholderArt.SoftDot());
            Material ringMat = PlaceholderArt.ParticleAdditive("Placeholder_ParticleRing", PlaceholderArt.Ring());

            // PREFER THE PACK'S OWN BREATH. The dragon model ships a layered plasma effect on a
            // dedicated "Fire Point" bone, already on additive materials, that nothing was
            // driving -- its emission rate is 0, so it has been sitting invisible on the rig
            // this whole time. Authored art beats anything this builder can assemble out of
            // primitives, and the placeholder is only worth building when it is absent.
            ParticleSystem flame = FindAuthoredBreath(dragon.transform);
            bool authored = flame != null;

            if (authored)
            {
                // The pack leaves emission at 0 and expects an external driver. Set it here
                // rather than in DragonVerbEffects: the rate is authoring, not per-frame state,
                // and this way it is visible on the object in the inspector.
                foreach (ParticleSystem layer in flame.GetComponentsInChildren<ParticleSystem>(true))
                {
                    ParticleSystem.EmissionModule layerEmission = layer.emission;

                    if (layerEmission.rateOverTime.constant <= 0f)
                    {
                        layerEmission.rateOverTime = 90f;
                    }

                    ParticleSystem.MainModule layerMain = layer.main;
                    layerMain.playOnAwake = false;

                    FixParticleShader(layer);
                }

                flame.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            }
            else
            {
                flame = MakeFlame(root, dotMat);
                flame.transform.SetParent(mouth, false);
                flame.transform.localPosition = Vector3.zero;
            }

            ParticleSystem roar = MakeRoarMotes(root, dotMat);
            ParticleSystem roarRing = MakeRoarRing(root, ringMat);
            ParticleSystem puff = MakePuff(root, dotMat);

            AudioSource loop = MakeAudio(root.gameObject, "loop", true);
            AudioSource oneShot = MakeAudio(root.gameObject, "oneShot", false);

            var effects = dragon.GetComponent<DragonVerbEffects>();
            if (effects == null)
            {
                effects = Undo.AddComponent<DragonVerbEffects>(dragon.gameObject);
            }

            var so = new SerializedObject(effects);
            so.FindProperty("_dragon").objectReferenceValue = dragon;
            so.FindProperty("_flame").objectReferenceValue = flame;
            so.FindProperty("_roarPulse").objectReferenceValue = roar;
            so.FindProperty("_roarRing").objectReferenceValue = roarRing;
            so.FindProperty("_puff").objectReferenceValue = puff;
            so.FindProperty("_loopSource").objectReferenceValue = loop;
            so.FindProperty("_oneShotSource").objectReferenceValue = oneShot;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(dragon.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dragon.gameObject.scene);

            Debug.Log($"Emberglide: verb effects built. Flame = {(authored ? $"the model's own '{flame.name}' on '{flame.transform.parent.name}'" : $"placeholder on '{mouth.name}'")}; "
                      + $"roar pulse, shockwave ring and puff on {kEffectsName}. Audio is synthesised at "
                      + "runtime (PlaceholderAudio) -- no assets, no download weight, and unmistakably temporary.");
        }

        /// <summary>
        /// Moves a layer off a non-particle shader if it is on one.
        ///
        /// Malbers ships its flame on plain "URP/Unlit", which has no particle support: it
        /// cannot read the UV stream the ParticleSystem writes for texture-sheet animation, so
        /// each billboard samples the entire 10x5 sprite sheet at once. That is what reads as
        /// square particles — the quad really is showing all fifty frames.
        ///
        /// Left alone when the material is already on a particle shader, so a pack that got
        /// this right keeps its own material untouched.
        /// </summary>
        private static void FixParticleShader(ParticleSystem layer)
        {
            var renderer = layer.GetComponent<ParticleSystemRenderer>();
            Material source = renderer.sharedMaterial;

            if (source == null || source.shader == null
                || source.shader.name.IndexOf("Particles", System.StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return;
            }

            Material fixedMat = PlaceholderArt.ParticleCopy(source, $"Emberglide_{source.name.Replace(' ', '_')}");

            if (fixedMat != null)
            {
                renderer.sharedMaterial = fixedMat;
                Debug.Log($"[VerbEffects] '{layer.name}' was on '{source.shader.name}', which cannot do "
                          + $"texture-sheet animation. Swapped to a particle-shader copy: {fixedMat.name}.", layer);
            }
        }

        /// <summary>
        /// The dragon model's own breath effect, if it shipped with one. Matched on name rather
        /// than on the "Fire Point" bone so a differently-rigged model still resolves, and the
        /// ROOT of the layered system is returned — playing it plays its children.
        /// </summary>
        private static ParticleSystem FindAuthoredBreath(Transform root)
        {
            foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                bool named = ps.name.IndexOf("FireBreath", System.StringComparison.OrdinalIgnoreCase) >= 0
                             || ps.name.IndexOf("Breath", System.StringComparison.OrdinalIgnoreCase) >= 0;

                // Only the outermost layer: the soft shell is nested inside the hard core, and
                // returning the child would drive half the effect.
                if (named && ps.transform.parent != null
                          && ps.transform.parent.GetComponent<ParticleSystem>() == null)
                {
                    return ps;
                }
            }

            return null;
        }

        /// <summary>Destroys every descendant particle system whose name matches one we are about to rebuild, wherever it ended up parented.</summary>
        private static void PurgeStale(Transform root, params string[] names)
        {
            foreach (ParticleSystem ps in root.GetComponentsInChildren<ParticleSystem>(true))
            {
                foreach (string name in names)
                {
                    if (ps.gameObject.name == name)
                    {
                        Undo.DestroyObjectImmediate(ps.gameObject);
                        break;
                    }
                }
            }
        }

        private static Transform FindBone(Transform root, string name)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == name)
                {
                    return t;
                }
            }

            return null;
        }

        /// <summary>
        /// Shared skeleton only: additive, shadowless, stopped. Everything that differs between
        /// the verbs is authored by the caller — one generic factory driving all three is what
        /// made fire, roar and puff read as the same flat spray of squares.
        /// </summary>
        private static ParticleSystem MakeSystem(Transform parent, string name, Material material)
        {
            Transform existing = parent.Find(name);

            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing.gameObject);
            }

            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Verb effect");
            go.transform.SetParent(parent, false);

            var ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;

            // World space, so a fast dragon leaves the effect behind rather than dragging it.
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        /// <summary>
        /// The breath cone. Cone angle, lifetime and speed are set at RUNTIME from stage data
        /// by DragonVerbEffects, so what is drawn matches what DragonBreath tests — only the
        /// look is authored here.
        /// </summary>
        private static ParticleSystem MakeFlame(Transform parent, Material material)
        {
            ParticleSystem ps = MakeSystem(parent, "Flame", material);

            ParticleSystem.MainModule main = ps.main;
            main.startColor = Color.white;   // the ramp below carries the colour
            main.startSize = new ParticleSystem.MinMaxCurve(0.25f, 0.55f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.maxParticles = 260;

            // Dense enough to read as a sheet rather than a spray. At the runtime lifetime of
            // 0.28 s this is ~50 alive at once against ~25 before.
            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 180f;

            // Widens down the cone. A constant size draws a uniform stick, which is most of
            // why the first pass did not read as fire.
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.35f), new Keyframe(0.35f, 1f), new Keyframe(1f, 1.6f)));

            // White-hot at the mouth, through yellow and orange, to a dark red tail. Fire is a
            // temperature gradient; one flat colour never looks like one.
            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.95f, 0.75f), 0f),
                    new GradientColorKey(new Color(1f, 0.72f, 0.20f), 0.28f),
                    new GradientColorKey(new Color(0.95f, 0.35f, 0.06f), 0.65f),
                    new GradientColorKey(new Color(0.45f, 0.09f, 0.02f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.15f),
                    new GradientAlphaKey(0.75f, 0.6f), new GradientAlphaKey(0f, 1f)
                });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            // Churn. Without it the billboards are visibly a grid of identical stamps.
            ParticleSystem.RotationOverLifetimeModule spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-3.5f, 3.5f);

            return ps;
        }

        /// <summary>Purple motes riding the roar out. These carry its texture; the ring carries its scale.</summary>
        private static ParticleSystem MakeRoarMotes(Transform parent, Material material)
        {
            ParticleSystem ps = MakeSystem(parent, "RoarPulse", material);

            ParticleSystem.MainModule main = ps.main;
            main.startColor = Color.white;
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 2.4f);
            main.startLifetime = 0.9f;
            main.maxParticles = 120;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;   // burst only, driven by DragonVerbEffects

            // A little randomised direction so the front is ragged instead of a perfect
            // expanding shell of evenly spaced dots.
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 1.2f;
            shape.randomDirectionAmount = 0.25f;

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.4f), new Keyframe(0.3f, 1f), new Keyframe(1f, 0.2f)));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.92f, 0.85f, 1f), 0f),
                    new GradientColorKey(new Color(0.66f, 0.42f, 1f), 0.4f),
                    new GradientColorKey(new Color(0.34f, 0.16f, 0.72f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.85f, 0.12f),
                    new GradientAlphaKey(0.5f, 0.55f), new GradientAlphaKey(0f, 1f)
                });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            return ps;
        }

        /// <summary>
        /// One shockwave ring expanding to the stage roar radius. A single particle and a
        /// single draw, and it is the part that tells the player how far the roar reached.
        /// </summary>
        private static ParticleSystem MakeRoarRing(Transform parent, Material material)
        {
            ParticleSystem ps = MakeSystem(parent, "RoarRing", material);

            ParticleSystem.MainModule main = ps.main;
            main.startColor = new Color(0.72f, 0.5f, 1f, 1f);
            main.startSpeed = 0f;
            main.startLifetime = 0.9f;
            main.maxParticles = 4;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;   // exactly at the dragon, not scattered around it

            // Grows from nothing to the full startSize, which DragonVerbEffects sets to the
            // roar diameter. Eased so the wave leaves fast then settles, like a real front.
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0f, 3f, 3f), new Keyframe(0.55f, 0.82f), new Keyframe(1f, 1f)));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(0.95f, 0.9f, 1f), 0f),
                    new GradientColorKey(new Color(0.6f, 0.36f, 1f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.95f, 0.1f),
                    new GradientAlphaKey(0f, 1f)
                });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            return ps;
        }

        /// <summary>Ignition and grab puffs. Emitted at the struck target, not at the dragon.</summary>
        private static ParticleSystem MakePuff(Transform parent, Material material)
        {
            ParticleSystem ps = MakeSystem(parent, "Puff", material);

            ParticleSystem.MainModule main = ps.main;
            main.startColor = Color.white;
            main.startSize = new ParticleSystem.MinMaxCurve(0.3f, 0.9f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(1.5f, 4f);
            main.startLifetime = 0.55f;
            main.gravityModifier = 0.35f;
            main.maxParticles = 80;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.3f;

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.9f, 0.6f), 0f),
                    new GradientColorKey(new Color(0.7f, 0.6f, 0.45f), 1f)
                },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            return ps;
        }

        private static AudioSource MakeAudio(GameObject host, string tag, bool loop)
        {
            AudioSource[] existing = host.GetComponents<AudioSource>();

            // Two sources on one object: index 0 is the loop, 1 is the one-shot.
            int wanted = loop ? 0 : 1;

            while (host.GetComponents<AudioSource>().Length <= wanted)
            {
                Undo.AddComponent<AudioSource>(host);
            }

            AudioSource source = host.GetComponents<AudioSource>()[wanted];
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = 1f;   // 3D, so a roar has a direction
            source.minDistance = 8f;
            source.maxDistance = 220f;
            source.rolloffMode = AudioRolloffMode.Linear;
            return source;
        }
    }
}
