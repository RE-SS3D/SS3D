using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Every peer, the server too: hands each pipe in trouble its <see cref="PipeFault"/>, and takes it back once the pipe is
    /// sound. It looks them up again a few times a second instead of on each change, because a client's pipes come and go
    /// with its view range, so one may arrive long after its fault did.
    /// </summary>
    public sealed class PipeFaultView : MonoBehaviour
    {
        private const float RefreshSeconds = 0.2f;

        private readonly List<RupturablePipe> _shown = new();
        private readonly List<RupturablePipe> _now = new();
        private AtmosSubSystem _atmos;
        private float _next;

        public static void AddTo(GameObject atmos)
        {
            if (!atmos.TryGetComponent(out PipeFaultView _))
                atmos.AddComponent<PipeFaultView>();
        }

        private void Awake() => _atmos = GetComponent<AtmosSubSystem>();

        private void Update()
        {
            if (Time.time < _next)
                return;

            _next = Time.time + RefreshSeconds;
            Refresh();
        }

        private void Refresh()
        {
            IReadOnlyDictionary<Vector3Int, PipeFault> faults = _atmos.SyncedPipeFaults;
            if (_shown.Count == 0 && faults.Count == 0)
                return;

            _now.Clear();
            TileMap map = SubSystems.TryGet(out TileSubSystem tiles) ? tiles.CurrentMap : null;
            foreach (KeyValuePair<Vector3Int, PipeFault> pair in faults)
            {
                if (!TryFindPipe(map, pair.Key, out RupturablePipe pipe))
                    continue;

                pipe.Show(pair.Value);
                _now.Add(pipe);
            }

            foreach (RupturablePipe pipe in _shown)
            {
                if (pipe != null && !_now.Contains(pipe))
                    pipe.Show(default);
            }

            _shown.Clear();
            _shown.AddRange(_now);
        }

        private static bool TryFindPipe(TileMap map, Vector3Int key, out RupturablePipe pipe)
        {
            pipe = null;
            return map != null
                && map.TryGetTileLocation((TileLayer)key.z, new Vector3(key.x, 0f, key.y), out ITileLocation location)
                && location.TryGetPlacedObject(out PlacedTileObject placed)
                && placed != null
                && placed.TryGetComponent(out pipe);
        }
    }
}
