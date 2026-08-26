using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Dresses the island with Polytope Studio nature prefabs, falling back to the Kenney kit.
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
        // Polytope Studio prefabs (Asset Store, already owned) read far better than the
        // Kenney kit at flight distance. Paths are full asset paths because the two sources
        // live in different folders and use different extensions.
        private const string kKenneyFolder = "Assets/_Project/Art/Environment/KenneyNatureKit/Models";
        private const string kPolytopeFolder = "Assets/Polytope Studio/Lowpoly_Environments/Prefabs";

        private const int kAttempts = 6000;
        private const float kIslandExtent = 2000f;
        private const int kRandomSeed = 4410;

        // Keeps the launch area clear, matching the grey-box spawn rule.
        private static readonly Vector3 kSpawnPosition = new Vector3(-380f, 210f, -360f);
        private const float kSpawnClearRadius = 120f;

        private const string kSilverCats = "Assets/Silver_Cats/Hand_Painted_Nature_Kit_LITE/Prefabs";

        // Silver Cats trees carry the vegetation: all 8 prefabs share just two URP materials
        // (Atlas + Bark), so the whole forest batches, and they run 23-865 triangles each.
        // Polytope supplies the rocks, which that kit does not include.
        private static readonly string[] kLowlandTrees =
        {
            kSilverCats + "/Cedar_Tree_03.prefab",
            kSilverCats + "/Larch_Tree.prefab",
            kSilverCats + "/Plantain.prefab",
            kSilverCats + "/Fern.prefab"
        };

        private static readonly string[] kHighlandTrees =
        {
            kSilverCats + "/Pine_Tree.prefab",
            kSilverCats + "/Larch_Tree.prefab",
            kSilverCats + "/Stump.prefab"
        };

        private static readonly string[] kRocks =
        {
            kPolytopeFolder + "/Rocks/PT_Generic_Rock_01.prefab",
            kPolytopeFolder + "/Rocks/PT_Menhir_Rock_02.prefab",
            kPolytopeFolder + "/Rocks/PT_River_Rock_Pile_02.prefab",
            kPolytopeFolder + "/Rocks/PT_Ore_Rock_01.prefab"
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
                Debug.LogError($"No props resolved under {kPolytopeFolder}. Import the pack first.");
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

                // QueryTriggerInteraction.Ignore is not optional here. Thermals and ridge lift
                // are trigger volumes hundreds of metres tall — the caldera thermal tops out at
                // 690 m — and Physics.queriesHitTriggers defaults to true. Without this the
                // raycast "lands" on invisible air and the prop hangs in the sky. The layer mask
                // is a second guard so this cannot regress if the project default changes.
                if (!Physics.Raycast(new Vector3(x, 900f, z), Vector3.down, out RaycastHit hit, 1400f,
                        EmberglideLayers.WorldMask, QueryTriggerInteraction.Ignore))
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

            int floating = CountFloatingProps(root);

            Debug.Log($"Emberglide: dressed island with {placed} props " +
                      $"({kAttempts} attempts), {floating} floating. Save the scene to keep it.");
        }

        /// <summary>
        /// Counts props left hanging above the ground, and deletes them.
        ///
        /// Worth doing rather than trusting the placement code: props have floated twice
        /// already — once from raycasts hitting grey-box geometry that was later deleted, and
        /// once from raycasts hitting thermal trigger volumes. This turns "it looks fine" into
        /// a number, and any number above zero is a bug.
        /// </summary>
        private static int CountFloatingProps(Transform root)
        {
            const float kMaxDrop = 3f;
            var doomed = new List<GameObject>();

            foreach (Transform child in root)
            {
                Vector3 from = child.position + (Vector3.up * 2f);

                bool grounded = Physics.Raycast(from, Vector3.down, out RaycastHit hit, kMaxDrop + 2f,
                    EmberglideLayers.WorldMask, QueryTriggerInteraction.Ignore);

                if (!grounded || hit.distance > kMaxDrop + 2f)
                {
                    doomed.Add(child.gameObject);
                }
            }

            foreach (GameObject go in doomed)
            {
                Object.DestroyImmediate(go);
            }

            return doomed.Count;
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

            // Polytope prefabs are authored at real-world scale (a tree is a few metres), so
            // this is a modest variation, not the 6-14x the unit-scale Kenney models needed.
            // Getting this wrong gives 40-metre trees.
            float scale = Random.Range(0.9f, 2.4f);

            instance.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            instance.transform.localScale = Vector3.one * scale;

            foreach (Renderer renderer in instance.GetComponentsInChildren<Renderer>())
            {
                // Shadows off: 350k triangles of foliage casting realtime shadows is the
                // fastest way to lose the frame budget (GDD 11.3).
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // Occlusion only. BatchingStatic was here and is wrong for this content: static
            // batching is enabled in Player Settings and takes precedence over GPU instancing,
            // so it would pull these off the instanced path and duplicate their vertex data
            // into combined meshes. Instancing is the better path for many copies of a few
            // meshes, and it is already what these materials are set up for.
            GameObjectUtility.SetStaticEditorFlags(instance,
                StaticEditorFlags.OccluderStatic | StaticEditorFlags.OccludeeStatic);
        }

        private static List<GameObject> LoadSet(IEnumerable<string> names)
        {
            var list = new List<GameObject>();

            foreach (string name in names)
            {
                // Entries are full asset paths, so packs can be mixed freely.
                var asset = AssetDatabase.LoadAssetAtPath<GameObject>(name);

                if (asset != null)
                {
                    list.Add(asset);
                }
                else
                {
                    Debug.LogWarning($"Island dressing could not resolve prop '{name}'.");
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
