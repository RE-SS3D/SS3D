using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The sliding doors of an outlet and a delivery chute (DisposalOutletOpen.anim): they open, stay open while the load
    /// passes, and shut. Server only, one per machine.
    /// </summary>
    internal sealed class DisposalDoors
    {
        // The clip's keyframes, seconds: open by the first, shutting from the second, its whole length.
        private const float OpenSeconds = 2f / 3f;
        private const float ShutFromSeconds = 3f;
        private const float ClipSeconds = 3.6f;

        private float _openedAt = float.NegativeInfinity;

        /// <summary>
        /// A load passes now: where to start the clip, as a share of it. False while they are still sliding open, which
        /// they are left to do.
        /// </summary>
        public bool TryOpen(out float from)
        {
            from = 0f;
            float since = Time.time - _openedAt;
            if (since < OpenSeconds)
            {
                return false;
            }

            // Already open, they stay so: starting the clip over would snap them shut first.
            float skip = since < ShutFromSeconds ? OpenSeconds : 0f;
            _openedAt = Time.time - skip;
            from = skip / ClipSeconds;
            return true;
        }
    }
}
