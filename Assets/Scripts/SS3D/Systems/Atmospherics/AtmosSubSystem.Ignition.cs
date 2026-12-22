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
            if (_simulation == null)
                return false;

            var coord = new TileCoord(_simulation.MapId, Mathf.RoundToInt(position.x), Mathf.RoundToInt(position.z));
            return ServerExposeHeat(coord, temperature, openFlame ? position.y : (float?)null);
        }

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
