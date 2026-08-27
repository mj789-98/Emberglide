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

            ParticleSystem flame = MakeSystem(root, "Flame", new Color(1f, 0.55f, 0.15f, 0.85f), 0.35f);
            flame.transform.SetParent(mouth, false);
            flame.transform.localPosition = Vector3.zero;

            ParticleSystem roar = MakeSystem(root, "RoarPulse", new Color(0.75f, 0.6f, 1f, 0.5f), 1.2f);
            ParticleSystem puff = MakeSystem(root, "Puff", new Color(0.9f, 0.85f, 0.7f, 0.7f), 0.4f);

            // The roar is a sphere expanding to the stage radius, not a cone.
            ParticleSystem.ShapeModule roarShape = roar.shape;
            roarShape.shapeType = ParticleSystemShapeType.Sphere;
            roarShape.radius = 0.2f;

            ParticleSystem.ShapeModule puffShape = puff.shape;
            puffShape.shapeType = ParticleSystemShapeType.Sphere;
            puffShape.radius = 0.3f;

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
            so.FindProperty("_puff").objectReferenceValue = puff;
            so.FindProperty("_loopSource").objectReferenceValue = loop;
            so.FindProperty("_oneShotSource").objectReferenceValue = oneShot;
            so.ApplyModifiedPropertiesWithoutUndo();

            EditorUtility.SetDirty(dragon.gameObject);
            UnityEditor.SceneManagement.EditorSceneManager.MarkSceneDirty(dragon.gameObject.scene);

            Debug.Log($"Emberglide: verb effects built. Flame on '{mouth.name}', roar pulse and puff on "
                      + $"{kEffectsName}. Audio is synthesised at runtime (PlaceholderAudio) -- no assets, "
                      + "no download weight, and unmistakably temporary.");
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

        private static ParticleSystem MakeSystem(Transform parent, string name, Color colour, float size)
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
            main.startColor = colour;
            main.startSize = size;
            main.startLifetime = 0.4f;
            main.startSpeed = 6f;
            main.playOnAwake = false;
            main.maxParticles = 220;

            // World space, so a fast dragon leaves the flame behind rather than dragging it.
            main.simulationSpace = ParticleSystemSimulationSpace.World;

            ParticleSystem.EmissionModule emission = ps.emission;
            emission.rateOverTime = 90f;

            ParticleSystem.SizeOverLifetimeModule sizeOverLife = ps.sizeOverLifetime;
            sizeOverLife.enabled = true;
            sizeOverLife.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 1f, 1f, 0f));

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Billboard;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            renderer.receiveShadows = false;

            // URP unlit additive. Built-in particle shaders render magenta under URP, which is
            // the same trap the imported dragon materials fell into.
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if (shader != null)
            {
                var material = new Material(shader) { name = name + "_Placeholder" };
                material.SetFloat("_Surface", 1f);
                material.SetFloat("_Blend", 1f);
                material.SetColor("_BaseColor", colour);
                material.renderQueue = 3000;
                renderer.sharedMaterial = material;
            }

            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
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
