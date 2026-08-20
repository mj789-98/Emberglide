using UnityEngine;

namespace Emberglide.World
{
    /// <summary>
    /// Anything that pushes the dragon upward (GDD 5.1). Thermals rise off hot ground;
    /// ridge lift is wind deflected up a cliff face.
    ///
    /// This is an interface rather than one Thermal type because rising air is the island's
    /// only free energy — a dive-soar chain loses ~25% of its energy per cycle, so without
    /// enough lift to fly through, chaining is strictly worse than gliding straight.
    /// </summary>
    public interface ILiftSource
    {
        /// <summary>Upward metres per second at a world position, zero outside the volume.</summary>
        float ClimbRateAt(Vector3 worldPosition);
    }
}
