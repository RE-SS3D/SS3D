using Coimbra.Services.Events;
using SS3D.Systems.Electricity.Events;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics
{
    /// <summary>Heat sources that can set plasma alight: sparks, blasts and flames (plasma-ignition.plan.md).</summary>
    public sealed partial class AtmosSubSystem
    {
        /// <summary>Server: <see cref="AtmosIgnition"/> on the cell at <paramref name="coord"/>. True when it caught.</summary>
        public bool ServerExposeHeat(TileCoord coord, float temperature, float? flameHeight = null)
        {
            if (!IsServerInitialized || _simulation == null)
                return false;

            return AtmosIgnition.TryExpose(LedgerSite, coord, temperature, flameHeight);
        }

        /// <summary>Server: the same for the cell under a world position.</summary>
        public bool ServerExposeHeat(Vector3 position, float temperature, bool openFlame = false)
        {
            return ServerExposeAt(position, temperature, openFlame ? position.y : null);
        }

        /// <summary>
        /// Server: the same for an ember, a point of heat with no flame (<see cref="AtmosIgnition.NoFlame"/>). Only what is in the
        /// air catches: without this it heats all that is on its tile, as a fire does, and the tank on a smoker's back bursts.
        /// </summary>
        public bool ServerExposeEmber(Vector3 position, float temperature) =>
            ServerExposeAt(position, temperature, AtmosIgnition.NoFlame);

        private bool ServerExposeAt(Vector3 position, float temperature, float? flameHeight) =>
            _simulation != null && ServerExposeHeat(
                TileMaps.TileUnder(position), temperature, flameHeight);

        private void ListenForIgnition()
        {
            AddHandle(ServerSparked.AddListener(HandleServerSparked));
        }

        private void HandleServerSparked(ref EventContext context, in ServerSparked e)
        {
            ServerExposeHeat(e.Position, e.Temperature);
        }
    }
}
