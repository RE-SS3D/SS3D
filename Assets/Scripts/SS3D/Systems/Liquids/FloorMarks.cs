using System;
using System.Collections.Generic;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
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

        // A coat over a wet film of the same dries after it. Of the time a film takes: what each millilitre adds, the most a coat
        // does and the most they come to. For lube that is /tg/'s 2 s for each unit up to 12, and 5 minutes in all, which its
        // wet floors run down in half as long again (MakeSlippery, wet_floor.dm).
        private const float CoatPerMl = 0.1f;
        private const float MostCoat = 0.6f;
        private const float MostCoats = 15f;

        private readonly IReadOnlyList<FloorLiquidTraits> _kinds;
        private readonly FloorMark[] _marks = new FloorMark[Most];
        private readonly float[] _laid = new float[Most];
        private readonly float[] _goneAt = new float[Most];
        private readonly CellMap<List<ushort>> _tiles = new();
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
        public int DripsOn(TileCoord tile)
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
        public bool TryGetFilm(TileCoord tile, float now, out FloorLiquidMix mix, out float dryness)
        {
            mix = default;
            dryness = 0f;
            if (!_tiles.TryGetValue(tile, out List<ushort> here))
            {
                return false;
            }

            // The latest is the last: how long it has left to dry says nothing of when it was laid.
            int film = here.FindLastIndex(slot => _marks[slot].IsFilm);
            if (film < 0)
            {
                return false;
            }

            FloorMark mark = _marks[here[film]];
            mix = FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f);
            dryness = Mathf.Clamp01((now - _laid[here[film]]) / Drying(_kinds, mix).Seconds);
            return true;
        }

        /// <summary>True if any mark on the tile is mess a cleaning bot takes (<see cref="FloorMess"/>).</summary>
        public bool HasMess(TileCoord tile)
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

        /// <summary>
        /// Takes every mark off a tile (it is mopped), but a film of <paramref name="wetWith"/>, the kind the mop lays there: that
        /// is another coat. True if there were any.
        /// </summary>
        public bool Wipe(TileCoord tile, int wetWith = 0)
        {
            if (!_tiles.TryGetValue(tile, out List<ushort> here))
            {
                return false;
            }

            _leaving.Clear();
            _leaving.AddRange(wetWith == 0 ? here : here.FindAll(slot => !IsFilmOf(slot, wetWith)));
            foreach (ushort slot in _leaving)
            {
                Remove(slot);
            }

            return true;
        }

        /// <summary>
        /// Lays a mark at <paramref name="now"/> seconds, in the place of the tile's or the station's oldest if it has to. A film
        /// of <paramref name="millilitres"/> over a wet one of the same is another coat of it, and lasts the longer.
        /// </summary>
        public void Add(FloorMark mark, float now, float millilitres = 0f)
        {
            if (mark.Strength == 0)
            {
                return;
            }

            FloorLiquidMix mix = FloorLiquidMix.Unpack(mark.Kinds, mark.Shares, 1f);
            (float seconds, bool leavesStain) = Drying(_kinds, mix);
            float laid = mark.IsFilm && !leavesStain ? now + TakeCoats(mark.Tile, mix.Main, now, seconds, millilitres) : now;
            ushort slot = SlotFor(mark.Tile);
            Remove(slot);
            mark.Slot = slot;
            mark.Age = 0;
            _marks[slot] = mark;
            _laid[slot] = laid;
            _goneAt[slot] = leavesStain ? float.PositiveInfinity : laid + seconds;
            if (!_tiles.TryGetValue(mark.Tile, out List<ushort> here))
            {
                _tiles[mark.Tile] = here = new List<ushort>();
            }

            here.Add(slot);
            Count++;
            _changed.Add(slot);
        }

        /// <summary>Takes away the marks that have dried up by <paramref name="now"/>, and those on a tile that is no floor any more.</summary>
        public void Recheck(float now, Func<TileCoord, bool> isFloor)
        {
            _leaving.Clear();
            foreach (KeyValuePair<TileCoord, List<ushort>> tile in _tiles)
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
            mark.Age = mark.Strength == 0 ? (short)0 : (short)Mathf.Clamp(Mathf.RoundToInt(now - _laid[slot]), short.MinValue, short.MaxValue);
            return mark;
        }

        // Takes up the film of kind there is on a tile, for a new coat of it that takes seconds to dry: how long the new one waits
        // before it starts to.
        private float TakeCoats(TileCoord tile, int kind, float now, float seconds, float millilitres)
        {
            int film = _tiles.TryGetValue(tile, out List<ushort> here) ? here.FindLastIndex(slot => IsFilmOf(slot, kind)) : -1;
            if (film < 0)
            {
                return 0f;
            }

            float left = Mathf.Max(_goneAt[here[film]] - now, 0f) + (seconds * Mathf.Min(millilitres * CoatPerMl, MostCoat));
            Remove(here[film]);
            return Mathf.Clamp(left - seconds, 0f, seconds * (MostCoats - 1f));
        }

        private bool IsFilmOf(ushort slot, int kind) =>
            _marks[slot].IsFilm && FloorLiquidMix.Unpack(_marks[slot].Kinds, _marks[slot].Shares, 1f).Main == kind;

        // A tile's oldest once it has its share, else the next one round the station.
        private ushort SlotFor(TileCoord tile)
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

            TileCoord tile = _marks[slot].Tile;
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
