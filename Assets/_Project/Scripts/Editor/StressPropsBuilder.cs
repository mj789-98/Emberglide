using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Populates the grey-box with props at roughly the density the real island will carry,
    /// so Phase 2 can be decided on a measurement instead of an assumption.
    ///
    /// The grey-box is 123 primitives — flying it proves nothing about whether a finished
    /// 2 km island holds frame rate. GDD 11.2 assumed chunk streaming is required but never
    /// validated it; if a fully-loaded island holds the target rate on a mid-range phone,
    /// streaming is weeks of work plus a permanent tax on every future world edit, bought
    /// for nothing.
    ///
    /// Props carry LOD groups and an instanced material, matching how real foliage and rocks
    /// would ship (GDD 11.3).
    /// </summary>
    public static class StressPropsBuilder
    {
        private const string kRootName = "StressProps";
        private const string kMaterialFolder = "Assets/_Project/Art/Materials/Greybox";

        // ~1 prop per 1000 m² over the island. Sparse for jungle, generous for open ground.
        private const int kPropCount = 4000;
        private const float kIslandExtent = 2000f;
        private const int kRandomSeed = 4410;

        [MenuItem("Emberglide/Phase 2/Add Stress Props", priority = 40)]
        public static void AddProps()
        {
            RemoveProps();

            Material foliage = GetOrCreateInstancedMaterial("Stress_Foliage", new Color(0.24f, 0.36f, 0.2f));
            Material stone = GetOrCreateInstancedMaterial("Stress_Stone", new Color(0.42f, 0.41f, 0.4f));

            Mesh sphere = PrimitiveMesh(PrimitiveType.Sphere);
            Mesh cube = PrimitiveMesh(PrimitiveType.Cube);

            var root = new GameObject(kRootName).transform;

            Physics.SyncTransforms();
            Random.State previous = Random.state;
            Random.InitState(kRandomSeed);

            int placed = 0;
            for (int i = 0; i < kPropCount; i++)
            {
                float x = Random.Range(-kIslandExtent * 0.48f, kIslandExtent * 0.48f);
                float z = Random.Range(-kIslandExtent * 0.48f, kIslandExtent * 0.48f);

                // Ignore triggers: thermals and ridge lift are tall invisible volumes, and a
                // raycast that hits one leaves the prop hanging in mid-air.
                if (!Physics.Raycast(new Vector3(x, 900f, z), Vector3.down, out RaycastHit hit, 1400f,
                        EmberglideLayers.WorldMask, QueryTriggerInteraction.Ignore))
                {
                    continue;
                }

                // Nothing grows in the sea.
                if (hit.point.y < 2f)
                {
                    continue;
                }

                bool isTree = Random.value < 0.6f;
                CreateProp(root, placed, hit.point, isTree, sphere, cube, isTree ? foliage : stone);
                placed++;
            }

            Random.state = previous;

            Debug.Log($"Emberglide: placed {placed} stress props (requested {kPropCount}). " +
                      "Build and fly to measure; see GDD 12.2.");
        }

        [MenuItem("Emberglide/Phase 2/Remove Stress Props", priority = 41)]
        public static void RemoveProps()
        {
            GameObject existing = GameObject.Find(kRootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }
        }

        /// <summary>
        /// One prop with a two-tier LOD group. LOD0 is a rounded mesh (~768 tris), LOD1 a box
        /// (12 tris), culled entirely past a small screen size — the aggressive tiering GDD 11.3
        /// calls for, so the measurement reflects how content would really ship.
        /// </summary>
        private static void CreateProp(Transform parent, int index, Vector3 position, bool isTree,
            Mesh detailMesh, Mesh billboardMesh, Material material)
        {
            var go = new GameObject(isTree ? $"Tree_{index:0000}" : $"Rock_{index:0000}");
            go.transform.SetParent(parent);

            float scale = isTree ? Random.Range(4f, 11f) : Random.Range(2f, 6f);
            go.transform.SetPositionAndRotation(
                position + (Vector3.up * (scale * 0.4f)),
                Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.transform.localScale = isTree
                ? new Vector3(scale * 0.6f, scale, scale * 0.6f)
                : new Vector3(scale, scale * 0.7f, scale * Random.Range(0.7f, 1.3f));

            GameObject lod0 = CreateRenderer(go.transform, "LOD0", detailMesh, material);
            GameObject lod1 = CreateRenderer(go.transform, "LOD1", billboardMesh, material);

            var lodGroup = go.AddComponent<LODGroup>();
            lodGroup.SetLODs(new[]
            {
                new LOD(0.35f, new[] { lod0.GetComponent<Renderer>() }),
                new LOD(0.02f, new[] { lod1.GetComponent<Renderer>() })
            });
            lodGroup.RecalculateBounds();

            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic);
        }

        private static GameObject CreateRenderer(Transform parent, string name, Mesh mesh, Material material)
        {
            var go = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.GetComponent<MeshFilter>().sharedMesh = mesh;

            var renderer = go.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            return go;
        }

        private static Mesh PrimitiveMesh(PrimitiveType type)
        {
            GameObject temp = GameObject.CreatePrimitive(type);
            Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Object.DestroyImmediate(temp);
            return mesh;
        }

        private static Material GetOrCreateInstancedMaterial(string name, Color colour)
        {
            string path = $"{kMaterialFolder}/{name}.mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null)
            {
                return existing;
            }

            DragonStageDataFactory.EnsureFolder(kMaterialFolder);

            Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var material = new Material(shader) { enableInstancing = true };

            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", colour);
            }

            material.color = colour;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }
    }
}
