using System;
using SS3D.Attributes;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>
    /// /tg/'s <c>hotspot_expose</c> (<c>LINDA_fire.dm</c>): a heat source sets a tile alight when it holds more than
    /// 0.5 mol of oxygen and of plasma and the source is hotter than plasma's ignition point. /tg/ starts a hotspot that
    /// burns at the source's temperature over part of the tile; SS3D simulates whole cells, so it lifts the cell to the
    /// source's temperature and <see cref="ReactAtmosJob"/>'s burn carries on from there. Just past ignition is not
    /// enough: the cell's cool neighbours take the heat before the burn starts (plasma-ignition.plan.md).
    /// </summary>
    public static class AtmosIgnition
    {
        /// <summary>/tg/: oxygen and plasma each above this many moles.</summary>
        public const float MinimumFuelMoles = 0.5f;

        /// <summary>Plasma's ignition point (<c>PLASMA_MINIMUM_BURN_TEMPERATURE</c>, 373.15 K).</summary>
        public const float IgnitionTemperature = AtmosFluxConstants.PlasmaIgnitionTemperature;

        /// <summary>/tg/'s <c>open_flame</c>: a lit welder, lighter or cigarette.</summary>
        public const float OpenFlameTemperature = 700f;

        /// <summary>/tg/'s <c>heat</c> of a lit cigarette.</summary>
        public const float EmberTemperature = 1000f;

        /// <summary>
        /// The flame height of a point of heat with no flame, a cigarette's ember: it lights what is in the air, but no spilled
        /// liquid, and nothing that could burst.
        /// </summary>
        public const float NoFlame = float.PositiveInfinity;

        /// <summary>
        /// Every exposure, whether or not it caught: a spark, a flame or a blast touching a tile, with its heat. What else
        /// burns on a tile listens (floor liquid: FloorLiquidHazards), and checks it is the simulation it tracks. The last
        /// argument is the world height of a small open flame (a welder's), null for what engulfs its tile. Such a flame is a
        /// point: spilled liquid catches only if it reaches the surface, and what could burst (a tank) takes a direct touch
        /// (<c>BreakableDevice.ServerTouchFlame</c>).
        /// </summary>
        // Subscribers: map objects that burn or burst, and the floor-liquid hazards; all live within a session.
        [SessionScoped]
        public static event Action<AtmosSimulation, TileCoord, float, float?> Exposed;

        public static bool CanIgnite(float oxygenMoles, float plasmaMoles, float sourceTemperature)
        {
            return sourceTemperature > AtmosFluxConstants.PlasmaIgnitionTemperature
                && oxygenMoles > MinimumFuelMoles
                && plasmaMoles > MinimumFuelMoles;
        }

        /// <summary>
        /// True when the exposure set the cell alight; false when it can't burn, or is already past ignition and burns
        /// (or will) on its own.
        /// </summary>
        public static bool TryExpose(AtmosLedgerSite cells, TileCoord coord, float sourceTemperature, float? flameHeight = null)
        {
            AtmosSimulation simulation = cells?.Simulation;
            Exposed?.Invoke(simulation, coord, sourceTemperature, flameHeight);
            if (simulation == null || !simulation.TryGetCellTemperature(coord, out float cellTemperature)
                || cellTemperature >= AtmosFluxConstants.PlasmaIgnitionTemperature)
            {
                return false;
            }

            float oxygen = simulation.GetMoles(coord, AtmosConstants.Oxygen);
            float plasma = simulation.GetMoles(coord, AtmosConstants.Plasma);
            if (!CanIgnite(oxygen, plasma, sourceTemperature))
            {
                return false;
            }

            // The flame's heat comes from the fire account, through the ledger (Decision 67).
            return cells.SetKelvinNow(coord, sourceTemperature, MatterAccount.Fire);
        }

        /// <summary>
        /// The same for an ember, a cigarette's: a point of heat with no flame (<see cref="NoFlame"/>), so only what is in the air
        /// catches. Without a height it would heat all that is on its tile, as a fire does, and the tank on a smoker's back bursts.
        /// </summary>
        public static bool TryExposeEmber(AtmosLedgerSite cells, TileCoord coord) => TryExpose(cells, coord, EmberTemperature, NoFlame);

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Exposed = null;
            return 0;
        }

        /// <summary>Its subscribers are the session's and take their handlers off when they go; one left is a leak.</summary>
        [SessionReset(StateScope.Session)]
        private static int DropSessionHandlers()
        {
            int found = Exposed?.GetInvocationList().Length ?? 0;
            Exposed = null;
            return found;
        }
    }
}
