using SS3D.Core;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// The plasma a living body breathes each health tick (2026-12_matter-model.md Decision 78): from the tank on internals,
    /// else from the cell it stands in, breathable air or not, into its blood, where plasma's body effect poisons
    /// (Decision 79). Internals of clean air keep room plasma out; a plasma tank poisons by the same rule.
    /// </summary>
    internal static class PlasmaBreath
    {
        public static float Inhale(HealthEnvironmentState env, Vector3 position, float lungFunction01, GasTankItemExtension tank,
            Component body)
        {
            if (env.PlasmaMoleFraction <= 0f || !body.TryGetComponent(out BodyReagents reagents)
                || !SubSystems.TryGet(out SubstancesSubSystem substances) || substances.Ledger == null)
            {
                return 0f;
            }

            MatterSite from = default;
            if (env.OnInternals)
            {
                from = tank != null ? tank.ServerSite : default;
            }
            else if (env.HasSample && substances.CellAir != null)
            {
                substances.CellAir.TryGetSite(position, out from);
            }

            return HealthEnvironmentExposure.InhalePlasma(substances.Ledger, from, reagents.BloodSite, env.PlasmaMoleFraction,
                lungFunction01);
        }
    }
}
