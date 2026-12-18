using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Server: the air on one tile, for a unit's pump to draw from and a flush to be let out into. Every mole goes through the
    /// atmos ledger, on the <see cref="MatterAccount.Disposal"/> account while the pipes have it.
    /// </summary>
    public sealed class DisposalTileAir : IDisposalRoom
    {
        private readonly Vector3 _position;

        public DisposalTileAir(Vector3 position)
        {
            _position = position;
        }

        public float Kelvin => TryResolve(_position, out AtmosSubSystem atmos, out TileCoord coord)
            && atmos.Simulation.TryGetCellTemperature(coord, out float kelvin)
                ? kelvin
                : 0f;

        public void Draw(float moles, DisposalAir air)
        {
            if (moles <= 0f || !TryResolve(_position, out AtmosSubSystem atmos, out TileCoord coord))
            {
                return;
            }

            float kelvin = Kelvin;
            AtmosSimulation simulation = atmos.Simulation;
            float total = 0f;
            for (int gas = 0; gas < simulation.GasTypeCount; gas++)
            {
                total += simulation.GetMoles(coord, new GasId((ushort)gas));
            }

            if (total <= 0f || kelvin <= 0f)
            {
                return;
            }

            float share = Mathf.Min(1f, moles / total);
            for (int gas = 0; gas < simulation.GasTypeCount; gas++)
            {
                GasId id = new((ushort)gas);
                float there = simulation.GetMoles(coord, id);
                if (there > 0f)
                {
                    air.Add(gas, atmos.LedgerSite.TakeGasNow(coord, id, there * share, MatterAccount.Disposal), kelvin);
                }
            }
        }

        /// <summary>Lets <paramref name="air"/> out onto the tile at <paramref name="position"/>, emptying it.</summary>
        public static void Release(Vector3 position, DisposalAir air)
        {
            if (air == null || air.Moles <= 0f || !TryResolve(position, out AtmosSubSystem atmos, out TileCoord coord))
            {
                return;
            }

            for (int gas = 0; gas < atmos.Simulation.GasTypeCount; gas++)
            {
                if (air[gas] > 0f)
                {
                    atmos.LedgerSite.GiveGasNow(coord, new GasId((ushort)gas), air[gas], air.Kelvin, MatterAccount.Disposal);
                }
            }

            air.Clear();
        }

        private static bool TryResolve(Vector3 position, out AtmosSubSystem atmos, out TileCoord coord)
        {
            coord = default;
            if (!SubSystems.TryGet(out atmos) || atmos.Simulation == null || atmos.LedgerSite == null
                || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null)
            {
                return false;
            }

            coord = tiles.QueryService.WorldToTile(position, tiles.CurrentMap.MapId);
            return true;
        }
    }
}
