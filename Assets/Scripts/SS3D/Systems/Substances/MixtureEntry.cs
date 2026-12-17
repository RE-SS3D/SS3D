using SS3D.Attributes;
using System;

namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Some of one reagent in a container, by its <see cref="ReagentRegistry"/> index: what containers hold and sync at
    /// runtime. Authored contents are <see cref="AuthoredMixtureEntry"/>, by string id.
    /// </summary>
    [Serializable]
    [MatterState]
    public struct MixtureEntry
    {
        public ushort Reagent;
        public float VolumeMl;

        public MixtureEntry(ushort reagent, float volumeMl)
        {
            Reagent = reagent;
            VolumeMl = volumeMl;
        }
    }

    /// <summary>Some of one reagent as a prefab or a tool authors it: by the reagent's string id.</summary>
    [Serializable]
    public struct AuthoredMixtureEntry
    {
        public string ReagentId;
        public float VolumeMl;

        public AuthoredMixtureEntry(string reagentId, float volumeMl)
        {
            ReagentId = reagentId;
            VolumeMl = volumeMl;
        }
    }
}
