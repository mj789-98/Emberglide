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

        // The demo scene (Island_Forest.unity, Polytope's own terrain tiles) paints almost
        // entirely with two Polytope textures: PT_Ground_Grass_Green_01 and
        // PT_Ground_Generic_03, both 4096x4096, tiled at 5m via the TerrainLayer assets
        // Ground_Layer_02 / Ground_Layer_01. The Silver_Cats Forest_* set used here is
        // 512x512 and measurably flatter (greyscale SD ~0.05-0.07 vs Forest_Ground's 0.009),
        // so at any tile size that gave real close-up detail it repeated visibly, and at a
        // tile size wide enough to hide the repeat it mipped down to a flat average colour.
        // Slot 0 (primary grass) and slot 3 (bare ground) now source from the demo's own
        // Polytope layers instead. The remaining slots keep the Silver_Cats set for the
        // colour range it has that Polytope's single grass tone does not -- olive, dry,
        // stony -- retiled tighter now that they only need to carry secondary variety, not
        // the whole ground.
        //
        // Source is deliberately mixed: LoadLayers only tightens tileSize on the layers this
        // builder owns. The two Polytope layers are shared with every terrain tile in
        // Island_Forest.unity, so their tileSize (5,5) is left exactly as that scene
        // authored it -- resizing here would silently reshape the reference scene too.
        private struct LayerSource
        {
            public string Path;
            public Vector2? Tile; // null = shared asset, leave tiling as authored elsewhere.
        }

        private const string kPolytopeHelpers =
            "Assets/Polytope Studio/Lowpoly_Demos/Environment_Free/Helpers";

        private static readonly LayerSource[] kLayerSources =
        {
            new LayerSource { Path = $"{kPolytopeHelpers}/Ground_Layer_02.terrainlayer", Tile = null },                      // 0 Grass, primary (Polytope, shared)
            new LayerSource { Path = $"{kKitRoot}/Terrain_Layers/Layer_Forest_Grass_02.terrainlayer", Tile = new Vector2(10f, 10f) }, // 1 Grass, mid olive
            new LayerSource { Path = $"{kKitRoot}/Terrain_Layers/Layer_Forest_Grass_03.terrainlayer", Tile = new Vector2(12f, 12f) }, // 2 Grass, dry tufts
            new LayerSource { Path = $"{kPolytopeHelpers}/Ground_Layer_01.terrainlayer", Tile = null },                      // 3 Ground, dirt (Polytope, shared)
            new LayerSource { Path = $"{kKitRoot}/Terrain_Layers/Layer_Forest_Road_01.terrainlayer", Tile = new Vector2(10f, 10f) }, // 4 Transition (grass tufts on soil)
            new LayerSource { Path = $"{kKitRoot}/Terrain_Layers/Layer_Forest_Road_02.terrainlayer", Tile = new Vector2(9f, 9f) },   // 5 Scree / alpine (stone + grass)
            new LayerSource { Path = $"{kKitRoot}/Terrain_Layers/Layer_Forest_Road_03.terrainlayer", Tile = new Vector2(14f, 14f) }, // 6 Cobblestone, unused (paths later)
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
                Debug.LogError("No terrain layers resolved; check kLayerSources paths.");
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

            foreach (LayerSource src in kLayerSources)
            {
                var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(src.Path);

                if (layer == null)
                {
                    Debug.LogWarning($"Vegetation/ground layer missing: {src.Path}");
                    continue;
                }

                if (src.Tile.HasValue)
                {
                    layer.tileSize = src.Tile.Value;
                    EditorUtility.SetDirty(layer);
                }

                list.Add(layer);
            }

            return list.ToArray();
        }

        /// <summary>
        /// Re-tile and repaint the ground without touching heights, trees or the props under
        /// IslandProps. The full build re-scatters trees and leaves hand-painted vegetation
        /// floating, which is far too much collateral for a texture tweak.
        /// </summary>
        [MenuItem("Emberglide/Phase 2/Repaint Ground Textures", priority = 64)]
        public static void RepaintGround()
        {
            var terrain = Object.FindFirstObjectByType<Terrain>();
            if (terrain == null || terrain.terrainData == null)
            {
                Debug.LogWarning("No Terrain in the scene; nothing to repaint.");
                return;
            }

            TerrainData data = terrain.terrainData;
            TerrainLayer[] layers = LoadLayers();

            if (layers.Length == 0)
            {
                Debug.LogWarning("No terrain layers resolved; check kLayerSources paths.");
                return;
            }

            Undo.RegisterCompleteObjectUndo(data, "Repaint Ground Textures");

            try
            {
                EditorUtility.DisplayProgressBar("Repainting ground", "Splatmap", 0.3f);
                data.terrainLayers = layers;
                ApplySplatmap(data, layers.Length);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log($"Emberglide: ground repainted across {layers.Length} layers " +
                      $"at {kAlphaRes}x{kAlphaRes}. Heights, trees and props untouched.");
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

                    // Three independent noise fields. Altitude and slope alone produce clean
                    // horizontal bands, which is what made the ground read as one flat sheet
                    // of colour; these break the boundaries up and drive the ground cover.
                    float broad = Mathf.PerlinNoise((worldX * 0.0022f) + 51.4f,
                                                    (worldZ * 0.0022f) + 27.9f); // ~450m climate
                    float patch = Mathf.PerlinNoise((worldX * 0.0060f) + 13.8f,
                                                    (worldZ * 0.0060f) + 62.1f); // ~165m patches
                    float fine = Mathf.PerlinNoise((worldX * 0.0180f) + 88.2f,
                                                   (worldZ * 0.0180f) + 5.6f);   // ~55m speckle

                    // Wobble each boundary so shoreline, treeline and rock edges are ragged
                    // rather than perfect contours.
                    float edge = (patch - 0.5f) * 18f;

                    float beach = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(2f, 26f + edge, height));

                    // Thresholds below are percentiles measured over the actual landform, not
                    // round numbers. The three-octave noise makes the ground locally rough
                    // everywhere, so the old steep > 0.45 test caught 59.6% of the island and
                    // painted most of a forested island as bare rock. Steepness runs p50=0.63,
                    // p90=1.81, p99=2.75; starting at 1.50 keeps rock to genuine cliff faces.
                    float rock = Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(1.50f, 2.80f, steep + ((fine - 0.5f) * 0.35f)));

                    // Likewise 23.4% of land sits above the old 230m alpine line. Heights run
                    // p50=136, p90=320, max=448, so the summit band starts at 320.
                    float alpine = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(320f + edge, 430f, height));

                    float lush = Mathf.Clamp01(1f - beach - alpine - rock);

                    // Where the ground sits on the verdant..dry axis. Altitude pushes it dry,
                    // but the broad field dominates so drier country is a region on the map
                    // rather than a ring at one elevation.
                    float dry = Mathf.Clamp01(
                        (Mathf.InverseLerp(20f, 240f, height) * 0.55f) +
                        ((broad - 0.5f) * 1.30f) +
                        ((fine - 0.5f) * 0.22f) + 0.20f);

                    // Overlapping bumps so the three grass tiers cross-fade instead of
                    // switching over at a hard line.
                    w[0] = lush * Bump(dry, 0.00f, 0.52f);
                    w[1] = lush * Bump(dry, 0.50f, 0.46f);
                    w[2] = lush * Bump(dry, 1.00f, 0.52f);

                    // Bare dirt clearings, only where the patch field peaks. Keeps the
                    // interior from being wall-to-wall grass.
                    float dirt = lush * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.72f, 0.88f, patch));
                    w[0] *= 1f - dirt;
                    w[1] *= 1f - dirt;
                    w[2] *= 1f - dirt;

                    // Forest_Ground is flat dark earth, the only genuinely bare layer in the
                    // kit, so it carries dirt, exposed rock faces and the shoreline. There is
                    // no sand texture here; wet earth is the closest honest match.
                    w[3] = (rock * 0.55f) + (dirt * 0.75f) + beach;

                    if (layerCount > 4)
                    {
                        // Road_01 is not a road: it is grass tufts over dark soil, which makes
                        // it the best transition layer in the set. Woven through by the fine
                        // field to break up large single-layer expanses.
                        w[4] = lush * 0.32f * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 0.85f, fine));
                    }

                    if (layerCount > 5)
                    {
                        // Road_02 is stones with grass between them — scree. Right for the
                        // alpine band and steep faces, wrong everywhere else.
                        w[5] = (alpine * 0.70f) + (rock * 0.45f);
                    }

                    if (layerCount > 6)
                    {
                        // Road_03 is bare cobblestone: an actual built road. Painting it by
                        // altitude cobbled the entire coastline. It stays at zero here and is
                        // left in the layer set for hand-painted paths later.
                        w[6] = 0f;
                    }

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
        /// Triangular falloff around <paramref name="centre"/>, used to cross-fade the grass
        /// tiers. Wide enough on each tier that neighbours always overlap.
        /// </summary>
        private static float Bump(float t, float centre, float width)
        {
            return Mathf.Clamp01(1f - (Mathf.Abs(t - centre) / width));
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
