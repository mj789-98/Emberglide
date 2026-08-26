using Emberglide.World.Verbs;
using UnityEngine;

namespace Emberglide.Dragon.Verbs
{
    /// <summary>
    /// Marks finds as discovered when the dragon gets close enough (GDD 6.3).
    ///
    /// Phase 3 needs this only so the echo hint has somewhere to move on to — a hint that
    /// forever points at the same unclaimable thing tests nothing. Phase 4 hangs the XP
    /// award off <see cref="Discoverable.Discovered"/> without touching this again.
    /// </summary>
    public sealed class DragonDiscovery : MonoBehaviour
    {
        /// <summary>Discovery is a 12 m radius check, not a per-frame concern. Quarter-second granularity is imperceptible and costs a quarter of the scans.</summary>
        private const float kScanInterval = 0.25f;

        private float _nextScanAt;

        public int DiscoveredThisSession { get; private set; }

        private void Update()
        {
            if (Time.time < _nextScanAt)
            {
                return;
            }

            _nextScanAt = Time.time + kScanInterval;
            Vector3 here = transform.position;

            for (int i = Discoverable.Active.Count - 1; i >= 0; i--)
            {
                Discoverable candidate = Discoverable.Active[i];
                if (candidate == null || candidate.IsDiscovered || candidate.DiscoveryRadius <= 0f)
                {
                    continue;
                }

                float radius = candidate.DiscoveryRadius;
                if ((candidate.transform.position - here).sqrMagnitude <= radius * radius)
                {
                    candidate.Discover();
                    DiscoveredThisSession++;
                }
            }
        }
    }
}
