using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Integrates <see cref="SubstanceContainer.HazardOccurred"/> into SS3D's structural blast, liquid tank, and
    /// atmospherics systems (chemistry.md §6, explosives-destruction.md §8 Worked Example D).
    /// Replaces the no-op logging stub with real server-authoritative consequences while avoiding folder cycles.
    /// </summary>
    public static class SubstanceHazardBridge
    {
        public const float SmallChemBlastYield = 40f;
        public const float SmallChemBlastFalloff = 30f;

        /// <summary>Server / EditMode: resolves a chemical or thermal hazard raised by <paramref name="container"/>.</summary>
        public static bool ServerHandle(StructuralDamageSubSystem structural, SubstanceContainer container,
            HazardKind hazard, Vector3 position)
        {
            if (container == null || hazard == HazardKind.None)
                return false;

            if (container.NetworkObject != null && container.NetworkObject.IsSpawned && !container.IsServerInitialized)
                return false;

            switch (hazard)
            {
                case HazardKind.Ignition:
                    return HandleIgnition(container, position);

                case HazardKind.SmallBlast:
                    return HandleSmallBlast(structural, position);

                case HazardKind.GasRelease:
                    return HandleGasRelease(container, position);

                default:
                    return false;
            }
        }

        private static bool HandleIgnition(SubstanceContainer container, Vector3 position)
        {
            // Damageable liquid storage tanks resolve ignition through their damage link (detonating if flammable).
            LiquidContainerDamageLink tankLink = container.GetComponentInParent<LiquidContainerDamageLink>();
            if (tankLink != null && tankLink.ServerOnIgnitionHazard())
                return true;

            // Ordinary vessels (beakers, buckets) expose their tile to flame heat, lighting plasma or floor fuel.
            if (SubSystems.TryGet(out AtmosSubSystem atmos))
            {
                atmos.ServerExposeHeat(position, FloorLiquidHeat.FlameKelvin);
                return true;
            }

            return false;
        }

        private static bool HandleSmallBlast(StructuralDamageSubSystem structural, Vector3 position)
        {
            if (structural == null
                || !SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.QueryService == null
                || tiles.CurrentMap == null)
            {
                return false;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            structural.QueueBlast(coord, SmallChemBlastYield, SmallChemBlastFalloff, smallSound: true);
            return true;
        }

        private static bool HandleGasRelease(SubstanceContainer container, Vector3 position)
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos)
                || atmos.Simulation == null
                || atmos.GasRegistry == null
                || !SubSystems.TryGet(out TileSubSystem tiles)
                || tiles.QueryService == null
                || tiles.CurrentMap == null)
            {
                return false;
            }

            TileCoord coord = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            IReadOnlyList<MixtureEntry> entries = container.Entries;
            bool released = false;
            for (int i = 0; i < entries.Count; i++)
            {
                MixtureEntry entry = entries[i];
                if (entry.VolumeMl <= 0f)
                    continue;

                if (!TryFindGasForReagent(atmos.GasRegistry, entry.ReagentId, out GasDefinition gas))
                    continue;

                float moles = Mathf.Max(0.25f, entry.VolumeMl * 0.02f);
                atmos.Simulation.TryAddMolesAtTemperature(coord, gas.GasId, moles, container.TemperatureKelvin);
                released = true;
            }

            if (released)
                atmos.Simulation.ActivateRegion(coord, 1);

            return released;
        }

        private static bool TryFindGasForReagent(GasRegistry registry, string reagentId, out GasDefinition matched)
        {
            matched = null;
            if (registry == null || string.IsNullOrEmpty(reagentId))
                return false;

            IReadOnlyList<GasDefinition> definitions = registry.Definitions;
            for (int i = 0; i < definitions.Count; i++)
            {
                GasDefinition def = definitions[i];
                if (def != null
                    && def.LinkedReagent != null
                    && def.LinkedReagent.Id == reagentId)
                {
                    matched = def;
                    return true;
                }
            }

            return false;
        }
    }
}
