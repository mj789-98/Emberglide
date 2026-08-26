using UnityEngine;

namespace Emberglide.World
{
    /// <summary>
    /// Gives the island's scenery its own draw distances, per layer, on the camera.
    ///
    /// The terrain's own trees and detail already cull by distance -- that is what
    /// <see cref="Terrain.treeDistance"/> is. The ~10.5k scenery GameObjects under IslandProps
    /// had no equivalent: a GameObject renders whenever it is in the frustum, however far away
    /// and however small on screen, so a 0.2 m rock on the far shore was being submitted every
    /// frame it happened to face the camera.
    ///
    /// Two distances rather than one, because the set splits cleanly by what carries the
    /// island's silhouette. Measured over the scene:
    ///
    ///   trees      4,420 props, 6.7 m to 12.8 m tall  -- these ARE the treeline
    ///   clutter    6,238 props, 0.2 m to 3.7 m tall   -- rocks, shrubs, grass, mushrooms
    ///
    /// A single distance has to be generous enough for the treeline, which means paying for
    /// every subpixel rock out to the same range. Splitting them lets the clutter go early
    /// and the trees stay.
    ///
    /// A note on WHICH distance Unity measures, because it is not the one you would want.
    /// Layer cull distances are measured along the camera's forward axis, not as true radial
    /// distance -- so a prop's visibility shifts slightly as the player looks around, and with
    /// free look (GDD 14) orbiting the camera that can show as clutter popping at the boundary.
    ///
    /// Camera.layerCullSpherical fixes exactly that, and this class set it until Unity pointed
    /// out it is a built-in renderer feature: under URP it does nothing but log an error. The
    /// mitigation is the distances themselves -- the clutter cut-off is far enough out, and the
    /// props small enough there, that the axis-vs-radius difference lands on things already too
    /// small to notice. Revisit if popping shows up on device.
    /// </summary>
    [RequireComponent(typeof(Camera))]
    [ExecuteAlways]
    public sealed class SceneryCulling : MonoBehaviour
    {
        public const string SceneryLayerName = "Scenery";
        public const string DetailLayerName = "SceneryDetail";

        [Tooltip("Draw distance for the tall props that carry the island's silhouette.")]
        [SerializeField] private float _sceneryDistance = 1800f;

        [Tooltip("Draw distance for ground clutter -- rocks, shrubs, grass.")]
        [SerializeField] private float _detailDistance = 300f;

        private Camera _camera;

        private void OnEnable()
        {
            Apply();
        }

        private void OnValidate()
        {
            Apply();
        }

        /// <summary>Pushes the distances onto the camera. Safe to call repeatedly.</summary>
        public void Apply()
        {
            if (_camera == null)
            {
                _camera = GetComponent<Camera>();
            }

            if (_camera == null)
            {
                return;
            }

            // A fresh array every time: Camera.layerCullDistances returns a copy, and mutating
            // that copy does nothing. It has to be assigned back whole.
            float[] distances = _camera.layerCullDistances;

            SetLayer(distances, SceneryLayerName, _sceneryDistance);
            SetLayer(distances, DetailLayerName, _detailDistance);

            // NOT layerCullSpherical -- see the class note. It is built-in-renderer only and
            // logs an error under URP.
            _camera.layerCullDistances = distances;
        }

        /// <summary>
        /// Zero means "use the far clip plane", which is also what an unset entry holds -- so a
        /// missing layer costs nothing beyond the scenery not being culled early.
        /// </summary>
        private static void SetLayer(float[] distances, string layerName, float distance)
        {
            int layer = LayerMask.NameToLayer(layerName);

            if (layer < 0 || layer >= distances.Length)
            {
                return;
            }

            distances[layer] = distance;
        }
    }
}
