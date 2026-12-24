using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>
    /// The footprints, drips and mopped films on the station's floors, as the server keeps them: too little liquid to pool, so they lie
    /// where they were left rather than running (<see cref="FloorLiquidTiles"/>). The newest <see cref="Most"/> are kept,
    /// and the newest <see cref="MostOnTile"/> on any one tile, so a busy doorway doesn't use up the rest of the station's.
    /// Those of a liquid that dries up are gone once they have; the others stay.
    /// </summary>
    public sealed class FloorMarks
    {
        public const int Most = 4096;
        public const int MostOnTile = 24;

        // A mark is a thin smear: it dries in this share of the time a pool of the same takes.
        private const float DryShare = 0.25f;

        private readonly IReadOnlyList<FloorLiquidTraits> _kinds;
        private readonly FloorMark[] _marks = new FloorMark[Most];
        private readonly float[] _laid = new float[Most];
        private readonly float[] _goneAt = new float[Most];
        private readonly Dictionary<Vector2Int, List<ushort>> _tiles = new();
        private readonly HashSet<ushort> _changed = new();
        private readonly List<ushort> _leaving = new();

        private int _next;

        /// <param name="kinds">Each kind's traits, by its byte (<see cref="FloorLiquidKinds.Traits"/>).</param>
        public FloorMarks(IReadOnlyList<FloorLiquidTraits> kinds)
        {
            _kinds = kinds;
        }

        public int Count { get; private set; }

        /// <summary>
        /// How a mark of <paramref name="mix"/> dries: in how many seconds, infinity if it stays wet, and whether anything is
        /// left of it then.
        /// </summary>
        public static (float Seconds, bool LeavesStain) Drying(IReadOnlyList<FloorLiquidTraits> kinds, in FloorLiquidMix mix)
        {
            float dries = 0f;
            bool leaves = false;
            for (int slot = 0; slot < FloorLiquidMix.Slots; slot++)
            {
                int kind = mix.Kinds[slot];
                if (kind <= 0 || kind >= kinds.Count || mix.Litres[slot] <= 0f)
                {
                    continue;
                }

                FloorLiquidTraits traits = kinds[kind];
                leaves |= traits.Drying != FloorLiquidDrying.DriesUp;
                if (traits.Drying != FloorLiquidDrying.Stays)
                {
                    dries = Mathf.Max(dries, traits.DrySeconds * DryShare);
                }
            }

            return (dries > 0f ? dries : float.PositiveInfinity, leaves);
        }

        /// <summary>How many drips lie on a tile.</summary>
        public int DripsOn(Vector2Int tile)
        {
            int drips = 0;
            if (_tiles.TryGetValue(tile, out List<ushort> here))
            {
                foreach (ushort slot in here)
                {
                    drips += _marks[slot].Shape == FloorMarkShape.Drip ? 1 : 0;
                }
            }

            return drips;
        }

        /// <summary>
        /// The latest film a mop or a spray left on a tile, and how far it has dried by <paramref name="now"/>, 0 to 1. False if there is none.
        /// </summary>
        public bool TryGetFilm(Vector2Int tile, float now, out FloorLiquidMix mix, out float dryness)
        {
            mix = default;
            dryness = 0f;
            if (!_tiles.TryGetValue(tile, out List<ushort> here))
            {
                return false;
            }

            float laid = float.NegativeInfinity;
            foreach (ushort slot in here)
            {
                FloorMark mark = _marks[slot];
                if (mark.IsFilm && _laid[slot] > laid)
                {
                    laid = _laid[slot];
                    mix = FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f);
                    dryness = Mathf.Clamp01((now - laid) / Drying(_kinds, mix).Seconds);
                }
            }

            return laid > float.NegativeInfinity;
        }

        /// <summary>True if any mark on the tile is mess a cleaning bot takes (<see cref="FloorMess"/>).</summary>
        public bool HasMess(Vector2Int tile)
        {
            if (!_tiles.TryGetValue(tile, out List<ushort> here))
            {
                return false;
            }

            foreach (ushort slot in here)
            {
                FloorMark mark = _marks[slot];
                if (FloorMess.Any(_kinds, FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f)))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>Takes every mark off a tile (it is mopped). True if there were any.</summary>
        public bool Wipe(Vector2Int tile)
        {
            if (!_tiles.TryGetValue(tile, out List<ushort> here))
            {
                return false;
            }

            _leaving.Clear();
            _leaving.AddRange(here);
            foreach (ushort slot in _leaving)
            {
                Remove(slot);
            }

            return true;
        }

        /// <summary>Lays a mark at <paramref name="now"/> seconds, in the place of the tile's or the station's oldest if it has to.</summary>
        public void Add(FloorMark mark, float now)
        {
            if (mark.Strength == 0)
            {
                return;
            }

            ushort slot = SlotFor(mark.Tile);
            Remove(slot);
            mark.Slot = slot;
            mark.Age = 0;
            _marks[slot] = mark;
            _laid[slot] = now;
            (float seconds, bool leavesStain) = Drying(_kinds, FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f));
            _goneAt[slot] = leavesStain ? float.PositiveInfinity : now + seconds;
            if (!_tiles.TryGetValue(mark.Tile, out List<ushort> here))
            {
                _tiles[mark.Tile] = here = new List<ushort>();
            }

            here.Add(slot);
            Count++;
            _changed.Add(slot);
        }

        /// <summary>Takes away the marks that have dried up by <paramref name="now"/>, and those on a tile that is no floor any more.</summary>
        public void Recheck(float now, Func<Vector2Int, bool> isFloor)
        {
            _leaving.Clear();
            foreach (KeyValuePair<Vector2Int, List<ushort>> tile in _tiles)
            {
                bool hasFloor = isFloor(tile.Key);
                foreach (ushort slot in tile.Value)
                {
                    if (!hasFloor || _goneAt[slot] <= now)
                    {
                        _leaving.Add(slot);
                    }
                }
            }

            foreach (ushort slot in _leaving)
            {
                Remove(slot);
            }
        }

        public void Clear()
        {
            Array.Clear(_marks, 0, Most);
            _tiles.Clear();
            _changed.Clear();
            _next = 0;
            Count = 0;
        }

        /// <summary>Every mark, for a client that has none of them yet.</summary>
        public FloorMark[] Snapshot(float now)
        {
            FloorMark[] all = new FloorMark[Count];
            int i = 0;
            for (ushort slot = 0; slot < Most && i < all.Length; slot++)
            {
                if (_marks[slot].Strength > 0)
                {
                    all[i++] = Aged(slot, now);
                }
            }

            return all;
        }

        /// <summary>Fills <paramref name="changes"/> with the slots that changed since they were last taken. False if none did.</summary>
        public bool TakeChanges(List<FloorMark> changes, float now)
        {
            changes.Clear();
            foreach (ushort slot in _changed)
            {
                changes.Add(Aged(slot, now));
            }

            _changed.Clear();
            return changes.Count > 0;
        }

        private FloorMark Aged(ushort slot, float now)
        {
            FloorMark mark = _marks[slot];
            mark.Slot = slot;
            mark.Age = mark.Strength == 0 ? (ushort)0 : (ushort)Mathf.Clamp(Mathf.RoundToInt(now - _laid[slot]), 0, ushort.MaxValue);
            return mark;
        }

        // A tile's oldest once it has its share, else the next one round the station.
        private ushort SlotFor(Vector2Int tile)
        {
            if (_tiles.TryGetValue(tile, out List<ushort> here) && here.Count >= MostOnTile)
            {
                return here[0];
            }

            ushort slot = (ushort)_next;
            _next = (_next + 1) % Most;
            return slot;
        }

        private void Remove(ushort slot)
        {
            if (_marks[slot].Strength == 0)
            {
                return;
            }

            Vector2Int tile = _marks[slot].Tile;
            if (_tiles.TryGetValue(tile, out List<ushort> here))
            {
                here.Remove(slot);
                if (here.Count == 0)
                {
                    _tiles.Remove(tile);
                }
            }

            _marks[slot] = default;
            Count--;
            _changed.Add(slot);
        }
    }
}
