using SS3D.Core;
using UnityEngine;

namespace SS3D.Systems.Substances
{
    /// <summary>What a container's mix reads as, without changing it: how much of a reagent, and the colour it shows.</summary>
    public static class SubstanceContainerReads
    {
        /// <summary>mL of <paramref name="reagent"/> in it.</summary>
        public static float GetVolume(this SubstanceContainer container, ushort reagent) =>
            MixtureOperations.GetVolume(container.Entries, reagent);

        /// <summary>Its reagents' colours blended by volume (its surface, examine's words, a spill's drops); a faint white before the substances system is up.</summary>
        public static Color GetBlendColor(this SubstanceContainer container)
        {
            if (!SubSystems.TryGet(out SubstancesSubSystem substances))
            {
                return new Color(1f, 1f, 1f, 0.2f);
            }

            return MixtureOperations.BlendColor(container.Entries, substances.Registry);
        }
    }
}
