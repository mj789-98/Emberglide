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
        // 2048, matching the Free Island Collection demo's own detail grid. At 1024 over a
        // 2800m terrain a detail cell is 2.73m across; the demo's is 1.22m. Grass placed on a
        // coarse grid cannot be dense without also being obviously gridded, which is most of
        // why the ground cover here read as thin next to that demo.
        private const int kDetailRes = 2048;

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
        // EIGHT LAYERS, IN TWO PASSES.
        //
        // Unity Terrain fits four layers per shader pass. Five or more splits rendering into a
        // base pass plus a TerrainLit *Add* pass, so eight layers costs two passes -- roughly
        // double the terrain's shading work. That was the reason this palette sat at four.
        //
        // Traded deliberately for variety. Four layers over a 2.8 km island means every slope
        // at a given altitude and steepness reads identically, and no amount of splat tuning
        // fixes that -- there is nothing else to blend TO. Eight buys a regional grass split,
        // meadow, dirt, and a separate summit rock, which is what makes the ground read as
        // country rather than as a gradient. Revisit if the mobile frame budget bites; the
        // cut line is layers 3, 4 and 5 (the variation layers), not the structural ones.
        //
        // Sourced from Cartoon_Texture_Pack -- 2048x2048 basecolor and normal per set, already
        // imported with the normals flagged as normal maps and the basecolors as sRGB. The one
        // exception is the cliff, which comes from Free Island Collection; see layer 6.
        //
        // The palette is still a seabed-to-summit progression, now with variation inside the
        // middle of it:
        //   0 sand     1 grass   2 grass (olive tint)   3 meadow
        //   4 meadow (lush tint)     5 dirt   6 cliff   7 summit rock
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
        private const string kCartoon = "Assets/Cartoon_Texture_Pack";

        private static readonly LayerSource[] kLayerSources =
        {
            // 0 Sand. Beach, waterline and seabed all at once, and the fallback when no rule
            //   claims a cell -- an unclaimed cell is always somewhere out in the water.
            //
            //   The pack ships a separate SAND_Underwater set and it had its own layer here
            //   for one iteration. Measured, its basecolor averages rgb(226,191,133) against
            //   the beach's rgb(226,191,133) -- the same tone, differing only in the shell and
            //   ripple detail. Under an opaque ocean plane, at 0.1% of land area, that bought
            //   nothing and cost a slot out of eight. Spent on the basin instead.
            new LayerSource
            {
                Name = "Layer_Island_Sand",
                Diffuse = $"{kCartoon}/SAND/SAND_Beach/Textures/Sand_Beach_Base_Basecolor.png",
                Normal = $"{kCartoon}/SAND/SAND_Beach/Textures/Sand_Beach_Base_Normal.png",
                Tile = new Vector2(12f, 12f)
            },

            // 1 The vegetated interior.
            new LayerSource
            {
                Name = "Layer_Island_Grass",
                Diffuse = $"{kCartoon}/GRASS/GRASS_Dense/GRASS_Dense_Tint_01/Textures/Grass_Dense_Tint_01_Base_Basecolor_A.png",
                Normal = $"{kCartoon}/GRASS/GRASS_Dense/GRASS_Dense_Tint_01/Textures/Grass_Dense_Tint_01_Base_Normal.png",
                Tile = new Vector2(9f, 9f)
            },

            // 2 The same grass in the pack's second tint -- an olive against the first's green
            //   (hue 75 against 115, measured). Split off by the broad ~450m noise field, so it
            //   reads as two climates meeting along one soft seam rather than as speckle.
            new LayerSource
            {
                Name = "Layer_Island_GrassDry",
                Diffuse = $"{kCartoon}/GRASS/GRASS_Dense/GRASS_Dense_Tint_02/Textures/Grass_Dense_Tint_02_Base_Basecolor_A.png",
                Normal = $"{kCartoon}/GRASS/GRASS_Dense/GRASS_Dense_Tint_02/Textures/Grass_Dense_Tint_02_Base_Normal.png",
                Tile = new Vector2(10f, 10f)
            },

            // 3 Flowering meadow for the dry climate, and
            // 4 the lusher tint for the green one. Both confined to flat low ground so they
            //   read as clearings in the basin rather than as a wash over every valley floor.
            //   Keyed to the SAME field that splits the grass, so a clearing always matches the
            //   country around it instead of cutting across the seam.
            new LayerSource
            {
                Name = "Layer_Island_Meadow",
                Diffuse = $"{kCartoon}/GRASS/GRASS_Flower/GRASS_Flower_Tint_01/Texture/Grass_Flower_Tint_01_Base_Basecolor.png",
                Normal = $"{kCartoon}/GRASS/GRASS_Flower/GRASS_Flower_Tint_01/Texture/Grass_Flower_Tint_01_Base_Normal.png",
                Tile = new Vector2(8f, 8f)
            },

            new LayerSource
            {
                Name = "Layer_Island_MeadowLush",
                Diffuse = $"{kCartoon}/GRASS/GRASS_Flower/GRASS_Flower_Tint_02/Texture/Grass_Flower_Tint_02_Base_Basecolor.png",
                Normal = $"{kCartoon}/GRASS/GRASS_Flower/GRASS_Flower_Tint_02/Texture/Grass_Flower_Tint_02_Base_Normal.png",
                Tile = new Vector2(8f, 8f)
            },

            // 5 Dirt. Takes over the transition role the mossy rock layer used to hold: it is
            //   what stops grass meeting cliff along a hard line, wrapping every cliff foot
            //   and climbing the shoulders.
            new LayerSource
            {
                Name = "Layer_Island_Dirt",
                Diffuse = $"{kCartoon}/DIRT/Dirt_Path/Textures/Dirt_Path_Basecolor.png",
                Normal = $"{kCartoon}/DIRT/Dirt_Path/Textures/Dirt_Path_Normal.png",
                Tile = new Vector2(11f, 11f)
            },

            // 6 Cliff faces below the treeline.
            //
            //   The one layer NOT from the cartoon pack. That pack's cliff is a drawn cobble:
            //   rocks painted into the texture at a fixed size, so the tile length sets how big
            //   they read in world space and there is no setting that is right at both a
            //   dragon's altitude and on approach. At 40 they were 10 m slabs and the cliffs
            //   looked paved; at 12 they were boulder-sized but the repeat showed.
            //
            //   Cliff_2 is a photographic strata rock, which does not have that problem -- the
            //   tile length changes how coarse the grain is, not how big drawn objects are, so
            //   there is a setting that works rather than a compromise.
            //
            //   35, NOT the 150 the Free Island Collection demo uses for this same texture.
            //   Tried at 150 first, because that demo is the look this was picked off, and it
            //   came out a featureless smear -- which is exactly what the old note in this file
            //   predicted. Swept 150 / 70 / 35 / 18 against the real landform and looked at
            //   each: 150 and 70 have no surface at all at altitude, 18 starts showing the
            //   repeat, 35 holds grain without one.
            //
            //   Why the demo can afford 150 and this cannot: strata banding is carried by the
            //   GEOMETRY under it. The demo's mountain is crags and gullies, so a stretched
            //   texture catches on the relief; this landform is smooth domes, so the same
            //   stretch has nothing to catch on. The remaining gap between this and the
            //   reference is the heightmap, not the texture -- no tile value closes it.
            new LayerSource
            {
                Name = "Layer_Island_Cliff",
                Diffuse = $"{kIslandTextures}/Cliff_2/Cliff_2_Diffuse.tif",
                Normal = $"{kIslandTextures}/Cliff_2/Cliff_2_Normal.png",
                Tile = new Vector2(35f, 35f)
            },

            // 7 Summit rock. The darker volcanic set takes over from the cliff layer above the
            //   treeline, so the peaks and the caldera rim read as a different geology from
            //   the crags below them rather than as more of the same grey.
            new LayerSource
            {
                Name = "Layer_Island_Summit",
                Diffuse = $"{kCartoon}/ROCKS/ROCKS_Volcanic/Textures/Rock_Volcanic_A_Basecolor.png",
                Normal = $"{kCartoon}/ROCKS/ROCKS_Volcanic/Textures/Rock_Volcanic_A_Normal.png",
                Tile = new Vector2(10f, 10f)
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
        /// Finds the island's own terrain, and refuses to return anything else.
        ///
        /// This used to be a bare FindFirstObjectByType&lt;Terrain&gt;(), which means "whatever
        /// terrain happens to be in the scene that is open right now". Open one of the asset
        /// packs' demo scenes to look at a texture, run this by habit, and it repaints THEIR
        /// terrain -- silently, because a terrain is a terrain. Matching on the terrain data
        /// asset makes the wrong target impossible rather than unlikely.
        /// </summary>
        private static Terrain FindIslandTerrain()
        {
            string wanted = $"{kAssetFolder}/Island_TerrainData.asset";

            foreach (Terrain t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                if (t.terrainData != null && AssetDatabase.GetAssetPath(t.terrainData) == wanted)
                {
                    return t;
                }
            }

            Debug.LogWarning($"The island terrain ({wanted}) is not in any open scene, so nothing " +
                             "was touched. Open Island_2km and run this again.");
            return null;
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

            // TREES.
            //
            // treeBillboardDistance was 260, which read as "trees billboard past 260m" and did
            // nothing at all. Unity only billboards trees that ship a BillboardAsset -- that is
            // a SpeedTree feature. These are Polytope prefabs with a plain LODGroup, and none
            // of the eight prototypes has a BillboardRenderer, so the setting was inert and
            // every tree inside treeDistance was drawn as a mesh. Parked at treeDistance so it
            // cannot be misread as doing something again.
            //
            // That left treeDistance carrying the whole cost, and it was at 2000 on a 2.8km
            // terrain -- effectively "draw the entire island's trees, always". Counted from a
            // representative flying viewpoint:
            //
            //     2000m -> 23,857 trees (95% of the island)
            //     1200m -> 16,324 (65%)
            //      800m ->  8,047 (32%)
            //      500m ->  3,717 (15%)
            //
            // 800 cuts the tree load roughly 3x for the trees that were smallest on screen.
            // The prototypes only carry 2 LODs, so there is no cheaper tier to fall through
            // to -- distance is the only lever until the landmark impostor layer lands
            // (GDD 11.2, decision 19), which is where distant silhouettes are supposed to
            // come from anyway. Revisit this number then.
            terrain.treeDistance = 800f;
            terrain.treeBillboardDistance = 800f;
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

                // ConstantOnly, never DiffuseAlphaChannel. These diffuse maps carry a fully opaque
                // alpha channel, so reading smoothness from it yields 1.0 -- a mirror. Ground
                // is not shiny; it is 0.
                layer.smoothnessSource = TerrainLayerSmoothnessSource.ConstantOnly;
                layer.smoothness = 0f;
                layer.metallic = 0f;

                EditorUtility.SetDirty(layer);
                list.Add(layer);
            }

            // ApplySplatmap writes w[0]..w[7] against fixed roles, so a layer that failed to
            // load would not just be missing -- it would slide every layer after it up one
            // index and paint cliff rock onto the beach. Refuse rather than paint nonsense.
            if (list.Count != kLayerSources.Length)
            {
                Debug.LogError($"Resolved {list.Count} of {kLayerSources.Length} ground layers. " +
                               "The splat rules are bound to layer order, so nothing was painted. " +
                               "Fix the missing texture paths above and run this again.");
                return System.Array.Empty<TerrainLayer>();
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
            Terrain terrain = FindIslandTerrain();
            if (terrain == null)
            {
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
        /// Paints ground by altitude and steepness across the eight-layer palette:
        /// 0 sand, 1 grass, 2 grass (olive tint), 3 meadow, 4 meadow (lush tint),
        /// 5 dirt, 6 cliff, 7 summit rock.
        ///
        /// Heights and slopes are sampled from the authored landform rather than from the live
        /// terrain, exactly as the original build does -- so a cell painted here lands where
        /// the generator put the geometry. Hand SCULPTING the terrain will drift the paint off
        /// the shape; hand PAINTING will not, because this never reads the splatmap back.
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

                    // Sand hugs the waterline and carries the whole seabed. Sea level is
                    // world Y = 0, and this ramp is already saturated below it.
                    float sand = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(2f, 26f + edge, height));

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
                    // Values swept against the real landform rather than guessed. Because
                    // SmoothStep is far more conservative than the raw percentile suggests, a
                    // start at p75 still yielded only 7.6% rock; these land it near a quarter
                    // of land area. Deliberately short of the reference island's rock-dominated
                    // look -- this island carries 29k trees and GDD 7 calls for a jungle basin.
                    float rock = Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(0.42f, 1.55f, steep + ((fine - 0.5f) * 0.40f)));

                    // Summits go bare above the treeline.
                    float alpine = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(300f + edge, 420f, height));

                    // HIGH COUNTRY BREAKUP.
                    //
                    // The peaks read bald, and the reason is structural rather than a bad
                    // number: above the treeline `bare` saturates to ~1 and the only thing
                    // still varying is a smooth altitude ramp, so a summit came out as one
                    // uninterrupted wash of rock from shoulder to top. Nothing was wrong with
                    // it -- there was simply nothing in it.
                    //
                    // A fourth field, sitting between `patch` and `fine` in scale, drives the
                    // three things that break it up.
                    float alpNoise = Mathf.PerlinNoise((worldX * 0.0105f) + 41.3f,
                                                       (worldZ * 0.0105f) + 77.5f); // ~95m

                    // How far into high country a cell is. Kept separate from `alpine` so
                    // scree and tufts can start on the shoulders, well below the treeline --
                    // tying them to the same ramp would just draw a second contour.
                    float highland = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(130f, 250f, height));

                    // Perlin almost never reaches 0 or 1 -- in practice it lives around 0.5,
                    // roughly 0.30..0.70. Thresholding it raw (and then running the result
                    // through SmoothStep, which crushes small values further) is why the first
                    // attempt at this moved the summit layer by about one percent. These two
                    // remaps stretch the range the noise ACTUALLY occupies out to a full 0..1,
                    // and everything below keys off them rather than off the raw fields.
                    float alpBand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.40f, 0.62f, alpNoise));
                    float tuftBand = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.42f, 0.64f, patch));

                    // Ground gentle enough that loose material and soil stay put -- but not a
                    // hard gate. Scree really does collect on benches rather than faces, and
                    // the first attempt modelled that honestly with a pure shelf term. The
                    // trouble is that the bald ground IS the steep ground: where cliff runs to
                    // 50% of a band, shelf has already fallen to ~0.1, so the breakup landed
                    // everywhere except the places that needed it. The floor lets faces take a
                    // share while benches still take most.
                    float shelf = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.45f, 1.15f, steep));
                    float bench = 0.30f + (0.70f * shelf);

                    // Scree and soil gathering in the hollows and along the benches.
                    float scree = alpBand * bench * highland;

                    // Grass hanging on in sheltered spots, thinning towards the summit so the
                    // very top still goes properly bare. Keyed to `patch` rather than
                    // `alpNoise` so tufts and scree do not land in the same places, and to the
                    // strict shelf, because soil deep enough to hold grass really does need a
                    // bench.
                    float tuft = tuftBand * shelf * highland
                                 * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(340f, 450f, height));

                    // Dirt is the transition, and it has to be broad or grass meets rock along
                    // a line -- but only that. The mossy rock this replaces was a green-grey,
                    // so it could run from p25 of the slope range and still read as vegetated
                    // ground; Dirt_Path is a pale tan, and at that coverage it turned the whole
                    // dome bald and sandy. Rendered and looked at: the ramp below starts high
                    // enough that dirt hugs cliff feet and erosion lines instead of carpeting
                    // every shoulder, which hands the mid-slopes back to the grass.
                    float dirtSlope = Mathf.SmoothStep(0f, 1f,
                        Mathf.InverseLerp(0.55f, 1.35f, steep + ((fine - 0.5f) * 0.30f)));
                    float dirtHeight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(210f + edge, 400f, height));
                    float dirt = Mathf.Clamp01(Mathf.Max(dirtSlope, dirtHeight * 0.55f)
                                               + ((broad - 0.5f) * 0.20f));

                    // Whatever the shoreline and the rock have not already claimed.
                    float open = Mathf.Clamp01(1f - sand - rock - (alpine * 0.75f));

                    // Which of the two grass tints this part of the island belongs to. Driven
                    // by the broad field alone, so the split is regional -- one soft seam across
                    // the island, not two greens speckled through each other.
                    float tint = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.44f, 0.60f, broad));

                    // Meadow wants flat, low, and away from the rock -- clearings in the basin.
                    // The patch field gates it so it lands as a handful of distinct fields
                    // rather than a wash over every valley floor.
                    float meadow = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.50f, 0.74f, patch))
                                   * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.30f, 0.80f, steep))
                                   * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(60f, 190f, height));

                    // Grass, dirt and meadow share whatever open ground is left, in that order
                    // of precedence: dirt first because it is a landform feature, meadow second
                    // because it is a surface treatment on ground that is already grass.
                    float vegetated = open * (1f - dirt);
                    float grass = vegetated * (1f - meadow);

                    // 0 sand, 1 grass, 2 grass olive, 3 meadow, 4 meadow lush,
                    // 5 dirt, 6 cliff, 7 summit rock.
                    float clearing = vegetated * meadow;

                    w[0] = sand;
                    w[1] = grass * (1f - tint);
                    w[2] = grass * tint;
                    w[3] = clearing * (1f - tint);
                    w[4] = clearing * tint;
                    w[5] = open * dirt;

                    // Hand part of the bare rock over to scree and tufts. Taken FROM the rock
                    // rather than added alongside it, so the peaks gain variety without the
                    // island quietly losing a quarter of its geology to the normalise below.
                    float bare = rock + (alpine * 0.75f);

                    float screeTake = bare * scree * 0.85f;
                    float tuftTake = bare * tuft * 0.60f;
                    bare = Mathf.Max(0f, bare - screeTake - tuftTake);

                    w[5] += screeTake;
                    w[1] += tuftTake * (1f - tint);
                    w[2] += tuftTake * tint;

                    // The rock splits by altitude: crags below the treeline stay cliff grey,
                    // everything above turns over to the darker volcanic set, so a peak is not
                    // just more of the same stone as its own foot.
                    //
                    // The handover is deliberately NOT a clean contour. Perturbing it by the
                    // same field that drives the scree interleaves the two rocks in patches,
                    // and that interleaving is most of what stops a summit reading as one
                    // flat sheet.
                    // Weighted hard, and for a reason that is about tone rather than about
                    // geology. Measured, Dirt is rgb(141,115,87) and Cliff_2 is rgb(128,124,114)
                    // -- close enough that mixing them in any ratio still reads as one tan
                    // sheet, which is why an earlier pass produced a convincing spread of
                    // NUMBERS across the high bands and no visible change at all. Summit rock
                    // is rgb(69,71,79). It is the only high-contrast ground in the palette, so
                    // it is the layer that actually does the breaking up.
                    float summitMix = Mathf.Clamp01(alpine + (alpBand * 0.95f * highland));

                    w[6] = bare * (1f - summitMix);
                    w[7] = bare * summitMix;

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
                    // GrassBillboard, not Grass. These prototypes are TEXTURES, not meshes,
                    // and the billboard mode is the one built for that -- it is also what the
                    // demo this palette came from uses. Grass mode with a texture prototype
                    // renders a fixed quad that turns edge-on to the camera, which is the
                    // other half of why the cover read as thin here and lush there.
                    renderMode = DetailRenderMode.GrassBillboard,
                    useInstancing = false,
                    minWidth = 0.6f,
                    maxWidth = 1.1f,
                    minHeight = 0.5f,
                    maxHeight = 1.0f,
                    noiseSpread = 0.14f,
                    healthyColor = Color.white,
                    dryColor = new Color(0.82f, 0.80f, 0.58f)
                },
                new DetailPrototype
                {
                    prototypeTexture = grassB,
                    renderMode = DetailRenderMode.GrassBillboard,
                    useInstancing = false,
                    minWidth = 0.4f,
                    maxWidth = 0.85f,
                    minHeight = 0.4f,
                    maxHeight = 0.85f,
                    noiseSpread = 0.10f,
                    healthyColor = Color.white,
                    dryColor = new Color(0.86f, 0.84f, 0.62f)
                }
            };

            // SetDetailResolution wipes detail data, so it has to happen before the layers are
            // written -- and it has to happen at all, or a terrain built at the old resolution
            // rejects the arrays below as the wrong size.
            if (data.detailWidth != kDetailRes)
            {
                data.SetDetailResolution(kDetailRes, 32);
            }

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
                    //
                    // Both limits widened to follow where the splatmap actually puts grass,
                    // which is the real rule: ground cover that stops before the green does
                    // leaves a band of bare texture with no grass standing on it. The splat
                    // still carries ~27% grass in the 240-300m band, and its dirt ramp does
                    // not start until steepness 0.55 -- so cutting grass off AT 0.55 stopped
                    // it exactly where the ground was still green.
                    if (height < 8f || height > 300f || Steepness(worldX, worldZ) > 0.85f)
                    {
                        continue;
                    }

                    // Clumped by the same noise the splatmap uses, so the grass agrees with
                    // the ground texture underneath instead of speckling evenly over rock.
                    float clump = Mathf.PerlinNoise((worldX * 0.0060f) + 13.8f,
                                                    (worldZ * 0.0060f) + 62.1f);

                    // Densities raised towards the demo's, which peaks at 14 per cell against
                    // the 6-9 here. Measured per square metre -- the only fair comparison,
                    // since the two terrains differ in both size and detail resolution -- the
                    // demo runs 1.985 instances/m2 and this ran 0.225. Nearly 9x thinner.
                    dense[y, x] = Random.Range(5, 14);
                    if (clump > 0.55f)
                    {
                        sparse[y, x] = Random.Range(3, 10);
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
