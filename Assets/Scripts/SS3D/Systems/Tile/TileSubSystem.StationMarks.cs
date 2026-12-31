#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Area;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Tells every machine when the marks it keeps for itself (<see cref="Rounds.RoundMarks"/>, blood splats) lost what
    /// they lay on: the whole station cleared, or one tile object taken away on the server. Clients that only lost a
    /// tile from their view (FishNet's area of interest despawns it there) hear nothing, so their marks wait for it.
    /// </summary>
    public partial class TileSubSystem
    {
        /// <summary>
        /// On every machine, the space a tile object stood in (its colliders' bounds) as the server takes it away for
        /// good: a wall taken down or broken, a window smashed. Not raised for underfloor objects or a whole-map clear.
        /// </summary>
        public static event Action<Bounds> TileObjectRemoved;

        /// <summary>Server: the station is being cleared at a round reset (<see cref="StationUnload"/>), its floors before its loose items.</summary>
        public bool IsUnloading { get; internal set; }

        /// <summary>
        /// As the whole current station starts to clear (a map load or a round reset): areas reset, and every machine
        /// takes away the marks the last station kept (<see cref="Rounds.RoundMarks"/>), so a map loaded mid-round
        /// starts clean. One-shot — do not BufferLast.
        /// </summary>
        public void NotifyStationClearing()
        {
            SS3D.Systems.Furniture.CarriedMachine.ServerSettleAll(mapGoes: true);
            if (SubSystems.TryGet(out AreaSubSystem areas))
                areas.ResetForMapClear();
            if (IsSpawnedServer)
                RpcStationCleared();
            else
                Rounds.RoundMarks.ClearLocal();
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcStationCleared() => Rounds.RoundMarks.ClearLocal();

        // One-shot — do not BufferLast: a client joining later has no marks from before.
        [ObserversRpc(RunLocally = true)]
        private void RpcTileObjectRemoved(Vector3 center, Vector3 size) =>
            TileObjectRemoved?.Invoke(new Bounds(center, size));

        /// <summary>Server: tells everyone the space a tile object stood in as it goes (<see cref="TileRemovalBroadcast"/>).</summary>
        internal void ServerSendRemoved(Bounds bounds)
        {
            if (IsSpawnedServer)
                RpcTileObjectRemoved(bounds.center, bounds.size);
        }
    }
}
