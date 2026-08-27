using UnityEngine;

namespace Emberglide.World
{
    /// <summary>
    /// Links a grid of Unity Terrains to their neighbours, so LOD and normals stay continuous
    /// across tile borders.
    ///
    /// This exists because <see cref="Terrain.SetNeighbors"/> is RUNTIME-ONLY STATE. The Lake
    /// expander called it while building the 3x3 grid and the links looked correct, but nothing
    /// about them is serialised -- reopening the scene came back with all 24 links empty. Any
    /// one-shot editor script that stitches terrains has the same hole.
    ///
    /// Unity's own answer is allowAutoConnect plus a shared groupingID, and that is left enabled
    /// as well. But auto-connect resolves on a deferred editor tick, which makes it awkward to
    /// verify and gives no guarantee about ordering at scene load. Calling SetNeighbors directly
    /// costs nothing and is checkable, so the two are used together rather than trusting timing.
    ///
    /// ExecuteAlways so the scene view is stitched too -- a cracked seam is just as visible while
    /// building the level as it is in play.
    /// </summary>
    [ExecuteAlways]
    [DisallowMultipleComponent]
    public sealed class TerrainGroupStitcher : MonoBehaviour
    {
        [Tooltip("Tolerance in metres when deciding whether two tiles are edge-to-edge.")]
        [SerializeField] private float _seamTolerance = 0.5f;

        [Tooltip("Log the link count once after stitching. Useful when a seam looks wrong.")]
        [SerializeField] private bool _logResult;

        private void OnEnable()
        {
            Stitch();
        }

        /// <summary>
        /// Pairs every terrain with whichever terrain sits directly against each of its four
        /// edges. Position-based rather than name-based, so it does not care how tiles are named
        /// or parented, and a tile added later is picked up with no bookkeeping.
        /// </summary>
        public void Stitch()
        {
            Terrain[] terrains = FindObjectsByType<Terrain>(FindObjectsSortMode.None);

            if (terrains.Length < 2)
            {
                return;
            }

            int links = 0;

            foreach (Terrain terrain in terrains)
            {
                if (terrain.terrainData == null)
                {
                    continue;
                }

                Vector3 pos = terrain.GetPosition();
                Vector3 size = terrain.terrainData.size;

                // Unity's naming, which is not compass directions: "left" is -X, "right" is +X,
                // "top" is +Z and "bottom" is -Z.
                Terrain left = Match(terrains, terrain, pos + new Vector3(-size.x, 0f, 0f));
                Terrain right = Match(terrains, terrain, pos + new Vector3(size.x, 0f, 0f));
                Terrain top = Match(terrains, terrain, pos + new Vector3(0f, 0f, size.z));
                Terrain bottom = Match(terrains, terrain, pos + new Vector3(0f, 0f, -size.z));

                terrain.SetNeighbors(left, top, right, bottom);

                if (left != null) links++;
                if (right != null) links++;
                if (top != null) links++;
                if (bottom != null) links++;
            }

            if (_logResult)
            {
                Debug.Log($"TerrainGroupStitcher: {terrains.Length} terrains, {links} neighbour links.", this);
            }
        }

        /// <summary>The terrain whose origin sits at <paramref name="wanted"/>, if any.</summary>
        private Terrain Match(Terrain[] all, Terrain self, Vector3 wanted)
        {
            foreach (Terrain candidate in all)
            {
                if (candidate == self || candidate.terrainData == null)
                {
                    continue;
                }

                Vector3 p = candidate.GetPosition();

                if (Mathf.Abs(p.x - wanted.x) <= _seamTolerance &&
                    Mathf.Abs(p.z - wanted.z) <= _seamTolerance)
                {
                    return candidate;
                }
            }

            return null;
        }
    }
}
