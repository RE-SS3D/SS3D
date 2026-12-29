using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// The doors of an outlet or a delivery chute: one clip in which they open, stay open while the load passes, and shut.
    /// Server only, one per machine.
    /// </summary>
    public sealed class DisposalDoors
    {
        /// <summary>DeliveryChuteOpen.anim, written with these by DisposalUnitPrefabSetup.</summary>
        public const float ChuteOpenBy = 0.15f;
        public const float ChuteShutFrom = 0.8f;
        public const float ChuteShutBy = 1.1f;

        private readonly float _openBy;
        private readonly float _shutFrom;
        private readonly float _length;

        private float _openedAt = float.NegativeInfinity;

        /// <summary>The clip's keyframes, seconds: open by the first, shutting from the second, its whole length.</summary>
        private DisposalDoors(float openBy, float shutFrom, float length)
        {
            _openBy = openBy;
            _shutFrom = shutFrom;
            _length = length;
        }

        /// <summary>DisposalOutletOpen.anim.</summary>
        public static DisposalDoors OfOutlet() => new(2f / 3f, 3f, 3.6f);

        public static DisposalDoors OfChute() => new(ChuteOpenBy, ChuteShutFrom, ChuteShutBy);

        /// <summary>Wide enough for a load to pass, and not shutting yet.</summary>
        public bool AreOpen => Time.time - _openedAt >= _openBy && Time.time - _openedAt < _shutFrom;

        /// <summary>
        /// A load passes now: where to start the clip, as a share of it. False while they are still sliding open, which
        /// they are left to do.
        /// </summary>
        public bool TryOpen(out float from)
        {
            from = 0f;
            float since = Time.time - _openedAt;
            if (since < _openBy)
            {
                return false;
            }

            // Already open, they stay so: starting the clip over would snap them shut first.
            float skip = since < _shutFrom ? _openBy : 0f;
            _openedAt = Time.time - skip;
            from = skip / _length;
            return true;
        }
    }
}
