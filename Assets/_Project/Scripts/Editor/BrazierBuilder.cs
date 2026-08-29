using Emberglide.Dragon;
using Emberglide.World.Verbs;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Seeds a line of placeholder braziers into the open scene so the fire verb has something
    /// to do (GDD 5.2, 12.3).
    ///
    /// This exists because the verbs were never broken -- Lake_Playtest simply contains zero
    /// Burnable, Carryable or RoarReceiver objects. It is the Toon Fantasy demo scene with our
    /// dragon dropped into it, so fire burned fuel against an empty world and read as a dead
    /// button.
    ///
    /// Crude on purpose, like <see cref="VerbEffectsBuilder"/>: primitives and flat colours,
    /// which is the honest signal that Phase 7 still owns the real art.
    /// </summary>
    public static class BrazierBuilder
    {
        private const string kRootName = "Braziers";

        private const int kCount = 6;

        /// <summary>
        /// Spacing along the run. Hatchling FireRange is 8 m, so braziers have to be passed one
        /// at a time rather than swept in a single breath; at 34 m/s a 30 m gap is just under a
        /// second between targets, which is enough to line the next one up.
        /// </summary>
        private const float kSpacing = 30f;

        private const float kFirstOffset = 40f;

        [MenuItem("Emberglide/Phase 3/Seed Braziers", priority = 83)]
        public static void Build()
        {
            var dragon = Object.FindFirstObjectByType<DragonController>();

            if (dragon == null)
            {
                Debug.LogError("[Braziers] No DragonController in the open scene.");
                return;
            }

            GameObject existing = GameObject.Find(kRootName);

            if (existing != null)
            {
                Undo.DestroyObjectImmediate(existing);
            }

            var root = new GameObject(kRootName);
            Undo.RegisterCreatedObjectUndo(root, "Seed braziers");

            Material bowlMat = PlaceholderArt.Lit("Placeholder_Brazier", new Color(0.28f, 0.26f, 0.24f));
            Material flameMat = PlaceholderArt.ParticleAdditive("Placeholder_ParticleDot", PlaceholderArt.SoftDot());

            // Laid out along the dragon's heading, flattened. Using the raw forward would rake
            // the line up into the sky whenever the dragon happens to be pitched.
            Vector3 heading = Vector3.ProjectOnPlane(dragon.transform.forward, Vector3.up);
            heading = heading.sqrMagnitude < 0.01f ? Vector3.forward : heading.normalized;
            Vector3 side = Vector3.Cross(Vector3.up, heading);

            int placed = 0;

            for (int i = 0; i < kCount; i++)
            {
                // Alternating offset rather than a straight line: a single file rewards holding
                // one heading, which is not what the verb is meant to test.
                float lateral = (i % 2 == 0 ? 1f : -1f) * 12f;
                Vector3 flat = dragon.transform.position
                               + (heading * (kFirstOffset + (i * kSpacing)))
                               + (side * lateral);

                if (!TryGround(flat, out Vector3 ground))
                {
                    continue;
                }

                MakeBrazier(root.transform, i, ground, bowlMat, flameMat);
                placed++;
            }

            EditorUtility.SetDirty(root);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dragon.gameObject.scene);

            Debug.Log($"[Braziers] Placed {placed} of {kCount} along the dragon's heading, "
                      + $"{kFirstOffset} m out at {kSpacing} m spacing. Hold FIRE within "
                      + "8 m (Hatchling FireRange) for ~1.2 s to light one; the bowl heats and "
                      + "the light grows as the fuse fills.");
        }

        /// <summary>Drops a point onto whatever is under it, preferring the terrain surface.</summary>
        private static bool TryGround(Vector3 flat, out Vector3 ground)
        {
            ground = flat;

            Terrain terrain = Terrain.activeTerrain;

            if (terrain != null)
            {
                // SampleHeight rather than a raycast: terrain colliders are the one thing here
                // guaranteed to exist, and this ignores the kit's foliage, which a downward ray
                // would happily land a brazier on top of.
                float y = terrain.SampleHeight(flat) + terrain.GetPosition().y;
                ground = new Vector3(flat.x, y, flat.z);
                return true;
            }

            if (Physics.Raycast(flat + (Vector3.up * 500f), Vector3.down, out RaycastHit hit, 2000f,
                                ~0, QueryTriggerInteraction.Ignore))
            {
                ground = hit.point;
                return true;
            }

            return false;
        }

        private static void MakeBrazier(Transform parent, int index, Vector3 ground,
                                        Material bowlMat, Material flameMat)
        {
            // The Burnable sits at BOWL HEIGHT, not on the ground. DragonBreath measures both
            // the cone angle and line of sight to burnable.transform.position, so a pivot at
            // the dragon's feet would read as aimed below every pass.
            var go = new GameObject($"Brazier_{index:00}");
            Undo.RegisterCreatedObjectUndo(go, "Brazier");
            go.transform.SetParent(parent, false);
            go.transform.position = ground + (Vector3.up * 1.6f);

            GameObject post = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            post.name = "Post";
            post.transform.SetParent(go.transform, false);
            post.transform.localPosition = new Vector3(0f, -0.8f, 0f);
            post.transform.localScale = new Vector3(0.45f, 0.8f, 0.45f);
            post.GetComponent<Renderer>().sharedMaterial = bowlMat;

            GameObject bowl = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            bowl.name = "Bowl";
            bowl.transform.SetParent(go.transform, false);
            bowl.transform.localScale = new Vector3(1.5f, 0.28f, 1.5f);
            Renderer bowlRenderer = bowl.GetComponent<Renderer>();
            bowlRenderer.sharedMaterial = bowlMat;

            var lightGo = new GameObject("Glow");
            lightGo.transform.SetParent(go.transform, false);
            lightGo.transform.localPosition = new Vector3(0f, 0.6f, 0f);
            Light light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(1f, 0.55f, 0.2f);
            light.shadows = LightShadows.None;   // GDD 11.3 allows one shadowed light, and it is the sun
            light.enabled = false;

            ParticleSystem flame = MakeFlame(go.transform, flameMat);

            var burnable = go.AddComponent<Burnable>();
            var so = new SerializedObject(burnable);
            so.FindProperty("_targetRadius").floatValue = 1.6f;
            so.FindProperty("_relightable").boolValue = true;
            so.ApplyModifiedPropertiesWithoutUndo();

            var visual = go.AddComponent<BrazierVisual>();
            var vso = new SerializedObject(visual);
            vso.FindProperty("_light").objectReferenceValue = light;
            vso.FindProperty("_flame").objectReferenceValue = flame;
            vso.FindProperty("_bowl").objectReferenceValue = bowlRenderer;
            vso.ApplyModifiedPropertiesWithoutUndo();
        }

        private static ParticleSystem MakeFlame(Transform parent, Material flameMat)
        {
            var go = new GameObject("Flame");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0.3f, 0f);

            var system = go.AddComponent<ParticleSystem>();

            ParticleSystem.MainModule main = system.main;
            main.startLifetime = 0.9f;
            main.startSpeed = 2.2f;
            main.startSize = 0.9f;
            main.startColor = new Color(1f, 0.5f, 0.15f, 0.8f);
            main.maxParticles = 60;
            main.playOnAwake = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = system.emission;
            emission.rateOverTime = 0f;   // BrazierVisual drives this from the fuse

            ParticleSystem.ShapeModule shape = system.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 12f;
            shape.radius = 0.5f;
            shape.rotation = new Vector3(-90f, 0f, 0f);   // cone points up, not down the world Z

            ParticleSystem.SizeOverLifetimeModule size = system.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            ParticleSystem.ColorOverLifetimeModule fade = system.colorOverLifetime;
            fade.enabled = true;
            var grad = new Gradient();
            grad.SetKeys(
                new[]
                {
                    new GradientColorKey(new Color(1f, 0.85f, 0.4f), 0f),
                    new GradientColorKey(new Color(0.9f, 0.25f, 0.05f), 1f)
                },
                new[] { new GradientAlphaKey(0.9f, 0f), new GradientAlphaKey(0f, 1f) });
            fade.color = new ParticleSystem.MinMaxGradient(grad);

            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = flameMat;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            return system;
        }

    }
}
