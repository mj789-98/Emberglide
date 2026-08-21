using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Dresses the grey-box island with real Kenney Nature Kit models (CC0).
    ///
    /// This replaces the primitive stress props, and it makes the Phase 2 measurement more
    /// honest rather than less: the primitives were 768-triangle spheres on unshared
    /// materials, whereas these are 80–150 triangle models on 23 shared, instancing-enabled
    /// materials — much closer to what the finished island will actually cost.
    ///
    /// Placement is deterministic (fixed seed) so two runs are comparable, and biased by
    /// altitude so the island reads as having regions rather than uniform noise.
    /// </summary>
    public static class IslandDressing
    {
        private const string kRootName = "IslandDressing";
        private const string kModelFolder = "Assets/_Project/Art/Environment/KenneyNatureKit/Models";

        private const int kAttempts = 6000;
        private const float kIslandExtent = 2000f;
        private const int kRandomSeed = 4410;

        // Keeps the launch area clear, matching the grey-box spawn rule.
        private static readonly Vector3 kSpawnPosition = new Vector3(-380f, 210f, -360f);
        private const float kSpawnClearRadius = 120f;

        private static readonly string[] kLowlandTrees =
        {
            "tree_default", "tree_detailed", "tree_oak", "tree_tall", "tree_fat", "tree_thin"
        };

        private static readonly string[] kHighlandTrees =
        {
            "tree_cone", "tree_cone_dark", "tree_pineDefaultA", "tree_pineTallA", "tree_blocks_dark"
        };

        private static readonly string[] kRocks =
        {
            "rock_largeA", "rock_largeB", "rock_largeC", "rock_smallA", "rock_smallB", "stone_largeA"
        };

        [MenuItem("Emberglide/Phase 2/Dress Island With Nature Kit", priority = 51)]
        public static void Dress()
        {
            Clear();
            StressPropsBuilder.RemoveProps();

            var lowland = LoadSet(kLowlandTrees);
            var highland = LoadSet(kHighlandTrees);
            var rocks = LoadSet(kRocks);

            if (lowland.Count == 0 && highland.Count == 0 && rocks.Count == 0)
            {
                Debug.LogError($"No Kenney models resolved under {kModelFolder}. Import the kit first.");
                return;
            }

            var root = new GameObject(kRootName).transform;

            Physics.SyncTransforms();
            Random.State previous = Random.state;
            Random.InitState(kRandomSeed);

            int placed = 0;
            for (int i = 0; i < kAttempts; i++)
            {
                float x = Random.Range(-kIslandExtent * 0.48f, kIslandExtent * 0.48f);
                float z = Random.Range(-kIslandExtent * 0.48f, kIslandExtent * 0.48f);

                if (!Physics.Raycast(new Vector3(x, 900f, z), Vector3.down, out RaycastHit hit, 1400f))
                {
                    continue;
                }

                // Nothing grows in the sea, on cliff faces, or where the player launches.
                if (hit.point.y < 3f || Vector3.Angle(hit.normal, Vector3.up) > 30f)
                {
                    continue;
                }

                if (Vector2.Distance(new Vector2(x, z), new Vector2(kSpawnPosition.x, kSpawnPosition.z))
                    < kSpawnClearRadius)
                {
                    continue;
                }

                GameObject prefab = ChooseFor(hit.point.y, lowland, highland, rocks);
                if (prefab == null)
                {
                    continue;
                }

                Place(root, prefab, hit.point, placed);
                placed++;
            }

            Random.state = previous;

            Debug.Log($"Emberglide: dressed island with {placed} Kenney props " +
                      $"({kAttempts} attempts). Save the scene to keep it.");
        }

        [MenuItem("Emberglide/Phase 2/Clear Island Dressing", priority = 52)]
        public static void Clear()
        {
            GameObject existing = GameObject.Find(kRootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }
        }

        /// <summary>
        /// Altitude decides what grows: broadleaf in the basin, conifers on the ridges, bare
        /// rock up top. Costs nothing and stops the island reading as uniform noise.
        /// </summary>
        private static GameObject ChooseFor(float altitude, List<GameObject> lowland,
            List<GameObject> highland, List<GameObject> rocks)
        {
            float roll = Random.value;

            if (altitude > 260f)
            {
                return roll < 0.75f ? Pick(rocks) : Pick(highland);
            }

            if (altitude > 120f)
            {
                return roll < 0.55f ? Pick(highland) : (roll < 0.8f ? Pick(rocks) : Pick(lowland));
            }

            return roll < 0.7f ? Pick(lowland) : (roll < 0.9f ? Pick(rocks) : Pick(highland));
        }

        private static void Place(Transform parent, GameObject prefab, Vector3 position, int index)
        {
            var instance = (GameObject)PrefabUtility.InstantiatePrefab(prefab, parent);
            instance.name = $"{prefab.name}_{index:0000}";

            // The kit is authored at roughly 1 unit per metre for a human-scale game; the
            // island needs trees a dragon can read from the air.
            float scale = Random.Range(6f, 14f);

            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            instance.transform.localScale = Vector3.one * scale;

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                // Shadows off: 350k triangles of foliage casting realtime shadows is the
                // fastest way to lose the frame budget (GDD 11.3).
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            GameObjectUtility.SetStaticEditorFlags(instance,
                StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic);
        }

        private static List<GameObject> LoadSet(IEnumerable<string> names)
        {
            var list = new List<GameObject>();

            foreach (string name in names)
            {
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>($"{kModelFolder}/{name}.fbx");
                if (asset != null)
                {
                    list.Add(asset);
                }
            }

            return list;
        }

        private static GameObject Pick(List<GameObject> set)
        {
            return set.Count == 0 ? null : set[Random.Range(0, set.Count)];
        }
    }
}
