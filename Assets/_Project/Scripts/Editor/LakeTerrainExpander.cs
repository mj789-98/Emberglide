using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Expands the Lake_Playtest scene (a copy of the Toon Fantasy Nature Demo_Scene_Lake_2)
    /// from its single 800x800m terrain tile to a 3x3 grid, ~2.4km across.
    ///
    /// Two things make this safe and seamless:
    ///  - The pack terrain's borders are flat at 0m (verified), so new tiles only need to be
    ///    0m at the seam -- no edge stitching required.
    ///  - All outer tiles sample ONE world-space noise field, so tile-to-tile borders agree
    ///    by construction: both sides evaluate the same function at the same world position.
    ///
    /// The center tile's TerrainData lives inside the pack folder, which is gitignored and
    /// shared with every pack demo scene. Before touching anything, the data is copied into
    /// _Project and the scene is re-pointed at the copy; otherwise terrain edits would be
    /// uncommittable and would leak into the pack's demos.
    ///
    /// Outer tiles are deliberately cheaper than the core in everything except heightmap
    /// resolution (neighbouring requires it to match): no detail (grass) meshes, and trees
    /// on the terrain tree system (instanced) rather than as GameObjects -- the core scene
    /// already carries ~27k grass GameObjects.
    /// Re-running the menu item skips tiles that already exist.
    /// </summary>
    public static class LakeTerrainExpander
    {
        private const string kFolder = "Assets/_Project/Art/Environment/LakeTerrain";
        private const string kCenterCopy = kFolder + "/Lake_Center_TerrainData.asset";
        private const string kPackPrefix = "Assets/Toon Fantasy Nature";
        private const string kRingRootName = "TerrainRing";

        // Outer tiles match the core's heightmap resolution: Unity refuses to neighbour tiles
        // whose resolutions differ ("different heightmap resolution. Stop neighboring."),
        // and un-neighboured borders can crack open at LOD boundaries. The memory cost of
        // 1025 on the ring is acceptable for a playtest scene.
        private const int kOuterHeightmapRes = 1025;
        // MUST match the core's 2048. At 1024 the splat texel density halved exactly at the
        // border, and that density change is visible as a hard line even when the blend weights
        // either side are similar.
        private const int kOuterAlphamapRes = 2048;

        // Distance over which the ring's procedural splat fades into the core's own edge
        // weights, so the two paintings meet rather than butt together.
        private const float kSplatBlend = 130f;

        // Rolling hills close in. The core tile ranges 0-40m, so these stay well under it --
        // the authored island should keep reading as the landmark near the seam.
        private const float kHillAmplitude = 14f;
        private const float kEdgeRamp = 150f;

        // Mountains sit further out and go well above the core, so the island reads as a bowl
        // ringed by higher ground. Held back kMountainStart metres from the core edge and ramped
        // over kMountainRamp, so nothing steep ever crowds the seam.
        //
        // HeightAt still clamps against the tile's own size.y (kRingHeightScale below), because
        // the heightmap is normalised and anything at or over that clips into a flat mesa top.
        private const float kMountainAmplitude = 205f;
        private const float kMountainStart = 170f;
        private const float kMountainRamp = 430f;

        // The ring tiles get a TALLER height range than the core's 100m. The heightmap is
        // normalised against size.y, so with the core's 100m any peak over that clipped into a
        // flat mesa -- 78m was the most that fit, which reads as dunes rather than mountains.
        // Differing size.y is safe across the seam because both sides are 0 there, so the world
        // heights still match exactly; only the vertical scale of the normalised map differs.
        private const float kRingHeightScale = 280f;

        // Wavelength of the grass blend, in metres. The first attempt used 120m, which painted
        // the ring in blotches the size of a football pitch instead of reading as ground texture.
        private const float kGrassNoiseScale = 38f;

        // Splat mix, measured off the core's own border band (55% Grass_1A / 43% Grass_2A / 2%
        // dirt) so the ring reads as the same ground rather than a flat wash of one texture.
        // The previous thresholds (0.58-0.78) sat outside Unity's PerlinNoise range, which
        // clusters around 0.3-0.7, so they almost never fired and every tile came out 100%
        // layer 0 -- the shade mismatch that prompted this pass.
        // A WIDE band on purpose. 0.42-0.58 is narrower than the noise's own spread, so almost
        // every sample lands fully at one end or the other and the two grasses separate into
        // hard-edged blobs -- it read as camouflage. Spanning the full range instead keeps the
        // blend mostly in the middle, which is what makes it look like one ground texture
        // varying rather than two fighting.
        private const float kGrassBlendLow = 0.28f;
        private const float kGrassBlendHigh = 0.72f;

        // Scattered vegetation per outer tile (terrain tree system, instanced).
        // Trees only: the pack's rocks don't use a Nature/Soft Occlusion shader, so as
        // terrain trees they would billboard incorrectly at distance -- Unity warns about
        // exactly that. Rocks belong in a GameObject scatter if they are ever wanted here.
        private const int kTreesPerTile = 60;

        private static readonly string[] kTreePrefabs =
        {
            "Assets/Toon Fantasy Nature/Prefabs/Vegetation/Trees/TFF_Aspen_Tree_01A.prefab",
            "Assets/Toon Fantasy Nature/Prefabs/Vegetation/Trees/TFF_Aspen_Tree_02A.prefab",
        };

        [MenuItem("Emberglide/Playtest/Expand Lake Terrain (3x3)", priority = 90)]
        public static void Expand()
        {
            var center = FindCenterTerrain();
            if (center == null)
            {
                Debug.LogError("LakeTerrainExpander: no center Terrain in the open scene. Open Lake_Playtest first.");
                return;
            }

            EnsureFolder(kFolder);
            TerrainData centerData = DetachCenterFromPack(center);
            Vector3 centerPos = center.GetPosition();
            Vector3 tileSize = centerData.size;

            // Read the core's splat ONCE. Every ring tile blends into it near the seam, and
            // re-reading a 2048x2048x8 alphamap per tile would be gigabytes of churn.
            int coreRes = centerData.alphamapResolution;
            float[,,] coreSplat = centerData.GetAlphamaps(0, 0, coreRes, coreRes);

            Transform ringRoot = GetOrCreateRingRoot();
            var grid = new Dictionary<Vector2Int, Terrain>();
            grid[Vector2Int.zero] = center;

            int created = 0;
            for (int dx = -1; dx <= 1; dx++)
            {
                for (int dz = -1; dz <= 1; dz++)
                {
                    if (dx == 0 && dz == 0)
                    {
                        continue;
                    }

                    var key = new Vector2Int(dx, dz);
                    string tileName = TileName(dx, dz);
                    var existing = ringRoot.Find(tileName);
                    if (existing != null)
                    {
                        var t = existing.GetComponent<Terrain>();
                        if (t != null)
                        {
                            grid[key] = t;
                            continue;
                        }
                    }

                    grid[key] = CreateTile(center, centerData, coreSplat, ringRoot, tileName,
                        centerPos + new Vector3(dx * tileSize.x, 0f, dz * tileSize.z), dx, dz);
                    created++;
                }
            }

            // Neighbour links make LOD and normals continuous across borders. Heights already
            // match exactly; this is about rendering, not geometry.
            foreach (var kv in grid)
            {
                Terrain left, top, right, bottom;
                grid.TryGetValue(kv.Key + Vector2Int.left, out left);
                grid.TryGetValue(kv.Key + Vector2Int.up, out top);
                grid.TryGetValue(kv.Key + Vector2Int.right, out right);
                grid.TryGetValue(kv.Key + Vector2Int.down, out bottom);
                kv.Value.SetNeighbors(left, top, right, bottom);
            }

            // Flush the height and splat writes. Without this they live only in memory and are
            // lost on the next reload, which is easy to miss because the scene view looks right
            // until you reopen it.
            AssetDatabase.SaveAssets();

            EditorSceneManager.MarkSceneDirty(center.gameObject.scene);
            Debug.Log($"LakeTerrainExpander: {created} tile(s) created, world is now {tileSize.x * 3:F0}x{tileSize.z * 3:F0}m. " +
                      "Save the scene to keep it.");
        }

        /// <summary>
        /// The scene ships pointing at the pack's TerrainData. Copy it into _Project and
        /// re-wire both Terrain and TerrainCollider, once. Returns the data the scene now
        /// uses -- the copy, or the original if it was already detached.
        /// </summary>
        private static TerrainData DetachCenterFromPack(Terrain center)
        {
            TerrainData data = center.terrainData;
            string path = AssetDatabase.GetAssetPath(data);

            if (!path.StartsWith(kPackPrefix))
            {
                return data;
            }

            if (!AssetDatabase.CopyAsset(path, kCenterCopy))
            {
                Debug.LogError("LakeTerrainExpander: failed to copy " + path + " to " + kCenterCopy);
                return data;
            }

            var copy = AssetDatabase.LoadAssetAtPath<TerrainData>(kCenterCopy);
            center.terrainData = copy;

            var collider = center.GetComponent<TerrainCollider>();
            if (collider != null)
            {
                collider.terrainData = copy;
            }

            Debug.Log("LakeTerrainExpander: center terrain data copied out of the pack to " + kCenterCopy
                      + " -- terrain edits are now yours, committable, and no longer leak into pack demos.");
            return copy;
        }

        private static Terrain CreateTile(Terrain center, TerrainData centerData, float[,,] coreSplat,
                                          Transform ringRoot,
                                          string tileName, Vector3 worldPos, int dx, int dz)
        {
            var data = new TerrainData
            {
                heightmapResolution = kOuterHeightmapRes,
                alphamapResolution = kOuterAlphamapRes,
                // X and Z must match the core exactly or the tiles will not abut. Only the
                // vertical range differs, giving the mountains room above the core's 100m.
                size = new Vector3(centerData.size.x, kRingHeightScale, centerData.size.z),
            };
            data.terrainLayers = centerData.terrainLayers;

            // Create the asset BEFORE writing heights and splat. A TerrainData that is not yet
            // an asset keeps its alphamap in a texture that has nowhere to serialise to, so
            // SetAlphamaps silently does not stick -- every tile came back 100% layer 0 while
            // the heights, which are stored differently, persisted fine. That mismatch is what
            // made the ring a flat single-texture wash.
            AssetDatabase.CreateAsset(data, $"{kFolder}/{tileName}.asset");

            // Flush before writing. CreateAsset alone leaves the asset half-born: the alphamap
            // and tree arrays have nowhere on disk to live yet, so SetAlphamaps/SetTreeInstances
            // silently no-op while SetHeights, stored differently, appears to work. That split
            // is what produced tiles with correct mountains but a 100%-one-texture splat and no
            // trees. A save per tile is slow but it is the only ordering that holds.
            AssetDatabase.SaveAssets();

            Rect centerRect = WorldRect(center.GetPosition(), centerData.size);
            ApplyHeights(data, worldPos, centerRect);
            ApplySplat(data, worldPos, centerData, center.GetPosition(), coreSplat);
            ScatterVegetation(data, dx, dz);

            EditorUtility.SetDirty(data);
            AssetDatabase.SaveAssets();

            var go = new GameObject(tileName, typeof(Terrain), typeof(TerrainCollider));
            Undo.RegisterCreatedObjectUndo(go, "Create terrain tile");
            go.transform.SetParent(ringRoot, false);
            go.transform.position = worldPos;
            go.layer = center.gameObject.layer;

            var terrain = go.GetComponent<Terrain>();
            terrain.terrainData = data;
            go.GetComponent<TerrainCollider>().terrainData = data;

            terrain.drawInstanced = true;
            // Default billboard distance of 50m pops badly from the air; push it out.
            terrain.treeDistance = 2500f;
            terrain.treeBillboardDistance = 250f;
            terrain.treeCrossFadeLength = 80f;

            return terrain;
        }

        /// <summary>
        /// Heights come from one world-space noise field multiplied by a falloff that is zero
        /// inside the core tile and ramps up over kEdgeRamp metres. Continuity across tile
        /// borders is structural: neighbours sample the same world positions on shared edges.
        /// </summary>
        private static void ApplyHeights(TerrainData data, Vector3 tileOrigin, Rect centerRect)
        {
            int res = data.heightmapResolution;
            var heights = new float[res, res];
            Vector3 size = data.size;

            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float wx = tileOrigin.x + x * size.x / (res - 1);
                    float wz = tileOrigin.z + z * size.z / (res - 1);
                    heights[z, x] = HeightAt(wx, wz, centerRect, size.y);
                }
            }

            data.SetHeights(0, 0, heights);
        }

        private static float HeightAt(float wx, float wz, Rect centerRect, float heightScale)
        {
            float dist = DistanceOutside(centerRect, wx, wz);

            // --- Rolling hills, starting just outside the core ---
            float hillFall = SmoothFade(Mathf.Clamp01(dist / kEdgeRamp));
            float p1 = Mathf.PerlinNoise(wx / 280f + 31.7f, wz / 280f + 11.3f);
            float p2 = Mathf.PerlinNoise(wx / 90f + 57.1f, wz / 90f + 83.7f);
            float n = (p1 * 0.7f + p2 * 0.3f) * 2f - 1f; // [-1, 1]

            // Negative dips clamp to a flat valley floor: plains and crests, not pits.
            float hills = Mathf.Max(0f, n) * kHillAmplitude * hillFall;

            // --- Mountains, further out ---
            float mountFall = SmoothFade(Mathf.Clamp01((dist - kMountainStart) / kMountainRamp));

            // A slow mask decides WHERE mountains happen, so the ring is ranges and open ground
            // rather than uniform lumpiness -- that is what gives small ones and big ones.
            float mask = Smoothstep(0.44f, 0.64f, Mathf.PerlinNoise(wx / 900f + 5.9f, wz / 900f + 17.2f));

            // Ridged noise: folding Perlin about its midpoint turns smooth blobs into creased
            // ridge lines, which is what reads as a mountain rather than a dune. Squaring
            // sharpens the crests and flattens the ground between them.
            float r1 = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(wx / 310f + 2.3f, wz / 310f + 7.7f) - 1f);
            float r2 = 1f - Mathf.Abs(2f * Mathf.PerlinNoise(wx / 128f + 19.1f, wz / 128f + 3.3f) - 1f);
            float ridge = r1 * 0.72f + r2 * 0.28f;
            ridge *= ridge;

            float mountains = ridge * mask * kMountainAmplitude * mountFall;

            // Clamp under size.y. The heightmap is normalised, so anything at or above the tile
            // height clips to a flat mesa top instead of a peak.
            return Mathf.Min(hills + mountains, heightScale * 0.97f) / heightScale;
        }

        /// <summary>Smoothstep on an already-normalised 0..1 value.</summary>
        private static float SmoothFade(float t)
        {
            return t * t * (3f - 2f * t);
        }

        /// <summary>
        /// Base grass with patches of the pack's second grass and bare earth, again from
        /// world-space noise so patterns flow across borders. Indices match the shared
        /// terrainLayers array: 0 = Grass_1A, 1 = Grass_2A, 2 = Earth_1A.
        /// </summary>
        private static void ApplySplat(TerrainData data, Vector3 tileOrigin,
                                       TerrainData coreData, Vector3 corePos, float[,,] coreSplat)
        {
            int res = data.alphamapResolution;
            int layerCount = data.terrainLayers.Length;
            var splat = new float[res, res, layerCount];
            Vector3 size = data.size;

            int coreRes = coreSplat.GetLength(0);
            Rect coreRect = WorldRect(corePos, coreData.size);

            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float u = (float)x / (res - 1);
                    float v = (float)z / (res - 1);
                    float wx = tileOrigin.x + u * size.x;
                    float wz = tileOrigin.z + v * size.z;

                    // GetSteepness takes NORMALISED tile coordinates and returns degrees.
                    float steep = data.GetSteepness(u, v) / 90f;

                    // Two grasses in roughly the core's own 55/43 proportion. Thresholds sit
                    // inside PerlinNoise's real spread so the blend actually varies.
                    // Two octaves: one broad drift, one fine break-up. A single octave at one
                    // wavelength gives a regular, repeating pattern the eye picks out instantly.
                    float g = Mathf.PerlinNoise(wx / kGrassNoiseScale + 3.1f, wz / kGrassNoiseScale + 9.4f) * 0.65f
                            + Mathf.PerlinNoise(wx / (kGrassNoiseScale * 0.31f) + 61.7f,
                                                wz / (kGrassNoiseScale * 0.31f) + 24.5f) * 0.35f;
                    float grass2 = Smoothstep(kGrassBlendLow, kGrassBlendHigh, g);

                    // Mountain faces get earth and dirt. Without this the new peaks would be
                    // grass all the way up, which reads as green pyramids.
                    float earth = Smoothstep(0.22f, 0.46f, steep);
                    float scree = Smoothstep(0.42f, 0.68f, steep);

                    // Break the dirt band up so it is not a clean contour line.
                    float patch = Mathf.PerlinNoise(wx / 60f + 41.3f, wz / 60f + 27.9f);
                    earth *= Mathf.Lerp(0.6f, 1f, patch);

                    float wScree = scree;
                    float wEarth = Mathf.Max(0f, earth - scree);
                    float grassLeft = Mathf.Max(0f, 1f - wScree - wEarth);

                    splat[z, x, 0] = grassLeft * (1f - grass2);
                    if (layerCount > 1) splat[z, x, 1] = grassLeft * grass2;
                    if (layerCount > 4) splat[z, x, 4] = wScree;   // Earth_3A on the steepest
                    if (layerCount > 5) splat[z, x, 5] = wEarth;   // Dirt_1A on the shoulders

                    // --- Seam blend ---
                    // Near the core, fade the procedural mix into whatever the CORE actually
                    // has along its edge. Matching an average is not enough: the core's paint
                    // varies along the border, so a constant mix still meets it as a line. This
                    // samples the core's own weights at the nearest point on its boundary and
                    // carries them outward, so the two paintings agree exactly at the seam.
                    float toCore = DistanceOutside(coreRect, wx, wz);
                    if (toCore < kSplatBlend)
                    {
                        float k = 1f - Smoothstep(0f, kSplatBlend, toCore); // 1 at the seam

                        // Nearest point on the core, clamped into its interior by half a texel
                        // so the lookup never lands outside the alphamap.
                        float inset = coreData.size.x / coreRes * 0.5f;
                        float cx = Mathf.Clamp(wx, coreRect.xMin + inset, coreRect.xMax - inset);
                        float cz = Mathf.Clamp(wz, coreRect.yMin + inset, coreRect.yMax - inset);

                        int ax = Mathf.Clamp((int)((cx - corePos.x) / coreData.size.x * (coreRes - 1)), 0, coreRes - 1);
                        int az = Mathf.Clamp((int)((cz - corePos.z) / coreData.size.z * (coreRes - 1)), 0, coreRes - 1);

                        int shared = Mathf.Min(layerCount, coreSplat.GetLength(2));
                        for (int l = 0; l < shared; l++)
                        {
                            splat[z, x, l] = Mathf.Lerp(splat[z, x, l], coreSplat[az, ax, l], k);
                        }
                    }
                }
            }

            // Normalise: the seam lerp mixes two independently-normalised sets, and Unity
            // expects each texel's weights to sum to 1.
            for (int z = 0; z < res; z++)
            {
                for (int x = 0; x < res; x++)
                {
                    float sum = 0f;
                    for (int l = 0; l < layerCount; l++) sum += splat[z, x, l];

                    if (sum > 0.0001f)
                    {
                        for (int l = 0; l < layerCount; l++) splat[z, x, l] /= sum;
                    }
                    else
                    {
                        splat[z, x, 0] = 1f;
                    }
                }
            }

            data.SetAlphamaps(0, 0, splat);
        }

        /// <summary>
        /// Trees on the terrain tree system (GPU-instanced, billboarded past
        /// treeBillboardDistance) -- not GameObjects. Seeded per tile so a rebuild after
        /// deleting one tile reproduces that same tile.
        /// </summary>
        private static void ScatterVegetation(TerrainData data, int dx, int dz)
        {
            var prototypes = new List<TreePrototype>();
            var missing = new List<string>();

            foreach (string path in kTreePrefabs) AddPrototype(prototypes, path, missing);

            if (prototypes.Count == 0)
            {
                Debug.LogWarning("LakeTerrainExpander: no scatter prefabs found, tile stays bare: "
                                 + string.Join(", ", missing));
                return;
            }

            data.treePrototypes = prototypes.ToArray();

            var rng = new System.Random((dx + 2) * 1000 + (dz + 2));
            var instances = new List<TreeInstance>();

            AddInstances(data, instances, rng, kTreesPerTile, 0, prototypes.Count, 0.85f, 1.35f);

            data.SetTreeInstances(instances.ToArray(), true);
        }

        private static void AddPrototype(List<TreePrototype> prototypes, string path, List<string> missing)
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefab == null)
            {
                missing.Add(path);
                return;
            }

            prototypes.Add(new TreePrototype { prefab = prefab });
        }

        private static void AddInstances(TerrainData data, List<TreeInstance> instances, System.Random rng,
                                         int count, int firstPrototype, int endPrototype,
                                         float minScale, float maxScale)
        {
            if (endPrototype <= firstPrototype)
            {
                return;
            }

            int placed = 0;
            int attempts = 0;

            while (placed < count && attempts < count * 12)
            {
                attempts++;

                // 3% margin keeps canopies and colliders from hanging over tile borders.
                float nx = Mathf.Lerp(0.03f, 0.97f, (float)rng.NextDouble());
                float nz = Mathf.Lerp(0.03f, 0.97f, (float)rng.NextDouble());

                // Now that the ring has mountains, skip anything too steep: a tree planted on a
                // 40-degree face sticks out of it sideways, since terrain trees are always
                // planted vertically.
                if (data.GetSteepness(nx, nz) > 28f)
                {
                    continue;
                }

                placed++;
                float scale = Mathf.Lerp(minScale, maxScale, (float)rng.NextDouble());

                instances.Add(new TreeInstance
                {
                    position = new Vector3(nx, data.GetInterpolatedHeight(nx, nz) / data.size.y, nz),
                    prototypeIndex = rng.Next(firstPrototype, endPrototype),
                    widthScale = scale,
                    heightScale = scale,
                    rotation = (float)rng.NextDouble() * Mathf.PI * 2f,
                    color = Color.white,
                    lightmapColor = Color.white,
                });
            }
        }

        /// <summary>
        /// The core tile, identified by exclusion: once the ring exists, a blind
        /// FindAnyObjectByType could return a ring tile and build a second ring off it.
        /// The core is the terrain that is NOT parented under TerrainRing.
        /// </summary>
        private static Terrain FindCenterTerrain()
        {
            foreach (var t in Object.FindObjectsByType<Terrain>(FindObjectsSortMode.None))
            {
                if (t.transform.parent == null || t.transform.parent.name != kRingRootName)
                {
                    return t;
                }
            }

            return null;
        }

        private static Transform GetOrCreateRingRoot()
        {
            var existing = GameObject.Find(kRingRootName);
            if (existing != null)
            {
                return existing.transform;
            }

            var go = new GameObject(kRingRootName);
            Undo.RegisterCreatedObjectUndo(go, "Create terrain ring root");
            return go.transform;
        }

        private static string TileName(int dx, int dz)
        {
            return "TerrainRing_"
                   + (dz > 0 ? "N" : dz < 0 ? "S" : "")
                   + (dx > 0 ? "E" : dx < 0 ? "W" : "");
        }

        private static Rect WorldRect(Vector3 pos, Vector3 size)
        {
            return new Rect(pos.x, pos.z, size.x, size.z);
        }

        private static float DistanceOutside(Rect rect, float x, float z)
        {
            float dx = Mathf.Max(rect.xMin - x, 0f, x - rect.xMax);
            float dz = Mathf.Max(rect.yMin - z, 0f, z - rect.yMax);
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static float Smoothstep(float from, float to, float value)
        {
            float t = Mathf.Clamp01((value - from) / (to - from));
            return t * t * (3f - 2f * t);
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            AssetDatabase.CreateFolder(parent, System.IO.Path.GetFileName(path));
        }
    }
}
