using Emberglide.Dragon;
using Emberglide.World;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Turns the imported water planes from FLOORS into water (GDD 5.5, 8).
    ///
    /// The kit ships each water surface as a solid MeshCollider on the Water layer, and
    /// DragonMotor probes for ground with a mask of ~0 — so the lake read as a floor the dragon
    /// stood on. Three separate things had to be true for that bug, and this fixes all three:
    /// the collider, the layer, and the mask.
    ///
    /// Colliders are DISABLED rather than deleted. They belong to imported prefab instances, so
    /// deleting them is a prefab override that is easy to lose and hard to notice; disabling is
    /// equally effective, reversible, and visible in the inspector.
    /// </summary>
    public static class WaterBuilder
    {
        private const string kEffectsName = "WaterEffects";

        [MenuItem("Emberglide/World/Build Water", priority = 84)]
        public static void Build()
        {
            var dragon = Object.FindFirstObjectByType<DragonController>();

            if (dragon == null)
            {
                Debug.LogError("[Water] No DragonController in the open scene.");
                return;
            }

            int volumes = 0;
            int disabled = 0;

            foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (go.name != "Water")
                {
                    continue;
                }

                Undo.RegisterFullObjectHierarchyUndo(go, "Build water");

                foreach (MeshCollider collider in go.GetComponentsInChildren<MeshCollider>())
                {
                    if (collider.enabled)
                    {
                        collider.enabled = false;
                        disabled++;
                    }
                }

                var volume = go.GetComponent<WaterVolume>();

                if (volume == null)
                {
                    volume = Undo.AddComponent<WaterVolume>(go);
                }

                volume.Recalculate();
                EditorUtility.SetDirty(volume);
                volumes++;
            }

            int waterLayer = LayerMask.NameToLayer("Water");
            ExcludeWaterFromGroundProbe(dragon, waterLayer);

            BuildEffects(dragon);

            EditorSceneMarkDirty(dragon);

            Debug.Log($"[Water] {volumes} water volume(s); {disabled} solid collider(s) disabled; "
                      + $"DragonMotor ground mask now excludes layer '{LayerMask.LayerToName(waterLayer)}'. "
                      + "The dragon falls through the surface and lands on the lake bed, and "
                      + "DragonWater splashes on the crossing.");
        }

        /// <summary>
        /// Clears the Water bit from the motor's ground mask.
        ///
        /// The mask defaulted to ~0, which is every layer — so even with the collider gone, a
        /// future water collider would immediately be ground again. Fixing the mask is what
        /// makes this stay fixed.
        /// </summary>
        private static void ExcludeWaterFromGroundProbe(DragonController dragon, int waterLayer)
        {
            if (waterLayer < 0)
            {
                Debug.LogWarning("[Water] No layer named 'Water'; ground mask left alone.");
                return;
            }

            var motor = dragon.GetComponent<DragonMotor>();

            if (motor == null)
            {
                return;
            }

            var so = new SerializedObject(motor);
            SerializedProperty mask = so.FindProperty("_groundMask");

            if (mask == null)
            {
                return;
            }

            mask.intValue &= ~(1 << waterLayer);
            so.ApplyModifiedProperties();
        }

        private static void BuildEffects(DragonController dragon)
        {
            Transform root = dragon.transform.Find(kEffectsName);

            if (root == null)
            {
                var holder = new GameObject(kEffectsName);
                Undo.RegisterCreatedObjectUndo(holder, "Water effects root");
                holder.transform.SetParent(dragon.transform, false);
                root = holder.transform;
            }

            // The scene's water shader is Toon/TFF_ToonWater — a SURFACE shader with no particle
            // support, so it cannot be reused on particles: it would ignore the per-particle
            // streams exactly as the Malbers flame material did. What is worth taking from it is
            // its palette, so the spray matches whatever lake it comes off.
            SampleWaterColours(out Color shallow, out Color foam);

            Material dropMat = PlaceholderArt.Particle(
                "Placeholder_WaterDrop", PlaceholderArt.Droplet(), PlaceholderArt.BlendAlpha);
            Material rippleMat = PlaceholderArt.Particle(
                "Placeholder_WaterRipple", PlaceholderArt.Ring(), PlaceholderArt.BlendAlpha);

            ParticleSystem splash = MakeSplash(root, dropMat, shallow, foam);
            ParticleSystem spray = MakeSpray(root, dropMat, foam);
            ParticleSystem ripple = MakeRipple(root, rippleMat, foam);

            AudioSource source = root.GetComponent<AudioSource>() ?? Undo.AddComponent<AudioSource>(root.gameObject);
            source.playOnAwake = false;
            source.spatialBlend = 1f;
            source.minDistance = 6f;
            source.maxDistance = 160f;
            source.rolloffMode = AudioRolloffMode.Linear;

            var water = dragon.GetComponent<DragonWater>() ?? Undo.AddComponent<DragonWater>(dragon.gameObject);

            var so = new SerializedObject(water);
            so.FindProperty("_dragon").objectReferenceValue = dragon;
            so.FindProperty("_splash").objectReferenceValue = splash;
            so.FindProperty("_spray").objectReferenceValue = spray;
            so.FindProperty("_ripple").objectReferenceValue = ripple;
            so.FindProperty("_source").objectReferenceValue = source;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        /// <summary>
        /// The colours the scene's own water is painted with, so the spray belongs to the lake
        /// it came off. Falls back to a plausible blue-white if no water is found.
        /// </summary>
        private static void SampleWaterColours(out Color shallow, out Color foam)
        {
            shallow = new Color(0.55f, 0.8f, 0.92f);
            foam = Color.white;

            foreach (GameObject go in Object.FindObjectsByType<GameObject>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (go.name != "Water")
                {
                    continue;
                }

                foreach (Renderer r in go.GetComponentsInChildren<Renderer>())
                {
                    Material m = r.sharedMaterial;

                    if (m == null)
                    {
                        continue;
                    }

                    if (m.HasProperty("_ShallowColor"))
                    {
                        // Lifted toward white: the material colour is what the water looks like
                        // in bulk, and airborne droplets are far paler than the body they left.
                        shallow = Color.Lerp(m.GetColor("_ShallowColor"), Color.white, 0.55f);
                    }

                    if (m.HasProperty("_FoamColor"))
                    {
                        foam = Color.Lerp(m.GetColor("_FoamColor"), Color.white, 0.5f);
                    }

                    return;
                }
            }
        }

        /// <summary>Upward burst of droplets, thrown against gravity so they arc and fall back.</summary>
        private static ParticleSystem MakeSplash(Transform parent, Material material, Color shallow, Color foam)
        {
            ParticleSystem ps = MakeSystem(parent, "Splash", material);

            ParticleSystem.MainModule main = ps.main;
            main.startColor = new ParticleSystem.MinMaxGradient(
                new Color(foam.r, foam.g, foam.b, 0.95f),
                new Color(shallow.r, shallow.g, shallow.b, 0.85f));

            // SMALL AND MANY, not big and few. A 0.85 m billboard is a cloud whatever texture
            // is on it — real spray is a lot of small bright specks.
            main.startSize = new ParticleSystem.MinMaxCurve(0.08f, 0.32f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 15f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.95f);
            main.gravityModifier = 1.8f;   // arcs and falls back, rather than drifting off
            main.maxParticles = 320;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;   // burst only, driven by DragonWater

            // A shallow upward cone, not a sphere. Water displaced by an impact goes up and out,
            // and a sphere sends a quarter of the droplets down through the lake bed.
            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 55f;
            shape.radius = 0.6f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 1f), new Keyframe(1f, 0.35f)));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(Color.white, 0f),
                    new GradientColorKey(new Color(0.78f, 0.9f, 1f), 1f)
                },
                new[]
                {
                    new GradientAlphaKey(0.95f, 0f), new GradientAlphaKey(0.8f, 0.5f),
                    new GradientAlphaKey(0f, 1f)
                });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            // ROUND. Stretch was here to keep droplets from reading as puffs, but it stretches
            // the TEXTURE too: the droplet's wide core became a long bar with soft ends, which
            // is a second reason these looked rectangular. The tight core and the small start
            // size now do that job, so the billboard can stay round.
            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            return ps;
        }

        /// <summary>
        /// A ring spreading flat across the surface at the impact point.
        ///
        /// This is the cue that actually reads as water. Droplets in the air could be dust or
        /// smoke; a ring expanding across a plane could not be anything else. HorizontalBillboard
        /// so it lies ON the surface — a camera-facing billboard would stand it up like a hoop.
        /// </summary>
        private static ParticleSystem MakeRipple(Transform parent, Material material, Color foam)
        {
            ParticleSystem ps = MakeSystem(parent, "Ripple", material);

            ParticleSystem.MainModule main = ps.main;
            main.startColor = new Color(foam.r, foam.g, foam.b, 0.85f);
            main.startSpeed = 0f;
            main.startLifetime = 1.3f;
            main.startSize = 10f;   // DragonWater scales this per impact
            main.maxParticles = 8;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.enabled = false;

            // Fast out, then easing — the way a real ring loses speed as it widens.
            ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(
                new Keyframe(0f, 0.05f, 4f, 4f), new Keyframe(0.5f, 0.72f), new Keyframe(1f, 1f)));

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[]
                {
                    new GradientAlphaKey(0f, 0f), new GradientAlphaKey(0.9f, 0.12f),
                    new GradientAlphaKey(0f, 1f)
                });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.HorizontalBillboard;

            return ps;
        }

        /// <summary>Low, fast spray for a surface skim. Flatter and shorter-lived than a splash.</summary>
        private static ParticleSystem MakeSpray(Transform parent, Material material, Color foam)
        {
            ParticleSystem ps = MakeSystem(parent, "Spray", material);

            ParticleSystem.MainModule main = ps.main;
            main.startColor = new Color(foam.r, foam.g, foam.b, 0.7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.06f, 0.22f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 6f);
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, 0.6f);
            main.gravityModifier = 1.1f;
            main.maxParticles = 150;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 0f;

            ParticleSystem.ShapeModule shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 70f;   // wider and flatter than the splash: a wake, not a column
            shape.radius = 1.2f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(0.7f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;

            return ps;
        }

        private static ParticleSystem MakeSystem(Transform parent, string name, Material material)
        {
            Transform existing = parent.Find(name);

            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing.gameObject);
            }

            var go = new GameObject(name);
            Undo.RegisterCreatedObjectUndo(go, "Water effect");
            go.transform.SetParent(parent, false);

            var ps = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = ps.main;
            main.playOnAwake = false;

            // World space: droplets are thrown off and left behind, they do not ride the dragon.
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = material;

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            return ps;
        }

        private static void EditorSceneMarkDirty(DragonController dragon)
        {
            EditorUtility.SetDirty(dragon.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dragon.gameObject.scene);
        }
    }
}
