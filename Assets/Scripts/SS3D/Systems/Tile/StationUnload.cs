using System.Collections;
using System.Diagnostics;
using System.Threading;
using Cysharp.Threading.Tasks;
using SS3D.Logging;

namespace SS3D.Systems.Tile
{
    /// <summary>
    /// Server, at a round reset: clears the current station over frames (<see cref="TileMap.ClearRoutine"/>), sweeps the
    /// loose items the map doesn't track (<see cref="UntrackedItemSweep"/>: a gibbed body's parts), then syncs the
    /// emptied floor decals and logs <c>Station unloaded in … ms over … frames</c>. Cancelling it (a round
    /// operation superseding the stop) leaves the rest to the next station load, which clears the map first.
    /// </summary>
    public static class StationUnload
    {
        public static async UniTask Run(TileSubSystem tiles, CancellationToken cancellationToken, int objectsPerFrame = TileMap.ClearedPerFrame)
        {
            if (tiles.CurrentMap == null)
            {
                return;
            }

            Stopwatch timer = Stopwatch.StartNew();
            int startFrame = UnityEngine.Time.frameCount;
            tiles.IsUnloading = true;
            try
            {
                IEnumerator clear = tiles.CurrentMap.ClearRoutine(objectsPerFrame);
                while (clear.MoveNext())
                {
                    await UniTask.Yield(PlayerLoopTiming.Update, cancellationToken);
                }

                UntrackedItemSweep.Run(tiles.CurrentMap);
            }
            finally
            {
                tiles.IsUnloading = false;
            }

            tiles.SyncFloorDecalsToClients();
            Log.Information(tiles, "Station unloaded in {totalMs} ms over {frames} frames", Logs.ServerOnly,
                timer.ElapsedMilliseconds, UnityEngine.Time.frameCount - startFrame + 1);
        }
    }
}
