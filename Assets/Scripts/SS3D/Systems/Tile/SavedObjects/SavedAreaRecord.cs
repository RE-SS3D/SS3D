using System;
using SS3D.Systems.Area;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    [Serializable]
    public class SavedAreaRecord
    {
        // Legacy maps omit these flags and keep APC-generated defaults.
        public bool authored;
        public bool noApc;
        public ushort id;
        public string displayName;
        public string parentTag;
        public string ambienceProfileId;
        public string lightProfileId;
        public Vector3 apcWorldPosition;
        public bool hasDepartmentalLightTint;
        public Color departmentalLightTint;
        public ulong defaultRequiredAccessBits;
        public bool lightingSwitchOn = true;

        /// <summary>The room's machines and lights run without power. Older maps omit it: off.</summary>
        public bool needsNoPower;

        /// <summary>What the station AI may do with the room. Older maps omit it: normal.</summary>
        public AreaAiAccess aiAccess;
    }
}
