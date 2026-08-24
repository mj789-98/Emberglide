using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Rebuilds the island as a Unity Terrain, configured from the Hand Painted Nature Kit's
    /// own demo scene.
    ///
    /// The hand-rolled mesh terrain this replaces used flat vertex colours, had no ground
    /// cover, and carried ~1 prop per 2000 m². The kit's demo hits roughly 1 per 63 m² using
    /// the *same* tree prefabs — the difference was never the assets, it was splatmapped
    /// ground textures, instanced grass, and density.
    ///
    /// Unity Terrain is used specifically because it solves those at 2 km scale: detail
    /// instancing renders grass only near the camera, and the tree system billboards distant
    /// trees automatically. Hand-placed GameObjects cannot reach this density on a phone.
    /// GDD 11.2 originally worried about Unity Terrain's mobile cost; GDD 4.3 relaxed the
    /// budget that objection rested on.
    /// </summary>
    public static class IslandUnityTerrainBuilder
    {
        private const string kRootName = "IslandTerrainUnity";
        private const string kAssetFolder = "Assets/_Project/Art/Environment/IslandTerrain";
        private const string kKitRoot = "Assets/Silver_Cats/Hand_Painted_Nature_Kit_LITE";

        private const float kSize = 2000f;
        // Heights are encoded as (h - kBaseY) / kHeightRange and clamped to 0..1, so the
        // ceiling is kBaseY + kHeightRange. Anything above it flattens into a mesa.
        // Measured over a 2m grid, SampleHeight spans -90 to 448.5 — the peak is NOT the
        // caldera but (352, 522), where the caldera's wide cone, the north ridge and the
        // (200, 500) plateau all overlap and stack. 600 puts the ceiling at 480, which
        // clears that peak. Re-measure if the landform list in IslandTerrainBuilder changes.
        private const float kHeightRange = 600f;
        // Sea level sits at world Y = 0, so the terrain base drops below it.
        private const float kBaseY = -120f;

        private const int kHeightRes = 2049;
        private const int kAlphaRes = 1024;
        private const int kDetailRes = 1024;

        // The demo places 3950 trees in 500x500m. Our land area is roughly 1.5 km², so this
        // lands in the same ballpark per square metre.
        private const int kTreeAttempts = 60000;
        private const int kRandomSeed = 4410;

        // Matching the demo: tight tiling is what makes the ground read as ground.
        private static readonly Vector2 kLayerTiling = new Vector2(1.6f, 1.6f);

        private static readonly string[] kLayerNames =
        {
            "Layer_Forest_Grass_01", "Layer_Forest_Grass_02", "Layer_Forest_Grass_03",
            "Layer_Forest_Ground", "Layer_Forest_Road_01", "Layer_Forest_Road_02",
            "Layer_Forest_Road_03"
        };

        private static readonly string[] kTreeNames =
        {
            "Pine_Tree", "Cedar_Tree_03", "Larch_Tree", "Stump",
            "Fern", "Plantain", "Dandelion_02", "Boletus_Edulis"
        };

        [MenuItem("Emberglide/Phase 2/Build Unity Terrain Island", priority = 62)]
        public static void Build()
        {
            DragonStageDataFactory.EnsureFolder(kAssetFolder);

            TerrainLayer[] layers = LoadLayers();
            if (layers.Length == 0)
            {
                Debug.LogError($"No terrain layers found under {kKitRoot}/Terrain_Layers.");
                return;
            }

            var data = new TerrainData
            {
                heightmapResolution = kHeightRes,
                alphamapResolution = kAlphaRes,
                baseMapResolution = 1024
            };

            data.SetDetailResolution(kDetailRes, 32);
            data.size = new Vector3(kSize, kHeightRange, kSize);
            data.terrainLayers = layers;

            EditorUtility.DisplayProgressBar("Building island terrain", "Heightmap", 0.1f);
            ApplyHeights(data);

            EditorUtility.DisplayProgressBar("Building island terrain", "Splatmap", 0.4f);
            ApplySplatmap(data, layers.Length);

            EditorUtility.DisplayProgressBar("Building island terrain", "Grass", 0.6f);
            ApplyDetail(data);

            EditorUtility.DisplayProgressBar("Building island terrain", "Trees", 0.75f);
            int trees = ApplyTrees(data);

            EditorUtility.ClearProgressBar();

            string dataPath = $"{kAssetFolder}/Island_TerrainData.asset";
            AssetDatabase.DeleteAsset(dataPath);
            AssetDatabase.CreateAsset(data, dataPath);

            GameObject existing = GameObject.Find(kRootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            GameObject go = Terrain.CreateTerrainGameObject(data);
            go.name = kRootName;
            // Centre the terrain on the origin so it matches the region coordinates in GDD 7.
            go.transform.position = new Vector3(-kSize * 0.5f, kBaseY, -kSize * 0.5f);

            var terrain = go.GetComponent<Terrain>();

            // Terrain.CreateTerrainGameObject assigns the built-in terrain material, which
            // does not render splatmapped layers under URP — the ground comes out flat green
            // with the layer textures never sampled. Same class of failure as an imported
            // Built-in material showing magenta.
            Shader terrainShader = Shader.Find("Universal Render Pipeline/Terrain/Lit");
            if (terrainShader != null)
            {
                string matPath = $"{kAssetFolder}/Island_Terrain.mat";
                var terrainMaterial = AssetDatabase.LoadAssetAtPath<Material>(matPath);

                if (terrainMaterial == null)
                {
                    terrainMaterial = new Material(terrainShader) { name = "Island_Terrain" };
                    AssetDatabase.CreateAsset(terrainMaterial, matPath);
                }
                else
                {
                    terrainMaterial.shader = terrainShader;
                }

                terrain.materialTemplate = terrainMaterial;
            }
            else
            {
                Debug.LogWarning("URP terrain shader not found; ground will not show its layers.");
            }

            terrain.treeDistance = 2000f;
            terrain.treeBillboardDistance = 260f;
            terrain.detailObjectDistance = 190f;
            terrain.detailObjectDensity = 0.85f;
            terrain.heightmapPixelError = 8f;
            terrain.basemapDistance = 900f;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;

            AssetDatabase.SaveAssets();
            Debug.Log($"Emberglide: Unity Terrain island built — {kSize}m, {trees} trees, " +
                      $"{layers.Length} layers, grass detail on. Sculpt with the terrain tools from here.");
        }

        private static TerrainLayer[] LoadLayers()
        {
            var list = new List<TerrainLayer>();

            foreach (string name in kLayerNames)
            {
                var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(
                    $"{kKitRoot}/Terrain_Layers/{name}.terrainlayer");

                if (layer == null)
                {
                    continue;
                }

                layer.tileSize = kLayerTiling;
                EditorUtility.SetDirty(layer);
                list.Add(layer);
            }

            return list.ToArray();
        }

        /// <summary>Heights come from the same authored landform the mesh version used (GDD 7).</summary>
        private static void ApplyHeights(TerrainData data)
        {
            var heights = new float[kHeightRes, kHeightRes];
            float step = kSize / (kHeightRes - 1);

            for (int y = 0; y < kHeightRes; y++)
            {
                float worldZ = (-kSize * 0.5f) + (y * step);

                for (int x = 0; x < kHeightRes; x++)
                {
                    float worldX = (-kSize * 0.5f) + (x * step);
                    float h = IslandTerrainBuilder.SampleHeight(worldX, worldZ);
                    heights[y, x] = Mathf.Clamp01((h - kBaseY) / kHeightRange);
                }
            }

            data.SetHeights(0, 0, heights);
        }

        /// <summary>
        /// Paints ground by altitude and steepness. Layer order follows kLayerNames:
        /// 0-2 grass tiers, 3 bare ground, 4-6 road/dirt used for the shoreline and high rock.
        /// </summary>
        private static void ApplySplatmap(TerrainData data, int layerCount)
        {
            var map = new float[kAlphaRes, kAlphaRes, layerCount];

            for (int y = 0; y < kAlphaRes; y++)
            {
                float ny = y / (float)(kAlphaRes - 1);

                for (int x = 0; x < kAlphaRes; x++)
                {
                    float nx = x / (float)(kAlphaRes - 1);

                    float worldX = (-kSize * 0.5f) + (nx * kSize);
                    float worldZ = (-kSize * 0.5f) + (ny * kSize);

                    float height = IslandTerrainBuilder.SampleHeight(worldX, worldZ);
                    float steep = Steepness(worldX, worldZ);

                    var w = new float[layerCount];

                    // Beach and shoreline.
                    float beach = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(2f, 26f, height));
                    // Alpine, above the treeline.
                    float alpine = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(230f, 330f, height));
                    // Exposed rock on steep faces.
                    float rock = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.0f, steep));

                    float lush = Mathf.Clamp01(1f - beach - alpine - rock);

                    w[0] = lush * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(30f, 150f, height));
                    w[1] = lush * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(60f, 190f, height));
                    w[2] = lush * 0.35f;
                    w[3] = rock;
                    w[4] = beach;
                    if (layerCount > 5) w[5] = alpine * 0.6f;
                    if (layerCount > 6) w[6] = alpine * 0.4f;

                    float total = 0f;
                    for (int i = 0; i < layerCount; i++)
                    {
                        total += w[i];
                    }

                    if (total <= 0.0001f)
                    {
                        w[0] = 1f;
                        total = 1f;
                    }

                    for (int i = 0; i < layerCount; i++)
                    {
                        map[y, x, i] = w[i] / total;
                    }
                }
            }

            data.SetAlphamaps(0, 0, map);
        }

        /// <summary>
        /// Instanced grass — the single biggest visual difference from the mesh version, and
        /// nearly free because the terrain only renders it near the camera.
        /// </summary>
        private static void ApplyDetail(TerrainData data)
        {
            var grassTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(
                $"{kKitRoot}/Textures/Forest/Forest_Foliage_Grass_d.png");

            if (grassTexture == null)
            {
                Debug.LogWarning("Grass detail texture not found; skipping ground cover.");
                return;
            }

            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = grassTexture,
                    renderMode = DetailRenderMode.Grass,
                    useInstancing = false,
                    minWidth = 0.4f,
                    maxWidth = 0.8f,
                    minHeight = 0.4f,
                    maxHeight = 0.8f,
                    noiseSpread = 0.1f,
                    healthyColor = Color.white,
                    dryColor = new Color(0.85f, 0.83f, 0.6f)
                }
            };

            var density = new int[kDetailRes, kDetailRes];
            float step = kSize / kDetailRes;

            for (int y = 0; y < kDetailRes; y++)
            {
                float worldZ = (-kSize * 0.5f) + (y * step);

                for (int x = 0; x < kDetailRes; x++)
                {
                    float worldX = (-kSize * 0.5f) + (x * step);
                    float height = IslandTerrainBuilder.SampleHeight(worldX, worldZ);

                    // Grass grows on gentle, vegetated ground only.
                    if (height < 8f || height > 240f || Steepness(worldX, worldZ) > 0.55f)
                    {
                        continue;
                    }

                    density[y, x] = Random.Range(4, 12);
                }
            }

            data.SetDetailLayer(0, 0, 0, density);
        }

        private static int ApplyTrees(TerrainData data)
        {
            var prototypes = new List<TreePrototype>();

            foreach (string name in kTreeNames)
            {
                var prefab = AssetDatabase.LoadAssetAtPath<GameObject>($"{kKitRoot}/Prefabs/{name}.prefab");
                if (prefab != null)
                {
                    prototypes.Add(new TreePrototype { prefab = prefab, bendFactor = 0.4f });
                }
            }

            if (prototypes.Count == 0)
            {
                Debug.LogWarning("No tree prefabs resolved; terrain will be bare.");
                return 0;
            }

            data.treePrototypes = prototypes.ToArray();

            var instances = new List<TreeInstance>();

            Random.State previous = Random.state;
            Random.InitState(kRandomSeed);

            for (int i = 0; i < kTreeAttempts; i++)
            {
                float nx = Random.value;
                float nz = Random.value;

                float worldX = (-kSize * 0.5f) + (nx * kSize);
                float worldZ = (-kSize * 0.5f) + (nz * kSize);

                float height = IslandTerrainBuilder.SampleHeight(worldX, worldZ);
                float steep = Steepness(worldX, worldZ);

                if (height < 6f || height > 275f || steep > 0.7f)
                {
                    continue;
                }

                // Thin the canopy with altitude so the treeline reads as a treeline.
                float chance = Mathf.SmoothStep(1f, 0.15f, Mathf.InverseLerp(120f, 270f, height));
                if (Random.value > chance)
                {
                    continue;
                }

                int proto = PickPrototype(height, prototypes.Count);
                float scale = Random.Range(0.8f, 1.5f);

                instances.Add(new TreeInstance
                {
                    position = new Vector3(nx, 0f, nz),
                    prototypeIndex = proto,
                    widthScale = scale,
                    heightScale = scale * Random.Range(0.9f, 1.15f),
                    rotation = Random.Range(0f, Mathf.PI * 2f),
                    color = Color.white,
                    lightmapColor = Color.white
                });
            }

            Random.state = previous;

            data.SetTreeInstances(instances.ToArray(), true);
            return instances.Count;
        }

        /// <summary>Conifers climb higher; ground cover stays low.</summary>
        private static int PickPrototype(float height, int count)
        {
            float roll = Random.value;

            if (height > 170f)
            {
                return roll < 0.7f ? 0 : Mathf.Min(3, count - 1);
            }

            if (roll < 0.35f) return 0;
            if (roll < 0.55f) return Mathf.Min(1, count - 1);
            if (roll < 0.7f) return Mathf.Min(2, count - 1);
            return Mathf.Min(4 + Random.Range(0, 4), count - 1);
        }

        /// <summary>
        /// Gradient over 30 m. Sampling tighter measures the height noise rather than the
        /// landform, which previously painted the entire island as cliff.
        /// </summary>
        private static float Steepness(float x, float z)
        {
            const float sample = 30f;
            float hx = IslandTerrainBuilder.SampleHeight(x + sample, z) - IslandTerrainBuilder.SampleHeight(x - sample, z);
            float hz = IslandTerrainBuilder.SampleHeight(x, z + sample) - IslandTerrainBuilder.SampleHeight(x, z - sample);
            return new Vector2(hx, hz).magnitude / (sample * 2f);
        }
    }
}
