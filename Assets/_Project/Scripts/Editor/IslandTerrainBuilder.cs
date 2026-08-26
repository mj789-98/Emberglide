using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace Emberglide.EditorTools
{
    /// <summary>
    /// Generates the island as authored mesh terrain (GDD 11.2 option A) at its real 2 km scale.
    ///
    /// This is a *starting point for hand sculpting*, not procedural generation — GDD 3 rules
    /// out procedural terrain, and rightly so. Nothing here runs at runtime: it emits a mesh
    /// asset you then shape by hand. The shape is authored, in code, to the GDD 7 region
    /// layout; the noise only breaks up straight edges.
    ///
    /// It exists because a 2 km island cannot be downloaded. Premade island models are a few
    /// thousand triangles covering 50–100 m — scaled to 2 km each triangle spans 30–60 m, which
    /// at 75 m/s dive speed reads as giant flat facets.
    ///
    /// Terrain is chunked so frustum culling has something to work with, and coloured per-vertex
    /// so it costs no texture memory at all.
    /// </summary>
    public static class IslandTerrainBuilder
    {
        private const string kRootName = "IslandTerrain";
        private const string kMeshFolder = "Assets/_Project/Art/Environment/IslandMesh";
        private const string kMaterialPath = "Assets/_Project/Art/Environment/IslandMesh/Terrain.mat";

        private const float kExtent = 2000f;
        private const int kChunks = 8;
        private const int kQuadsPerChunk = 32;

        // GDD 7 dimensions.
        private const float kSeaLevel = 0f;
        private const float kCalderaRim = 300f;

        private static readonly Color kSand = new Color(0.80f, 0.72f, 0.50f);
        private static readonly Color kGrass = new Color(0.30f, 0.44f, 0.23f);
        private static readonly Color kJungle = new Color(0.24f, 0.40f, 0.22f);
        private static readonly Color kRock = new Color(0.33f, 0.31f, 0.29f);
        private static readonly Color kSnow = new Color(0.86f, 0.88f, 0.92f);
        private static readonly Color kLava = new Color(0.35f, 0.16f, 0.12f);

        [MenuItem("Emberglide/Phase 2/Build Island Terrain", priority = 60)]
        public static void Build()
        {
            DragonStageDataFactory.EnsureFolder(kMeshFolder);

            GameObject existing = GameObject.Find(kRootName);
            if (existing != null)
            {
                Object.DestroyImmediate(existing);
            }

            Material material = GetOrCreateMaterial();
            var root = new GameObject(kRootName).transform;

            int totalTris = 0;
            for (int cz = 0; cz < kChunks; cz++)
            {
                for (int cx = 0; cx < kChunks; cx++)
                {
                    Mesh mesh = BuildChunkMesh(cx, cz);
                    if (mesh == null)
                    {
                        continue;
                    }

                    totalTris += mesh.triangles.Length / 3;
                    AssetDatabase.CreateAsset(mesh, $"{kMeshFolder}/Chunk_{cx}_{cz}.asset");

                    var go = new GameObject($"Chunk_{cx}_{cz}", typeof(MeshFilter), typeof(MeshRenderer), typeof(MeshCollider));
                    go.transform.SetParent(root, false);
                    go.GetComponent<MeshFilter>().sharedMesh = mesh;
                    go.GetComponent<MeshRenderer>().sharedMaterial = material;
                    go.GetComponent<MeshCollider>().sharedMesh = mesh;
                    GameObjectUtility.SetStaticEditorFlags(go,
                        StaticEditorFlags.BatchingStatic | StaticEditorFlags.OccluderStatic |
                        StaticEditorFlags.OccludeeStatic);
                }
            }

            AssetDatabase.SaveAssets();
            Debug.Log($"Emberglide: island terrain built — {kChunks * kChunks} chunks, {totalTris} triangles, " +
                      $"{kExtent}m across. Hand-sculpt from here.");
        }

        private static Mesh BuildChunkMesh(int chunkX, int chunkZ)
        {
            int verts = kQuadsPerChunk + 1;
            float chunkSize = kExtent / kChunks;
            float step = chunkSize / kQuadsPerChunk;
            float originX = (-kExtent * 0.5f) + (chunkX * chunkSize);
            float originZ = (-kExtent * 0.5f) + (chunkZ * chunkSize);

            var positions = new Vector3[verts * verts];
            var colours = new Color[verts * verts];
            var triangles = new List<int>(kQuadsPerChunk * kQuadsPerChunk * 6);

            for (int z = 0; z < verts; z++)
            {
                for (int x = 0; x < verts; x++)
                {
                    float worldX = originX + (x * step);
                    float worldZ = originZ + (z * step);
                    float height = SampleHeight(worldX, worldZ);

                    int index = (z * verts) + x;
                    positions[index] = new Vector3(worldX, height, worldZ);
                    colours[index] = SampleColour(worldX, worldZ, height);
                }
            }

            for (int z = 0; z < kQuadsPerChunk; z++)
            {
                for (int x = 0; x < kQuadsPerChunk; x++)
                {
                    int i = (z * verts) + x;

                    // Skip quads entirely below the sea — no point paying for hidden seabed.
                    float maxCorner = Mathf.Max(
                        Mathf.Max(positions[i].y, positions[i + 1].y),
                        Mathf.Max(positions[i + verts].y, positions[i + verts + 1].y));

                    if (maxCorner < kSeaLevel - 12f)
                    {
                        continue;
                    }

                    triangles.Add(i);
                    triangles.Add(i + verts);
                    triangles.Add(i + verts + 1);

                    triangles.Add(i);
                    triangles.Add(i + verts + 1);
                    triangles.Add(i + 1);
                }
            }

            if (triangles.Count == 0)
            {
                return null;
            }

            var mesh = new Mesh { name = $"IslandChunk_{chunkX}_{chunkZ}" };
            mesh.SetVertices(positions);
            mesh.SetColors(colours);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            mesh.Optimize();
            return mesh;
        }

        /// <summary>
        /// The island's shape, authored to the GDD 7 regions. Each region is an explicit
        /// contribution rather than a noise field, so the layout is the one the design calls
        /// for and can be edited region by region.
        /// </summary>
        public static float SampleHeight(float x, float z)
        {
            float distanceFromCentre = new Vector2(x, z).magnitude;
            float height = 75f;

            // Starting plateau (NW) — moderate launch point, not a wall.
            height += Plateau(x, z, new Vector2(-520f, -480f), 280f, 180f, 90f);

            // North ridge — the island's biggest wall, and its best ridge lift.
            height += Ridge(x, z, new Vector2(-120f, 640f), new Vector2(760f, 190f), 220f);

            // Volcanic caldera (E) — tallest peak but not extreme.
            height += Caldera(x, z, new Vector2(580f, 220f), 380f, kCalderaRim);

            // Scattered secondary peaks — distributed asymmetrically so the interior
            // is rolling hills and small mountains rather than a flat bowl.
            height += Plateau(x, z, new Vector2(-350f, 300f), 200f, 120f, 110f);
            height += Plateau(x, z, new Vector2(300f, -200f), 180f, 100f, 80f);
            height += Plateau(x, z, new Vector2(-650f, 100f), 160f, 100f, 70f);
            height += Plateau(x, z, new Vector2(200f, 500f), 150f, 90f, 60f);

            // Shallow valleys between the peaks — gentle, not a deep bowl.
            height -= Basin(x, z, new Vector2(-80f, -120f), 350f, 25f);
            height -= Basin(x, z, new Vector2(250f, 100f), 220f, 20f);

            // Coastal shelf (S) for the fishing village — deliberately flat and low.
            height -= Basin(x, z, new Vector2(-180f, -760f), 260f, 25f);

            // Rolling hills — three octaves at different scales so the ground
            // is never flat but also not a single boring noise pattern.
            height += (Mathf.PerlinNoise(x * 0.0012f + 11.3f, z * 0.0012f + 4.7f) - 0.5f) * 70f;
            height += (Mathf.PerlinNoise(x * 0.004f + 2.1f, z * 0.004f + 9.4f) - 0.5f) * 28f;
            height += (Mathf.PerlinNoise(x * 0.012f + 7.7f, z * 0.012f + 3.1f) - 0.5f) * 9f;

            // Coastline. This has to scale the WHOLE height and then drive it below sea level,
            // not just the base layer — otherwise noise and regions keep the outer ring hovering
            // around y=0 and the island ends in a flat shelf at the square map edge instead of
            // sinking into the water. Wobble the radius so the coast is not a perfect circle.
            float bearingNoise = Mathf.PerlinNoise((x * 0.0009f) + 31.7f, (z * 0.0009f) + 18.2f) - 0.5f;
            float coastRadius = 820f + (bearingNoise * 280f);

            // Measured: the old 240m falloff collapsed ~150m of land AND plunged to -90m across
            // that same span, giving the coastal band a 45.5 degree median slope with half of it
            // over 45 -- a wall, not a shore. Widening the run to 420m and shallowing the near
            // shelf brings that to roughly 25 degrees, which is a beach you can land on.
            float coast = Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(coastRadius, coastRadius + 420f, distanceFromCentre));

            // The seabed deepens with distance instead of dropping to a flat -90 shelf. Shallow
            // water near the shore reads turquoise and deep water reads blue, which is most of
            // what sells an island from the air.
            float offshore = Mathf.InverseLerp(coastRadius, coastRadius + 900f, distanceFromCentre);
            float seabed = Mathf.Lerp(22f, 130f, offshore * offshore);

            return (height * coast) - ((1f - coast) * seabed);
        }

        private static float Plateau(float x, float z, Vector2 centre, float radius, float falloff, float height)
        {
            float d = Vector2.Distance(new Vector2(x, z), centre);
            return height * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(radius, radius + falloff, d));
        }

        private static float Ridge(float x, float z, Vector2 centre, Vector2 halfSize, float height)
        {
            float dx = Mathf.Abs(x - centre.x) / halfSize.x;
            float dz = Mathf.Abs(z - centre.y) / halfSize.y;
            float d = Mathf.Max(dx, dz);
            return height * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0.45f, 1f, d));
        }

        private static float Caldera(float x, float z, Vector2 centre, float radius, float rimHeight)
        {
            float d = Vector2.Distance(new Vector2(x, z), centre);
            float cone = rimHeight * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(radius * 0.35f, radius * 1.6f, d));

            // Crater: scoop the middle back out, leaving a rim to perch on.
            float crater = 150f * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(0f, radius * 0.34f, d));
            return cone - crater;
        }

        private static float Basin(float x, float z, Vector2 centre, float radius, float depth)
        {
            float d = Vector2.Distance(new Vector2(x, z), centre);
            return depth * Mathf.SmoothStep(1f, 0f, Mathf.InverseLerp(radius * 0.4f, radius * 1.5f, d));
        }

        /// <summary>Colour by altitude and slope. Steep ground is rock regardless of height.</summary>
        private static Color SampleColour(float x, float z, float height)
        {
            // Sample wide. At +/-6m this measured the high-frequency noise rather than the
            // landform, giving gradients of ~1.0-1.5 everywhere and painting the whole island
            // as cliff rock. 30m reflects the shape a dragon actually sees.
            const float sample = 30f;
            float hx = SampleHeight(x + sample, z) - SampleHeight(x - sample, z);
            float hz = SampleHeight(x, z + sample) - SampleHeight(x, z - sample);
            float slope = new Vector2(hx, hz).magnitude / (sample * 2f);

            if (Vector2.Distance(new Vector2(x, z), new Vector2(620f, 180f)) < 130f && height > 180f)
            {
                return kLava;
            }

            Color byHeight;
            if (height < 6f)
            {
                byHeight = kSand;
            }
            else if (height < 60f)
            {
                byHeight = kJungle;
            }
            else if (height < 275f)
            {
                byHeight = kGrass;
            }
            else if (height < 355f)
            {
                byHeight = kRock;
            }
            else
            {
                byHeight = kSnow;
            }

            // Only genuinely steep faces turn to rock. The previous `slope * 1.5` saturated at
            // a gradient of 0.67, which the terrain noise alone exceeds nearly everywhere — so
            // every vertex came out kRock and the whole island rendered as flat pale grey,
            // hiding the height banding entirely. Measured before fixing: vertex colours were
            // (0.420, 0.400, 0.380) from the shoreline to the ridge.
            float rockBlend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.45f, 1.05f, slope));
            return Color.Lerp(byHeight, kRock, rockBlend);
        }

        private static Material GetOrCreateMaterial()
        {
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(kMaterialPath);
            if (existing != null)
            {
                return existing;
            }

            Shader shader = Shader.Find("Emberglide/TerrainVertexColor");
            if (shader == null)
            {
                Debug.LogWarning("Emberglide/TerrainVertexColor not found; falling back to URP Lit (vertex colours will be ignored).");
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            var material = new Material(shader) { name = "Terrain" };
            AssetDatabase.CreateAsset(material, kMaterialPath);
            return material;
        }
    }
}
