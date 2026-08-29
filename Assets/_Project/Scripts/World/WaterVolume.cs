using System.Collections.Generic;
using UnityEngine;

namespace Emberglide.World
{
    /// <summary>
    /// A body of water the dragon can enter (GDD 5.5, 8).
    ///
    /// This exists because the imported water was a SOLID mesh collider at the surface, on a
    /// layer the dragon collides with, probed by a ground mask of ~0 — so the lake was a floor
    /// the dragon stood on. GDD 5.5 says Frost "freezes water surfaces into landable and
    /// walkable platforms", which only means anything if unfrozen water is not one.
    ///
    /// A queryable REGISTRY rather than trigger callbacks, in the same shape as
    /// <see cref="Verbs.Burnable"/>. Triggers would report entry and exit but not where the
    /// surface is, and a splash has to be placed on the surface plane rather than wherever the
    /// dragon happened to be on the frame the event fired — at 34 m/s those are metres apart.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WaterVolume : MonoBehaviour
    {
        /// <summary>Every enabled body of water.</summary>
        public static readonly List<WaterVolume> Active = new();

        [Tooltip("How far below the surface the volume reaches. Only needs to exceed the real bed depth; it is used for containment, not for rendering.")]
        [SerializeField] private float _depth = 12f;

        [Tooltip("Recomputed from child renderers when empty. Serialised so a runtime query never walks the renderer list.")]
        [SerializeField] private Bounds _surfaceBounds;

        /// <summary>World height of the water plane.</summary>
        public float SurfaceY => _surfaceBounds.max.y;

        public Bounds SurfaceBounds => _surfaceBounds;

        private void OnEnable()
        {
            if (_surfaceBounds.size.sqrMagnitude <= 0f)
            {
                Recalculate();
            }

            Active.Add(this);
        }

        private void OnDisable()
        {
            Active.Remove(this);
        }

        /// <summary>Fits the volume to whatever this object renders. Called by the builder and on demand in the editor.</summary>
        public void Recalculate()
        {
            Renderer[] renderers = GetComponentsInChildren<Renderer>();

            if (renderers.Length == 0)
            {
                return;
            }

            Bounds b = renderers[0].bounds;

            for (int i = 1; i < renderers.Length; i++)
            {
                b.Encapsulate(renderers[i].bounds);
            }

            _surfaceBounds = b;
        }

        /// <summary>True if the point sits over this water, at any height.</summary>
        public bool ContainsColumn(Vector3 point)
        {
            return point.x >= _surfaceBounds.min.x && point.x <= _surfaceBounds.max.x
                   && point.z >= _surfaceBounds.min.z && point.z <= _surfaceBounds.max.z;
        }

        /// <summary>True if the point is under this water's surface and within its depth.</summary>
        public bool IsSubmerged(Vector3 point)
        {
            return ContainsColumn(point) && point.y <= SurfaceY && point.y >= SurfaceY - _depth;
        }

        /// <summary>
        /// The water this point is in or over, if any. A linear scan: a level has a handful of
        /// lakes, not hundreds, and this runs once per frame for one dragon.
        /// </summary>
        public static WaterVolume At(Vector3 point)
        {
            for (int i = 0; i < Active.Count; i++)
            {
                if (Active[i] != null && Active[i].ContainsColumn(point))
                {
                    return Active[i];
                }
            }

            return null;
        }
    }
}
