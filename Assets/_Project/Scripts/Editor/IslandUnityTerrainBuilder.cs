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

        // 2800, not the island's 2000. The land is still ~1640m across; the extra ring is sea.
        // A 420m coastal falloff on a 2000m terrain pushed land past the boundary on 19 of 36
        // bearings, which is what cuts the island into a square. GDD 7 quotes the ISLAND at
        // 2000x2000 -- that still holds; this is the terrain that contains it.
        private const float kSize = 2800f;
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
        // Scaled with the larger terrain so per-square-metre density is unchanged; attempts
        // that land on sea are rejected by the height gate anyway.
        private const int kTreeAttempts = 118000;
        private const int kRandomSeed = 4410;

        // GROUND PALETTE
        //
        // Sourced from Free Island Collection (Bicameral Studios). Measured against what was
        // here before, the case is not close: the old palette ran a 256x256 sand and three
        // 512x512 Silver_Cats textures, one of them with no normal map at all. These are
        // 2048x2048 with a normal map each. A 256px texture stretched over a 2.8 km island is
        // most of why the ground read as flat no matter how the splat weights were tuned --
        // there was no detail underneath to reveal.
        //
        // FOUR LAYERS, AND NOT ONE MORE.
        //
        // Unity Terrain fits four layers per shader pass. A fifth splits rendering into a base
        // pass plus a TerrainLit *Add* pass that blends One/One with ZWrite off, adding a second
        // lighting result on top of the first. Staying at four also halves the terrain's draw
        // cost, which the GDD 4 budget wants.
        //
        // The palette is a shoreline-to-summit progression: sand, grass, mossy rock, cliff.
        private struct LayerSource
        {
            public string Name;
            public string Diffuse;
            public string Normal;
            public Vector2 Tile;
        }

        private const string kLayerFolder = kAssetFolder + "/Layers";
        private const string kIslandTextures =
            "Assets/Free Island Collection/Environment/Terrain/Textures";
        private const string kIslandGrass = "Assets/Free Island Collection/Environment/Grass";

        private static readonly LayerSource[] kLayerSources =
        {
            // 0 Beach and seabed.
            new LayerSource
            {
                Name = "Layer_Island_Sand",
                Diffuse = $"{kIslandTextures}/Sand/Sand_Diffuse.tif",
                Normal = $"{kIslandTextures}/Sand/Sand_Normal.png",
                Tile = new Vector2(12f, 12f)
            },

            // 1 The vegetated interior.
            new LayerSource
            {
                Name = "Layer_Island_Grass",
                Diffuse = $"{kIslandTextures}/Grass_1/Grass_1_Diffuse.tif",
                Normal = $"{kIslandTextures}/Grass_1/Grass_1_Normal.png",
                Tile = new Vector2(9f, 9f)
            },

            // 2 The transition. Mossy rock is what stops grass meeting cliff at a hard line,
            //   and it is a third of why the source island reads as having geology at all.
            new LayerSource
            {
                Name = "Layer_Island_MossyRock",
                Diffuse = $"{kIslandTextures}/Mossy_Rock/Mossy_Rock_Diffuse.tif",
                Normal = $"{kIslandTextures}/Mossy_Rock/Mossy_Rock_Normal.png",
                Tile = new Vector2(11f, 11f)
            },

            // 3 Cliff faces and summits.
            //
            //   The reference island tiles its cliff at 150 against everything else's 5, and
            //   that produces the strata banding its screenshots are sold on. Tried here and
            //   it did not transfer: the banding is a top-down projection stretching over
            //   near-vertical faces, and this landform is domes rather than walls, so 150 m
            //   across a 600 m dome is under five repeats and reads as a smear. 40 keeps the
            //   repeat invisible at altitude while still resolving rock up close.
            //
            //   Revisit if the landform ever grows real cliff faces -- the trick is good, the
            //   geometry underneath it is what is missing.
            new LayerSource
            {
                Name = "Layer_Island_Cliff",
                Diffuse = $"{kIslandTextures}/Cliff_1/Cliff_1_Diffuse.tif",
                Normal = $"{kIslandTextures}/Cliff_1/Cliff_1_Normal.png",
                Tile = new Vector2(40f, 40f)
            }
        };

        private static readonly string[] kTreeNames =
        {
            "Pine_Tree", "Cedar_Tree_03", "Larch_Tree", "Stump",
            "Fern", "Plantain", "Dandelion_02", "Boletus_Edulis"
        };

        [MenuItem("Emberglide/Phase 2/Build Unity Terrain Island", priority = 62)]
        public static void Build()
        {
            // The terrain is hand-authored after it is generated -- trees thinned by hand,
            // sand painted on by hand. This method throws all of that away: it builds a fresh
            // TerrainData and replaces the asset outright. So it asks first, and keeps a copy.
            if (!ConfirmAndBackup(
                    "Rebuild the island terrain?",
                    "This replaces Island_TerrainData.asset from scratch.\n\n" +
                    "Everything hand-authored on the terrain is lost:\n" +
                    "  - trees you removed come back\n" +
                    "  - ground cover you thinned comes back\n" +
                    "  - sand and any other painting you did is overwritten\n" +
                    "  - sculpting done with the terrain tools is overwritten\n\n" +
                    "A timestamped copy of the current terrain is saved to the Backups folder first.",
                    "Back up and rebuild"))
            {
                return;
            }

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

                ConfigureTerrainNormals(terrainMaterial);
                terrain.materialTemplate = terrainMaterial;
            }
            else
            {
                Debug.LogWarning("URP terrain shader not found; ground will not show its layers.");
            }

            ApplyTerrainViewSettings(terrain);

            AssetDatabase.SaveAssets();
            Debug.Log($"Emberglide: Unity Terrain island built — {kSize}m, {trees} trees, " +
                      $"{layers.Length} layers, grass detail on. Sculpt with the terrain tools from here.");
        }

        /// <summary>
        /// Asks before a generator overwrites hand-authored terrain, and snapshots the current
        /// terrain asset if the user goes ahead.
        ///
        /// Both generators here are whole-terrain regenerators, which makes them destructive by
        /// design once anyone has touched the terrain by hand -- and Unity gives no diff and no
        /// undo across a re-created asset. The backup is the actual safety net; the dialog just
        /// stops the accidental menu click.
        /// </summary>
        /// <returns>True if the caller should proceed.</returns>
        private static bool ConfirmAndBackup(string title, string message, string proceedLabel)
        {
            string dataPath = $"{kAssetFolder}/Island_TerrainData.asset";

            // Nothing to lose on a first build, so do not nag.
            if (AssetDatabase.LoadAssetAtPath<TerrainData>(dataPath) == null)
            {
                return true;
            }

            if (!EditorUtility.DisplayDialog(title, message, proceedLabel, "Cancel"))
            {
                Debug.Log("Emberglide: terrain regeneration cancelled; nothing was changed.");
                return false;
            }

            // A failed backup means the only copy is about to be overwritten, so stop.
            return BackupTerrainData(dataPath);
        }

        /// <summary>Copies the live terrain asset aside under a timestamped name.</summary>
        /// <returns>True if a backup now exists on disk.</returns>
        private static bool BackupTerrainData(string dataPath)
        {
            string backupFolder = $"{kAssetFolder}/Backups";
            DragonStageDataFactory.EnsureFolder(backupFolder);

            string stamp = System.DateTime.Now.ToString("yyyyMMdd_HHmmss");
            string backupPath = $"{backupFolder}/Island_TerrainData_{stamp}.asset";

            if (AssetDatabase.CopyAsset(dataPath, backupPath))
            {
                Debug.Log($"Emberglide: terrain backed up to {backupPath}. " +
                          "Restore by assigning it to the Terrain component's Terrain Data field.");
                return true;
            }

            // Loud, because the alternative is overwriting the only copy.
            Debug.LogError($"Emberglide: could not back up {dataPath}, so nothing was regenerated. " +
                           "Copy the asset aside by hand, then run this again.");
            return false;
        }

        /// <summary>
        /// Turns on URP's per-pixel terrain normal path, which every layer here needs because
        /// every layer has a normal map.
        ///
        /// Without it, a TerrainLit layer with a normal map assigned produces a broken world
        /// normal, and every face angled away from the sun renders **pure black** -- measured
        /// 0,0,0, not merely dark. It cost a long hunt to pin down because the symptom looks
        /// exactly like missing ambient light: half the island in shadow, nothing else wrong.
        ///
        /// What ruled the obvious suspects out, recorded so nobody repeats it:
        ///   - a white URP/Lit sphere sitting on the same black slope renders fully lit, so
        ///     ambient works and the scene lighting is fine;
        ///   - turning the sun's shadows off changes nothing, so it is not a shadow;
        ///   - disabling terrain trees and IslandProps changes nothing, so it is the ground;
        ///   - clearing the normal maps fixes it instantly, which is what named the culprit.
        ///
        /// Both halves are required: <see cref="Terrain.drawInstanced"/> AND the material
        /// flag. Setting either alone still renders black.
        /// </summary>
        private static void ConfigureTerrainNormals(Material terrainMaterial)
        {
            terrainMaterial.EnableKeyword("_NORMALMAP");
            terrainMaterial.SetFloat("_EnableInstancedPerPixelNormal", 1f);
            terrainMaterial.EnableKeyword("_TERRAIN_INSTANCED_PERPIXEL_NORMAL");
            EditorUtility.SetDirty(terrainMaterial);
        }

        /// <summary>
        /// View distances for a terrain seen from the air.
        ///
        /// <see cref="Terrain.basemapDistance"/> is the one that matters and the one that was
        /// wrong. Past it, Unity stops evaluating the splatmap and draws a single pre-baked
        /// basemap over the whole terrain -- 1024 px across 2800 m, about a third of a pixel
        /// per metre. It was set to 900, and a dragon is almost never within 900 m of the
        /// mountain it is looking at, so every layer improvement was being averaged away
        /// before it reached the screen. That is what made the island read as one flat colour
        /// no matter which textures were underneath.
        ///
        /// 3000 covers the whole island, so what the player sees is always the real splat.
        /// The reference island ships at 2000 over 2500 m, so this is the same call.
        /// </summary>
        private static void ApplyTerrainViewSettings(Terrain terrain)
        {
            // Required by ConfigureTerrainNormals -- see the note there. Without it the
            // per-pixel normal path is off and shaded slopes render black.
            terrain.drawInstanced = true;

            terrain.treeDistance = 2000f;
            terrain.treeBillboardDistance = 260f;
            terrain.detailObjectDistance = 190f;
            terrain.detailObjectDensity = 0.85f;

            // 8 let the silhouette visibly step as it LODed; at flight speed that reads as the
            // horizon twitching. 4 halves the allowed error for a cost the terrain can afford.
            terrain.heightmapPixelError = 4f;
            terrain.basemapDistance = 3000f;
            terrain.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
        }

        /// <summary>
        /// Builds the palette, creating any missing .terrainlayer asset from the table above
        /// and re-applying every field on the ones that already exist.
        ///
        /// Re-applying rather than trusting what is on disk is the whole point. Smoothness
        /// Source in particular has drifted back to DiffuseAlphaChannel twice now, and the
        /// symptom -- a terrain that glints like wet plastic wherever the sun catches it -- is
        /// slow and unpleasant to trace back to a per-layer enum. The generated palette is the
        /// authority; if a layer is wrong, fix it here and rebuild.
        /// </summary>
        private static TerrainLayer[] LoadLayers()
        {
            DragonStageDataFactory.EnsureFolder(kLayerFolder);

            var list = new List<TerrainLayer>();

            foreach (LayerSource src in kLayerSources)
            {
                var diffuse = AssetDatabase.LoadAssetAtPath<Texture2D>(src.Diffuse);
                if (diffuse == null)
                {
                    Debug.LogWarning($"Ground layer texture missing: {src.Diffuse}");
                    continue;
                }

                string path = $"{kLayerFolder}/{src.Name}.terrainlayer";
                var layer = AssetDatabase.LoadAssetAtPath<TerrainLayer>(path);

                if (layer == null)
                {
                    layer = new TerrainLayer();
                    AssetDatabase.CreateAsset(layer, path);
                }

                layer.diffuseTexture = diffuse;
                layer.normalMapTexture = AssetDatabase.LoadAssetAtPath<Texture2D>(src.Normal);
                layer.normalScale = 1f;
                layer.tileSize = src.Tile;
                layer.tileOffset = Vector2.zero;

                // Constant, never DiffuseAlphaChannel. These diffuse maps carry a fully opaque
                // alpha channel, so reading smoothness from it yields 1.0 -- a mirror. Ground
                // is not shiny; it is 0.
                layer.smoothnessSource = TerrainLayerSmoothnessSource.Constant;
                layer.smoothness = 0f;
                layer.metallic = 0f;

                EditorUtility.SetDirty(layer);
                list.Add(layer);
            }

            AssetDatabase.SaveAssets();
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

            // Heights, trees and props survive this, but the splatmap does not: ApplySplatmap
            // regenerates every weight from the procedural rules, so hand-painted sand goes.
            if (!ConfirmAndBackup(
                    "Repaint the ground textures?",
                    "The splatmap and ground cover are regenerated from the procedural rules.\n\n" +
                    "Any texture painting done by hand -- sand, paths, blend tweaks -- is overwritten.\n" +
                    "Heights, trees and props are left alone.\n\n" +
                    "A timestamped copy of the current terrain is saved to the Backups folder first.",
                    "Back up and repaint"))
            {
                return;
            }

            Undo.RegisterCompleteObjectUndo(data, "Repaint Ground Textures");

            try
            {
                EditorUtility.DisplayProgressBar("Repainting ground", "Splatmap", 0.3f);
                data.terrainLayers = layers;
                ApplySplatmap(data, layers.Length);

                // Ground cover comes along too. The grass has to agree with the texture it
                // stands on, so repainting one without the other just moves the mismatch.
                EditorUtility.DisplayProgressBar("Repainting ground", "Ground cover", 0.7f);
                ApplyDetail(data);

                // Applied here as well as in Build, so a terrain that already exists picks up
                // the basemap-distance and per-pixel-normal fixes without a full rebuild.
                if (terrain.materialTemplate != null)
                {
                    ConfigureTerrainNormals(terrain.materialTemplate);
                }

                ApplyTerrainViewSettings(terrain);
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();
            Debug.Log($"Emberglide: ground repainted across {layers.Length} layers " +
                      $"at {kAlphaRes}x{kAlphaRes}, ground cover rebuilt. " +
                      "Heights, trees and props untouched.");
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
        /// 0 sand, 1 grass, 2 mossy rock, 3 cliff.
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

                    // Thresholds below are percentiles measured over the actual landform,
                    // not round numbers. Steepness runs p50=0.63, p90=1.81, p99=2.75.
                    //
                    // The previous palette started cliff at 1.50 and it covered 2.8% of the
                    // terrain -- which is why a 448 m mountain rendered as a uniform green
                    // dome. The reference island (Free Island Collection) carries ~31% rock
                    // and reads as geology from the air, and measuring both showed its slopes
                    // are actually GENTLER than ours: 3.1% over 45 degrees against our 9.5%.
                    // So the flatness was never the landform. It was this number.
                    //
                    // The ramp below was swept against the real landform rather than guessed.
                    // Because SmoothStep is far more conservative than the raw percentile
                    // suggests, a start at p75 still yielded only 7.6% cliff; these values
                    // land it at 23.1% of land area, against 23.8% moss and 48.3% grass.
                    // Deliberately short of the reference's rock-dominated look -- this island
                    // carries 29k trees and GDD 7 calls for a jungle basin, not a scree slope.
                    float cliff = Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(0.42f, 1.55f, steep + ((fine - 0.5f) * 0.40f)));

                    // Summits go bare above the treeline.
                    float alpine = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(300f + edge, 420f, height));

                    // Sand hugs the waterline and carries the whole seabed.
                    float sand = beach;

                    // Mossy rock is the transition, and it has to be broad or grass meets
                    // cliff along a line. Taken from the shallow half of the slope range and
                    // from altitude, so it wraps every cliff foot and climbs the shoulders;
                    // the broad field then makes stony country a region rather than a ring at
                    // one elevation.
                    float mossSlope = Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(0.28f, 0.95f, steep + ((fine - 0.5f) * 0.30f)));
                    float mossHeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(120f + edge, 300f, height));
                    float moss = Mathf.Clamp01(Mathf.Max(mossSlope, mossHeight * 0.85f)
                                               + ((broad - 0.5f) * 0.35f));

                    // Whatever the shoreline and the rock have not already claimed.
                    float open = Mathf.Clamp01(1f - sand - cliff - (alpine * 0.75f));

                    // 0 sand, 1 grass, 2 mossy rock, 3 cliff.
                    w[0] = sand;
                    w[1] = open * (1f - moss);
                    w[2] = open * moss;
                    w[3] = cliff + (alpine * 0.75f);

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
            var grassA = AssetDatabase.LoadAssetAtPath<Texture2D>($"{kIslandGrass}/Grass_A.png");
            var grassB = AssetDatabase.LoadAssetAtPath<Texture2D>($"{kIslandGrass}/Grass_B.png");

            if (grassA == null || grassB == null)
            {
                Debug.LogWarning("Grass detail textures not found; skipping ground cover.");
                return;
            }

            // Two prototypes rather than one. A single billboard repeated across a whole
            // island reads as a pattern the moment two of them overlap on screen; two at
            // different densities and sizes is enough to break that up, and the second one
            // costs nothing extra because the terrain only renders detail near the camera.
            data.detailPrototypes = new[]
            {
                new DetailPrototype
                {
                    prototypeTexture = grassA,
                    renderMode = DetailRenderMode.Grass,
                    useInstancing = false,
                    minWidth = 0.6f,
                    maxWidth = 1.1f,
                    minHeight = 0.5f,
                    maxHeight = 0.9f,
                    noiseSpread = 0.14f,
                    healthyColor = Color.white,
                    dryColor = new Color(0.82f, 0.80f, 0.58f)
                },
                new DetailPrototype
                {
                    prototypeTexture = grassB,
                    renderMode = DetailRenderMode.Grass,
                    useInstancing = false,
                    minWidth = 0.4f,
                    maxWidth = 0.8f,
                    minHeight = 0.35f,
                    maxHeight = 0.7f,
                    noiseSpread = 0.10f,
                    healthyColor = Color.white,
                    dryColor = new Color(0.86f, 0.84f, 0.62f)
                }
            };

            var sparse = new int[kDetailRes, kDetailRes];
            var dense = new int[kDetailRes, kDetailRes];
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

                    // Clumped by the same noise the splatmap uses, so the grass agrees with
                    // the ground texture underneath instead of speckling evenly over rock.
                    float clump = Mathf.PerlinNoise((worldX * 0.0060f) + 13.8f,
                                                    (worldZ * 0.0060f) + 62.1f);

                    dense[y, x] = Random.Range(3, 10);
                    if (clump > 0.55f)
                    {
                        sparse[y, x] = Random.Range(2, 7);
                    }
                }
            }

            data.SetDetailLayer(0, 0, 0, sparse);
            data.SetDetailLayer(0, 0, 1, dense);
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
