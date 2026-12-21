using System.Collections.Generic;
using SS3D.Systems.Substances;
using Unity.Burst;
using Unity.Collections;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>How a kind of liquid lies, runs and dries (<see cref="FloorLiquidTraits"/>), blittable for the step's job.</summary>
    internal struct FloorLiquidKind
    {
        public float Thickness;
        public float Flow;
        public float DrySeconds;
        public FloorLiquidDrying Drying;

        // J/K a litre of it holds as liquid.
        public float HeatPerLitre;

        /// <summary>
        /// The kinds' table, by byte, for jobs: dispose it. Without <paramref name="heatPerLitre"/>, or where it has none, a
        /// kind holds as much heat as water.
        /// </summary>
        public static NativeArray<FloorLiquidKind> Table(IReadOnlyList<FloorLiquidTraits> traits, IReadOnlyList<float> heatPerLitre)
        {
            var table = new NativeArray<FloorLiquidKind>(traits.Count, Allocator.Persistent);
            for (int kind = 0; kind < traits.Count; kind++)
            {
                FloorLiquidTraits each = traits[kind];
                float heat = heatPerLitre != null && kind < heatPerLitre.Count ? heatPerLitre[kind] : 0f;
                table[kind] = new FloorLiquidKind
                {
                    Thickness = each.Thickness, Flow = each.Flow, DrySeconds = each.DrySeconds, Drying = each.Drying,
                    HeatPerLitre = heat > 0f ? heat : FloorLiquidTileHeat.WaterHeatPerLitre,
                };
            }

            return table;
        }
    }

    /// <summary>
    /// One step of the floor's liquid (<see cref="FloorLiquidTiles.Step"/>), in Burst on the store's arrays
    /// (2026-12_matter-model.md, Decisions 51 and 52): the wind over every wet tile, then every awake tile gives what it
    /// holds over its film to lower neighbours and the wind drives a share of the rest downwind, then each change lands in the
    /// order it was first written, and quiet tiles sleep. Every tile spreads from the step's start, so the order tiles are
    /// walked in moves no litre. A tile the step wets is listed in <see cref="FloorLiquidStore.NewWet"/>: its edges are the
    /// terrain's, filled in on the main thread before anything reads them. A tile's spread is held to what may run of what
    /// it holds over its film (Decision 51), so a step makes no liquid. A kind with no place among the four of the tile beside
    /// doesn't run there (Decision 85), so it turns none into another either.
    /// </summary>
    [BurstCompile]
    internal struct FloorLiquidStepJob : IJob
    {
        // A tile that changes less than this in a step is quiet; quiet this many steps in a row, it sleeps.
        public const float StillLitres = 0.0005f;
        private const int QuietSteps = 5;

        /// <summary>
        /// Tiles whose heads differ by no more than this share of the higher one are level: nothing runs between them, so a deep
        /// flood comes to rest instead of passing a few millilitres about for minutes.
        /// </summary>
        public const float LevelShare = 0.001f;

        // Where liquid that runs in comes to lie: this far from the tile's middle toward the side it came from.
        private const float EntryInset = 0.3f;

        /// <summary>The biggest share of a difference that may cross an edge in a step: over it a tile can give more than it holds.</summary>
        public const float MostFlow = 0.16f;

        // Wind-driven liquid comes in this far from the middle, at the edge it crossed, and what runs against a wall
        // piles up this far from the middle.
        private const float BlownInset = 0.45f;
        private const float PiledInset = 0.35f;

        // Litres wind takes over an edge for each metre run, besides its share: the last of a pool goes too, in a moment
        // rather than ever more slowly.
        private const float LeastBlown = 0.25f;

        // A tile's liquid changing speed by less than this, in metres per second, isn't news.
        private const float SameRun = 0.04f;

        public NativeArray<FloorLiquidCell> Cells;
        [ReadOnly] public NativeArray<FloorLiquidLinks> Links;
        public NativeArray<int> WetSlots;
        public NativeArray<int> AwakeSlots;
        public NativeList<int> Wet;
        public NativeList<int> Awake;
        [ReadOnly] public NativeArray<Vector2> Wind;
        [ReadOnly] public NativeArray<FloorLiquidKind> Kinds;
        public NativeArray<FloorLiquidChange> Changes;
        public NativeArray<int> ChangeStamps;
        public NativeArray<int> BlownStamps;
        public NativeList<int> Order;
        public NativeList<int> Changed;
        public NativeList<int> Gone;
        public NativeList<int> Touched;
        public NativeList<int> NewWet;

        /// <summary>
        /// What runs into space stays on its tile and goes into <see cref="Lost"/>, and a tile left with too little to lie
        /// wet stays in <see cref="Gone"/>, for the ledger to take both (Decision 84); false takes them off here.
        /// </summary>
        public bool Book;

        /// <summary>
        /// Out, with <see cref="Book"/>: what runs into space, and traces that kept a place from a kind that would have run in.
        /// </summary>
        public NativeList<FloorLiquidLost> Lost;

        /// <summary>Out: [0] 1 if any tile changed, [1] litres the deepest wet tile holds over its film, left as it was by an <see cref="Extra"/> spread.</summary>
        public NativeArray<float> Result;

        /// <summary>This step's mark on <see cref="ChangeStamps"/> and <see cref="BlownStamps"/>: one a step, never 0.</summary>
        public int Stamp;

        /// <summary>A further spread in the same step, for a lot of liquid running: no wind, and no tile falls asleep for it.</summary>
        public bool Extra;

        /// <summary>The station has no gravity: nothing spreads, and a tile with more than its film stays awake to run on when it comes back.</summary>
        public bool Weightless;

        public float FilmLitres;
        public float Flow;
        public float WindFrom;
        public float WindPull;

        public void Execute()
        {
            bool changed = !Extra && FeelWind();
            if (Awake.Length > 0)
            {
                Order.Clear();
                Order.AddRange(Awake.AsArray());
                Changed.Clear();
                for (int i = 0; i < Order.Length; i++)
                {
                    int cell = Order[i];
                    FloorLiquidCell tile = Cells[cell];
                    float rest = Spread(cell, tile);
                    if (tile.Run != Vector2.zero && !Extra)
                    {
                        Blow(cell, tile, rest);
                    }
                }

                for (int i = 0; i < Changed.Length; i++)
                {
                    changed |= Apply(Changed[i], Changes[Changed[i]]);
                }

                if (!Extra)
                {
                    changed = Rest() || changed;
                }
            }

            Result[0] = changed ? 1f : 0f;
            if (Extra)
            {
                return;
            }

            float deepest = 0f;
            for (int i = 0; i < Wet.Length; i++)
            {
                FloorLiquidCell tile = Cells[Wet[i]];
                deepest = Mathf.Max(deepest, tile.Litres - tile.Film);
            }

            Result[1] = deepest;
        }

        /// <summary>Joules a kelvin <paramref name="mix"/> holds.</summary>
        public static float CapacityOf(in FloorLiquidMix mix, NativeArray<FloorLiquidKind> kinds)
        {
            float capacity = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                if (mix.Litres[slot] > 0f)
                {
                    capacity += mix.Litres[slot] * kinds[mix.Kinds[slot]].HeatPerLitre;
                }
            }

            return capacity;
        }

        /// <summary>Works out what a tile's mix makes of it, after the mix changed: its heat is left to the caller.</summary>
        public static void Measure(ref FloorLiquidCell tile, NativeArray<FloorLiquidKind> kinds, float filmLitres)
        {
            tile.Mix.DropEmpty();
            tile.Litres = tile.Mix.Total;
            float thickness = 0f;
            float flow = 0f;
            float capacity = 0f;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                float held = tile.Mix.Litres[slot];
                if (held > 0f)
                {
                    FloorLiquidKind kind = kinds[tile.Mix.Kinds[slot]];
                    thickness += held * kind.Thickness;
                    flow += held * kind.Flow;
                    capacity += held * kind.HeatPerLitre;
                }
            }

            tile.Capacity = capacity;

            float total = Mathf.Max(tile.Litres, 1e-6f);
            tile.Film = Mathf.Max(thickness / total * filmLitres, FloorLiquidTiles.DryLitres);
            tile.Flow = flow / total;
        }

        /// <summary>The share of a tile's liquid that may run: not what has dried or frozen.</summary>
        public static float Loose(in FloorLiquidCell tile) =>
            (1f - tile.Dryness) * (1f - Mathf.Min(tile.Frozen / Mathf.Max(tile.Litres, 1e-6f), 1f));

        /// <summary>A side's way out of a tile (0 +Z, 1 +X, 2 −Z, 3 −X).</summary>
        public static Vector2 Toward(int side) => side switch { 0 => Vector2.up, 1 => Vector2.right, 2 => Vector2.down, _ => Vector2.left };

        // The wind over every wet tile, sleeping ones too: one whose wind rose, fell or turned wakes. True if any did.
        private bool FeelWind()
        {
            bool changed = false;
            for (int i = 0; i < Wet.Length; i++)
            {
                int cell = Wet[i];
                FloorLiquidCell tile = Cells[cell];
                Vector2 run = RunAt(Wind[cell], tile);
                if (run == tile.Run || (run != Vector2.zero && (run - tile.Run).sqrMagnitude < SameRun * SameRun))
                {
                    continue;
                }

                tile.Run = run;
                tile.Quiet = 0;
                Store(cell, tile);
                Wake(cell);
                changed = true;
            }

            return changed;
        }

        // How fast the wind over a tile drives its liquid: not at all in a breeze or once it has dried, slower the more
        // slowly it runs, and never over MostRun.
        private Vector2 RunAt(Vector2 wind, in FloorLiquidCell tile)
        {
            float speed = wind.magnitude;
            return speed <= WindFrom
                ? Vector2.zero
                : wind / speed * (Mathf.Min(Mathf.Sqrt(speed - WindFrom) * WindPull, FloorLiquidTiles.MostRun) * Mathf.Min(tile.Flow, 1f) * Loose(tile));
        }

        // Gives what a tile holds over its film to the tiles beside it that hold less over theirs, all of it scaled to what
        // may run of that, as atmos scales a cell's outflows, so no tile gives more than it has. Returns what is left.
        private float Spread(int cell, in FloorLiquidCell tile)
        {
            float rest = tile.Litres;
            float head = tile.Litres - tile.Film;
            if (head <= 0f || Weightless)
            {
                return rest;
            }

            float loose = Loose(tile);
            float share = Mathf.Min(Flow * tile.Flow, MostFlow) * loose;
            FloorLiquidLinks links = Links[cell];
            float4 sides = float4.zero;
            float4 corners = float4.zero;
            // The four sides, then the four corners, which it passes only through a pinch between two walls.
            for (int way = 0; way < 8; way++)
            {
                int bit = 1 << (way & 3);
                if (way < 4 ? (tile.Floors & bit) == 0 && (tile.Spills & bit) == 0 : (tile.Pinches & bit) == 0)
                {
                    continue;
                }

                // A floor with no cell is space to it: what runs there is gone.
                int next = way < 4 ? links.Sides[way] : links.Corners[way - 4];
                bool toFloor = next >= 0 && (way >= 4 || (tile.Floors & bit) != 0);
                bool nextWet = toFloor && WetSlots[next] >= 0;
                float nextHead = nextWet ? Mathf.Max(Cells[next].Litres - Cells[next].Film, 0f) : 0f;
                float pace = way < 4 ? links.SidePace[way] : links.CornerPace[way - 4];
                float flow = nextWet && head - nextHead <= LevelShare * head ? 0f : Mathf.Max(share * pace * (head - nextHead), 0f);
                if (way < 4)
                {
                    sides[way] = flow;
                }
                else
                {
                    corners[way - 4] = flow;
                }
            }

            float total = math.csum(sides) + math.csum(corners);
            float scale = total > head * loose ? head * loose / total : 1f;
            for (int way = 0; way < 8; way++)
            {
                float flow = (way < 4 ? sides[way] : corners[way - 4]) * scale;
                if (flow <= 0f)
                {
                    continue;
                }

                int bit = 1 << (way & 3);
                int next = way < 4 ? links.Sides[way] : links.Corners[way - 4];
                bool toFloor = next >= 0 && (way >= 4 || (tile.Floors & bit) != 0);

                // Too little to wet a dry tile: it stays where it is, and the tile can settle.
                if (toFloor && WetSlots[next] < 0 && flow < FloorLiquidTiles.DryLitres)
                {
                    continue;
                }

                Vector2 from = way < 4 ? Toward((way + 2) % 4) : -FloorLiquidEdges.Corner(way - 4);
                rest -= Give(cell, tile, next, toFloor, flow, from * EntryInset, false);
            }

            return rest;
        }

        // Wind drives a share of a tile's liquid over its downwind edges, and slides what stays toward them. It piles up
        // against an edge that is shut.
        private void Blow(int cell, FloorLiquidCell tile, float rest)
        {
            float left = rest;
            Vector2 at = tile.Entry + tile.Run * FloorLiquidTiles.StepSeconds;
            FloorLiquidLinks links = Links[cell];
            for (int side = 0; side < 4; side++)
            {
                Vector2 toward = Toward(side);
                float along = Vector2.Dot(tile.Run, toward);
                if (along <= 0f)
                {
                    continue;
                }

                int bit = 1 << side;
                if ((tile.Floors & bit) == 0 && (tile.Spills & bit) == 0)
                {
                    float most = Mathf.Max(PiledInset, Vector2.Dot(tile.Entry, toward));
                    at -= toward * Mathf.Max(Vector2.Dot(at, toward) - most, 0f);
                    continue;
                }

                int next = links.Sides[side];
                bool toFloor = next >= 0 && (tile.Floors & bit) != 0;
                float run = along * FloorLiquidTiles.StepSeconds;
                float flow = Mathf.Min(rest * Mathf.Min(run * links.SidePace[side], 0.45f) + LeastBlown * run, left);
                if (flow <= 0f || (toFloor && flow < FloorLiquidTiles.DryLitres && WetSlots[next] < 0))
                {
                    continue;
                }

                // It comes in at the edge, in line with where it lay.
                Vector2 across = new(Mathf.Abs(toward.y), Mathf.Abs(toward.x));
                float gone = Give(cell, tile, next, toFloor, flow, -toward * BlownInset + tile.Entry * across, true);
                left -= gone;
                if (gone > StillLitres)
                {
                    BlownStamps[cell] = Stamp;
                }
            }

            at = new Vector2(Mathf.Clamp(at.x, -0.5f, 0.5f), Mathf.Clamp(at.y, -0.5f, 0.5f));
            if ((at - tile.Entry).sqrMagnitude < 1e-6f)
            {
                return;
            }

            tile.Entry = at;
            Store(cell, tile);
            BlownStamps[cell] = Stamp;
        }

        // This step's change for a cell, a fresh one the first time it is asked for.
        private FloorLiquidChange ChangeOf(int cell)
        {
            if (ChangeStamps[cell] == Stamp)
            {
                return Changes[cell];
            }

            ChangeStamps[cell] = Stamp;
            Changed.Add(cell);
            return default;
        }

        // Writes down that some of a tile's mix runs into the one beside it, coming in at a place there; into space, it is gone.
        // A kind with no place there stays (Decision 85). Returns the litres that go.
        private float Give(int from, in FloorLiquidCell tile, int to, bool toFloor, float litres, Vector2 at, bool isBlown)
        {
            FloorLiquidMix part = tile.Mix.Share(litres);
            FloorLiquidChange left;
            if (!toFloor)
            {
                left = ChangeOf(from);
                left.Out += Book ? float4.zero : part.Litres;
                left.Spilled += Book ? litres : 0f;
                Changes[from] = left;
                for (int slot = 0; Book && slot < FloorLiquidMix.Slots; slot++)
                {
                    Lose(from, part.Kinds[slot], part.Litres[slot], FloorLiquidLoss.Spills);
                }

                return litres;
            }

            FloorLiquidMix arrived = ChangeStamps[to] == Stamp ? Changes[to].In : default;
            part.Litres = Placed(to, arrived, part);
            float going = part.Total;
            if (going <= 0f)
            {
                return 0f;
            }

            left = ChangeOf(from);
            left.Out += part.Litres;
            Changes[from] = left;

            FloorLiquidChange into = ChangeOf(to);
            into.In.Add(part);
            into.DryIn += going * tile.Dryness;
            into.HeatIn += tile.Heat * CapacityOf(part, Kinds) / Mathf.Max(tile.Capacity, 1e-6f);
            if (!into.HasArrival)
            {
                into.HasArrival = true;
                into.FloorY = tile.FloorY;
                into.First = at;
            }

            if (isBlown)
            {
                into.BlownLitres += going;
                into.BlownAt += at * going;
            }

            Changes[to] = into;
            return going;
        }

        // The litres of each kind in part that have a place on a tile, among what it held as the step began and what has run in
        // since. A trace doesn't take the last place, and one that has it, where another needs it, dries off.
        private float4 Placed(int to, FloorLiquidMix arrived, in FloorLiquidMix part)
        {
            FloorLiquidMix there = Cells[to].Mix;
            float4 placed = part.Litres;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                int kind = part.Kinds[slot];
                if (kind == 0 || there.Holds(kind) || arrived.Holds(kind))
                {
                    continue;
                }

                int held = there.KindsWith(arrived);
                if (held < FloorLiquidMix.Slots - 1 || (held < FloorLiquidMix.Slots && part.Litres[slot] >= FloorLiquidMix.Trace))
                {
                    arrived.TryAdd(kind, part.Litres[slot]);
                    continue;
                }

                placed[slot] = 0f;
                for (int other = 0; Book && part.Litres[slot] >= FloorLiquidMix.Trace && other < FloorLiquidMix.Slots; other++)
                {
                    if (there.Litres[other] < FloorLiquidMix.Trace)
                    {
                        Lose(to, there.Kinds[other], there.Litres[other], FloorLiquidLoss.Dries);
                    }
                }
            }

            return placed;
        }

        private void Lose(int cell, int kind, float litres, FloorLiquidLoss how)
        {
            if (kind != 0 && litres > 0f)
            {
                Lost.Add(new FloorLiquidLost { Cell = cell, Kind = (byte)kind, Litres = litres, How = how });
            }
        }

        // Puts a step's change into a tile. True if it moved enough to count.
        private bool Apply(int cell, in FloorLiquidChange change)
        {
            FloorLiquidCell tile;
            if (WetSlots[cell] < 0)
            {
                tile = new FloorLiquidCell
                {
                    FloorY = change.FloorY,
                    Entry = change.BlownLitres > 0f ? change.BlownAt / change.BlownLitres : change.First,
                };
                NewWet.Add(cell);
            }
            else
            {
                tile = Cells[cell];
                if (change.BlownLitres > 0f)
                {
                    // It lies between what was there and what the wind brought.
                    tile.Entry = (tile.Entry * tile.Litres + change.BlownAt) / (tile.Litres + change.BlownLitres);
                }
            }

            float4 kept = math.max(tile.Mix.Litres - change.Out, 0f);
            float left = math.csum(kept);
            float into = change.In.Total;
            tile.Dryness = (left * tile.Dryness + change.DryIn) / Mathf.Max(left + into, 1e-6f);
            tile.Mix.Litres = kept;
            float heat = tile.Capacity > 0f ? tile.Heat * CapacityOf(tile.Mix, Kinds) / tile.Capacity : 0f;
            tile.Mix.DropEmpty();
            tile.Mix.Add(change.In);
            Measure(ref tile, Kinds, FilmLitres);
            tile.Heat = heat + change.HeatIn;

            // As much may run in as out, and change what it is.
            bool moved = Mathf.Max(into, math.csum(change.Out) + change.Spilled) > StillLitres;
            if (moved)
            {
                tile.Quiet = 0;
            }

            Store(cell, tile);
            if (moved)
            {
                WakeAround(cell);
            }

            return moved;
        }

        // Puts quiet tiles to sleep and takes dried-up ones away, after a step. True if any went or the wind moved any.
        private bool Rest()
        {
            bool changed = false;
            Gone.Clear();
            for (int i = 0; i < Order.Length; i++)
            {
                int cell = Order[i];
                if (WetSlots[cell] < 0)
                {
                    continue;
                }

                FloorLiquidCell tile = Cells[cell];
                if (tile.Litres < FloorLiquidTiles.DryLitres)
                {
                    Gone.Add(cell);
                    continue;
                }

                // Wind may drive as much into a tile as out of it.
                if (BlownStamps[cell] == Stamp)
                {
                    changed = true;
                    continue;
                }

                if (Weightless && tile.Litres - tile.Film > StillLitres)
                {
                    continue;
                }

                if (ChangeStamps[cell] == Stamp
                    && Mathf.Max(Changes[cell].In.Total, math.csum(Changes[cell].Out) + Changes[cell].Spilled) > StillLitres)
                {
                    continue;
                }

                tile.Quiet++;
                Cells[cell] = tile;
                if (tile.Quiet >= QuietSteps)
                {
                    FloorLiquidList.Remove(Awake, AwakeSlots, cell);
                }
            }

            for (int i = 0; i < Gone.Length; i++)
            {
                if (!Book)
                {
                    Remove(Gone[i]);
                }

                changed = true;
            }

            return changed;
        }

        private void Store(int cell, in FloorLiquidCell tile)
        {
            FloorLiquidList.Add(Wet, WetSlots, cell);
            Cells[cell] = tile;
            Touched.Add(cell);
        }

        private void Remove(int cell)
        {
            FloorLiquidList.Remove(Awake, AwakeSlots, cell);
            FloorLiquidList.Remove(Wet, WetSlots, cell);
            Cells[cell] = default;
            Touched.Add(cell);
        }

        private void Wake(int cell)
        {
            if (WetSlots[cell] >= 0)
            {
                FloorLiquidList.Add(Awake, AwakeSlots, cell);
            }
        }

        // Wakes a tile and the wet ones round it, a tile past a corner only if a pinch leads from it back here.
        private void WakeAround(int cell)
        {
            Wake(cell);
            FloorLiquidLinks links = Links[cell];
            for (int way = 0; way < 8; way++)
            {
                int next = way < 4 ? links.Sides[way] : links.Corners[way - 4];
                if (next >= 0 && WetSlots[next] >= 0 && (way < 4 || (Cells[next].Pinches & (1 << ((way - 2) % 4))) != 0))
                {
                    Wake(next);
                }
            }
        }
    }
}
