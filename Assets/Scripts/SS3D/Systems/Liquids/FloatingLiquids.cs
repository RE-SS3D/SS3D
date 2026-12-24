using SS3D.Attributes;
using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.Liquids;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// Server: the balls of liquid placed in the map editor (<see cref="IMapEditorLiquids"/>), one a tile, each a mix like a
    /// floor tile's. A ball floats until what was placed has spilled, and is kept after that: it is part of the map.
    /// </summary>
    public sealed class FloatingLiquids
    {
        private readonly Dictionary<TileCoord, Ball> _balls = new();
        private readonly HashSet<TileCoord> _changed = new();
        private readonly List<TileCoord> _tiles = new();

        public struct Ball
        {
            public TileCoord Tile;
            [MatterCopy("authored: the liquid placed on the map, poured as the map's seed when it lands")]
            public FloorLiquidMix Mix;

            /// <summary>How much of the mix has spilled on the floor this round.</summary>
            [MatterCopy("authored: how much of it has landed this round")]
            public FloorLiquidMix Spilled;

            public float FloorY;

            /// <summary>The point of the floor under its middle.</summary>
            public readonly Vector3 Under => new(Tile.Grid.x, FloorY, Tile.Grid.y);

            /// <summary>What has not spilled yet.</summary>
            public readonly FloorLiquidMix Floating
            {
                get
                {
                    FloorLiquidMix floating = default;
                    for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
                    {
                        byte kind = (byte)Mix.Kinds[slot];
                        floating.TryAdd(kind, Mix.Litres[slot] - Spilled.LitresOf(kind));
                    }

                    return floating;
                }
            }

            public readonly bool IsSpilled => Floating.Total < FloorLiquidTiles.DryLitres;
        }

        public int Count => _balls.Count;

        /// <summary>
        /// A mix lying or floating at <paramref name="under"/> as the map editor keeps it: each liquid's id and litres, and how
        /// many of them have <paramref name="spilled"/>.
        /// </summary>
        public static MapEditorLiquidBall ToMap(Vector3 under, in FloorLiquidMix mix, in FloorLiquidMix spilled)
        {
            List<MapEditorLiquidPortion> portions = new();
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                byte kind = (byte)mix.Kinds[slot];
                if (mix.Litres[slot] > 0f && FloorLiquidKinds.Current?.Reagent(kind) is { } reagent)
                {
                    portions.Add(new MapEditorLiquidPortion
                    {
                        LiquidId = reagent.Id, Litres = mix.Litres[slot], Spilled = spilled.LitresOf(kind),
                    });
                }
            }

            return new MapEditorLiquidBall { Position = under, Liquids = portions.ToArray() };
        }

        /// <summary>Server: pours back on the floor what <see cref="ToMap"/> kept.</summary>
        [ReagentIdBoundary("the map editor names liquids by id, as its map files do")]
        public static void PourFromMap(in MapEditorLiquidBall pool, FloorLiquidMoves moves)
        {
            foreach (MapEditorLiquidPortion portion in pool.Liquids ?? Array.Empty<MapEditorLiquidPortion>())
            {
                moves.Pour(pool.Position, MatterSite.External(MatterAccount.Admin), SubstancesSubSystem.IndexOf(portion.LiquidId), portion.Litres);
            }
        }

        public IReadOnlyCollection<Ball> All => _balls.Values;

        public float LitresAt(TileCoord tile) => _balls.TryGetValue(tile, out Ball ball) ? ball.Mix.Total : 0f;

        /// <summary>Adds to a tile's ball, or makes it. Returns the litres that fit in: none of a fifth kind.</summary>
        public float Add(TileCoord tile, float floorY, byte kind, float litres)
        {
            if (!_balls.TryGetValue(tile, out Ball ball))
            {
                ball = new Ball { Tile = tile, FloorY = floorY };
            }

            float room = MapEditorLiquids.MostLitres - ball.Mix.Total;
            float added = Mathf.Min(litres, room);
            if (kind == 0 || !(added >= FloorLiquidTiles.DryLitres) || !ball.Mix.TryAdd(kind, added))
            {
                return 0f;
            }

            Store(ball);
            return added;
        }

        /// <summary>Takes a liquid back out of a tile's ball, as much as there is of it. Nothing if there is no ball.</summary>
        public void Take(TileCoord tile, byte kind, float litres)
        {
            if (!_balls.TryGetValue(tile, out Ball ball))
            {
                return;
            }

            float left = ball.Mix.LitresOf(kind) - litres;
            ball.Mix = With(ball.Mix, kind, left);
            ball.Spilled = With(ball.Spilled, kind, Mathf.Min(ball.Spilled.LitresOf(kind), left));
            Store(ball);
        }

        /// <summary>Puts a ball over its tile, in place of any other.</summary>
        public void Put(in Ball ball) => Store(ball);

        public bool Remove(TileCoord tile, out Ball ball)
        {
            bool isThere = _balls.Remove(tile, out ball);
            if (isThere)
            {
                _changed.Add(tile);
            }

            return isThere;
        }

        public void RemoveAll()
        {
            _changed.UnionWith(_balls.Keys);
            _balls.Clear();
        }

        /// <summary>
        /// Every ball that floats spills: adds what falls to <paramref name="falling"/>. False if none does. Clients hear of it
        /// as a fall, or as balls that changed when <paramref name="isSeen"/> is off.
        /// </summary>
        public bool Drop(List<Ball> falling, bool isSeen = true)
        {
            _tiles.Clear();
            _tiles.AddRange(_balls.Keys);
            bool isAny = false;
            foreach (TileCoord tile in _tiles)
            {
                Ball ball = _balls[tile];
                if (ball.IsSpilled)
                {
                    continue;
                }

                isAny = true;
                falling.Add(new Ball { Tile = tile, FloorY = ball.FloorY, Mix = ball.Floating });
                ball.Spilled = ball.Mix;
                _balls[tile] = ball;
                if (!isSeen)
                {
                    _changed.Add(tile);
                }
            }

            return isAny;
        }

        /// <summary>Fills <paramref name="into"/> with the balls that changed since last asked; one that went has no litres.</summary>
        public bool TakeChanges(List<FloatingLiquidSnapshot> into)
        {
            into.Clear();
            foreach (TileCoord tile in _changed)
            {
                into.Add(Snapshot(_balls.TryGetValue(tile, out Ball ball) ? ball : new Ball { Tile = tile }));
            }

            _changed.Clear();
            return into.Count > 0;
        }

        public FloatingLiquidSnapshot[] Snapshot()
        {
            FloatingLiquidSnapshot[] all = new FloatingLiquidSnapshot[_balls.Count];
            int next = 0;
            foreach (Ball ball in _balls.Values)
            {
                all[next++] = Snapshot(ball);
            }

            return all;
        }

        private static FloatingLiquidSnapshot Snapshot(in Ball ball)
        {
            FloorLiquidTileSnapshot mix = new() { Tile = ball.Tile, FloorY = ball.FloorY };
            mix.SetMix(ball.Mix);
            return new FloatingLiquidSnapshot { Ball = mix, IsSpilled = ball.IsSpilled };
        }

        // The mix with this many litres of a kind it holds.
        private static FloorLiquidMix With(in FloorLiquidMix mix, byte kind, float litres)
        {
            FloorLiquidMix changed = mix;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (changed.Kinds[slot] == kind)
                {
                    bool isGone = litres < FloorLiquidTiles.DryLitres;
                    changed.Litres[slot] = isGone ? 0f : litres;
                    changed.Kinds[slot] = isGone ? 0 : kind;
                }
            }

            return changed;
        }

        private void Store(in Ball ball)
        {
            _changed.Add(ball.Tile);
            if (ball.Mix.Total < FloorLiquidTiles.DryLitres)
            {
                _balls.Remove(ball.Tile);
                return;
            }

            _balls[ball.Tile] = ball;
        }
    }

    /// <summary>One ball as the server sends it. One with no litres is gone.</summary>
    public struct FloatingLiquidSnapshot
    {
        /// <summary>Its tile, floor and mix.</summary>
        public FloorLiquidTileSnapshot Ball;

        /// <summary>All of it lies on the floor already: shown only to who looks at the Liquids tab.</summary>
        public bool IsSpilled;
    }
}
