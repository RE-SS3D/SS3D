using System.Collections.Generic;
using Coimbra;
using SS3D.Attributes;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// What a client sees of a burst of cleaner foam: heaps of green bubbles (<see cref="CleanerFoamHeaps"/>) over one sheet of
    /// bubbling liquid (<see cref="LiquidSheet"/>), which runs out over the tiles from where the grenade was, up to the walls,
    /// then shrinks into puddles and is gone, as it came: from the middle outward.
    /// </summary>
    public sealed class CleanerFoamView : MonoBehaviour
    {
        // The green /tg/'s foam sprite takes from the space cleaner in it, as the puffs over it: darker between the blobs, lighter
        // on them and along its thin edge.
        private static readonly LiquidSheet.Look Look = new()
        {
            Between = new Color(0.42f, 0.7f, 0.4f, 0.92f),
            Blob = new Color(0.56f, 0.84f, 0.52f, 0.95f),
            Thin = new Color(0.66f, 0.92f, 0.62f, 0.75f),
            Depth = 0.008f,
            BlobDepth = 0.017f,
            GrowSeconds = 0.5f,
            LifeSeconds = CleanerFoamRules.LifeSeconds,
            FadeSeconds = 2f,
        };

        [RoundScoped]
        private static readonly List<CleanerFoamView> Live = new();

        private LiquidSheet _sheet;
        private CleanerFoamHeaps _heaps;
        private TileCoord[] _tiles;
        private int _mapId;
        private float[] _starts;
        private float _floor;
        private float _age;
        private float _washAt;

        /// <summary>
        /// Foam over <paramref name="tiles"/> of a map, each <paramref name="steps"/> tiles out from the burst; <paramref name="walled"/>
        /// has a bit for each side of a tile that a wall or shut door stops it at (0 +Z, 1 +X, 2 -Z, 3 -X).
        /// </summary>
        public static void Play(float floor, int mapId, Vector2Int[] tiles, byte[] steps, byte[] walled)
        {
            FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
            if (tiles == null || tiles.Length == 0 || catalog == null || catalog.Material == null
                || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            CleanerFoamView view = new GameObject(nameof(CleanerFoamView)).AddComponent<CleanerFoamView>();
            view._floor = floor;
            view._mapId = mapId;
            view._tiles = System.Array.ConvertAll(tiles, tile => new TileCoord(mapId, tile));
            view._starts = System.Array.ConvertAll(steps, step => step * CleanerFoamRules.SecondsPerTile);
            // Drawn in the map's own coordinates, by its matrix.
            float deck = TileMaps.FrameOf(mapId).ToMap(new Vector3(0f, floor, 0f)).y;
            view._sheet = new LiquidSheet(catalog.Material, Look, deck, tiles, view._starts, walled);
            if (catalog.FoamMaterial != null)
            {
                view._heaps = new CleanerFoamHeaps(catalog.FoamMaterial, view._sheet.Bounds, floor, deck, tiles, steps, walled);
            }
        }

        private void OnEnable() => Live.Add(this);

        private void OnDisable() => Live.Remove(this);

        private void Update()
        {
            _age += Time.deltaTime;
            bool deckGone = _mapId != TileMapRegistry.StationId && TileMaps.MapWithId(_mapId) == null;
            if (deckGone || _age >= _sheet.Gone)
            {
                gameObject.Dispose(true);
                return;
            }

            WashOffBlood();
            MapFrame frame = TileMaps.FrameOf(_mapId);
            _sheet.Draw(_age, frame);
            _heaps?.Draw(_age, frame);
        }

        private void WashOffBlood()
        {
            if (_age < _washAt)
            {
                return;
            }

            _washAt = _age + CleanerFoamRules.WashSeconds;
            for (int i = 0; i < _tiles.Length; i++)
            {
                if (_age >= _starts[i] && _age < _starts[i] + CleanerFoamRules.LifeSeconds)
                {
                    CleanerWash.WashTile(_tiles[i], _floor, CleanerWash.FoamDepth, false);
                }
            }
        }

        private void OnDestroy()
        {
            _heaps?.Dispose();
            _sheet?.Dispose();
        }

        /// <summary>Takes every foam away, as <see cref="CleanerFoam.Clear"/> does on the server; returns how many there were.</summary>
        public static int Clear()
        {
            int found = Live.Count;
            foreach (CleanerFoamView view in Live.ToArray())
            {
                if (view != null)
                {
                    view.enabled = false;
                    view.gameObject.Dispose(true);
                }
            }

            Live.Clear();
            return found;
        }

        [SessionReset(StateScope.Round)]
        private static int ForgetRound() => Clear();
    }
}
