using UnityEngine;

namespace Emberglide.Core
{
    /// <summary>
    /// A source of free-look camera input.
    ///
    /// Lives in Core so the camera can consume look input without the Dragon assembly
    /// having to depend on the UI assembly — the dependency runs UI → Core ← Dragon, never
    /// Dragon → UI.
    /// </summary>
    public interface ILookInput
    {
        /// <summary>True while the player is actively dragging, which suspends auto-recentre.</summary>
        bool IsLooking { get; }

        /// <summary>
        /// Drag since the last call, normalised to screen height so sensitivity is the same
        /// on every device. Consuming clears it, so exactly one reader may call this.
        /// </summary>
        Vector2 ConsumeDelta();
    }
}
