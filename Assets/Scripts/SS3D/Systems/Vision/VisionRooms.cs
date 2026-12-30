using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// The room view of the field of view (systems/fov.md Rooms): the room you stand in, with every room open to it and
    /// what is straight across a window from there. With line of sight on, what is in sight is what
    /// <see cref="VisionTileSight"/> reaches from the floor round you, glass included, and the whole room behind each open
    /// door near you, so that what you see through one doesn't move as you do. Tile based; the shader draws it through
    /// <see cref="VisionField"/>.
    /// </summary>
    public sealed class VisionRooms
    {
        // A tile as _VisionTiles holds it: its state, plus Wall for a wall, window or shut door.
        public const byte Wall = 1;

        /// <summary>Not your room: black.</summary>
        public const byte Unseen = 0;

        /// <summary>Your room, but out of your sight: dimmed, with no people, items or wall mounts in it.</summary>
        public const byte Shaded = 2;

        public const byte Seen = 4;

        /// <summary>How far from a door the room behind it shows, in tiles.</summary>
        private const int RevealRadius = 10;

        /// <summary>How much further than it took to show one a door stays shown, so it doesn't flicker.</summary>
        private const float HoldMargin = 3f;

        // What a tile of _sight holds: seen along a line, or as part of the room behind a door or window.
        private const byte InLine = 1;
        private const byte Revealed = 2;

        /// <summary>Slack for a face lying on a tile edge or down the middle of a wall, so rounding doesn't black it out.</summary>
        private const float EdgeSlack = 0.02f;

        private static readonly Vector2Int[] Cardinals = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        private readonly Queue<int> _open = new();
        private readonly List<int> _acrossPanes = new();
        private readonly List<Vector2Int> _eyes = new();
        private byte[] _sight = Array.Empty<byte>();

        // Doors to show the room behind, by grid index; those shown last time, by tile of the map.
        private readonly Queue<int> _openings = new();
        private readonly HashSet<int> _offered = new();
        private readonly HashSet<Vector2Int> _held = new();
        private readonly List<int> _room = new();
        private readonly List<int> _nearSide = new();
        private readonly HashSet<int> _inRoom = new();
        private readonly List<int> _compartment = new();
        // Each tile of the floor you're on, with the steps it takes to walk there.
        private readonly Dictionary<int, int> _yours = new();

        // What the last Fill was asked and what it answered: most frames nothing changed, so it is not worked out again.
        private (Vector2Int Eye, Vector2Int From, bool LineOfSight, float Spread, float DoorRange, Vector2Int Origin) _asked;
        private SightTileKind[] _askedKinds = Array.Empty<SightTileKind>();
        private byte[] _answer = Array.Empty<byte>();

        /// <summary>The state of a tile <see cref="Fill"/> wrote, without its wall bit.</summary>
        public static byte State(byte tile) => (byte)(tile & ~Wall);

        /// <summary>The doors shown last time are not held on to: their tiles are another map's now.</summary>
        public void Forget() => _held.Clear();

        /// <summary>
        /// Writes what each tile of the <paramref name="size"/> square is into <paramref name="tiles"/>, seen from
        /// <paramref name="eye"/> (a tile of the grid) standing <paramref name="offset"/> from that tile's centre.
        /// Without <paramref name="lineOfSight"/> the whole room is in sight. With it, sight is taken from the floor
        /// within <paramref name="spread"/> tiles of you, and the room behind each open door within
        /// <paramref name="doorRange"/> tiles shows whole; 0 looks through doors in a line instead. Glass is always looked
        /// through in a line, however far.
        /// <paramref name="origin"/> is the tile of entry 0 on the viewer's map, so a door once shown is known again.
        /// </summary>
        public void Fill(SightTileKind[] kinds, byte[] tiles, int size, Vector2Int eye, Vector2 offset, bool lineOfSight,
            float spread = 0f, float doorRange = 0f, Vector2Int origin = default)
        {
            Vector2Int from = EyeFloor(kinds, size, eye, offset);
            var asked = (eye, from, lineOfSight, spread, doorRange, origin);
            if (asked == _asked && MemoryMarshal.AsBytes(kinds.AsSpan()).SequenceEqual(MemoryMarshal.AsBytes(_askedKinds.AsSpan())))
            {
                _answer.CopyTo(tiles, 0);
                return;
            }

            Array.Clear(tiles, 0, tiles.Length);
            _open.Clear();
            _acrossPanes.Clear();

            // Your own tile always shows, a wall's included when you hug it.
            tiles[eye.x + (eye.y * size)] = from == eye ? (byte)0 : Seen;
            Seed(tiles, from.x + (from.y * size));
            Flood(kinds, tiles, size, !lineOfSight);

            // Without line of sight, what is across a window is in the room view, but no further window from there:
            // space would otherwise show every room on the hull that has one.
            foreach (int index in _acrossPanes)
                Seed(tiles, index);
            Flood(kinds, tiles, size, false);

            if (lineOfSight)
            {
                CastSight(kinds, size, eye, from, spread, doorRange);
                if (doorRange > 0f)
                    RevealRooms(kinds, size, from, doorRange, origin);
            }

            for (int i = 0; i < tiles.Length; i++)
            {
                bool inRoom = tiles[i] != 0;
                byte state = !lineOfSight ? (inRoom ? Seen : Unseen)
                    : _sight[i] != 0 ? Seen
                    : inRoom ? Shaded
                    : Unseen;
                tiles[i] = (byte)(state | (IsOpen(kinds[i]) ? 0 : Wall));
            }

            _asked = asked;
            if (_answer.Length != tiles.Length)
            {
                _askedKinds = new SightTileKind[kinds.Length];
                _answer = new byte[tiles.Length];
            }

            kinds.CopyTo(_askedKinds, 0);
            tiles.CopyTo(_answer, 0);
        }

        /// <summary>
        /// Whether <paramref name="point"/>, in the coordinates of the grid's map, is in sight, given the grid from <see cref="Fill"/> whose entry 0 is
        /// the tile <paramref name="origin"/>.
        /// </summary>
        public static bool IsVisible(byte[] tiles, int size, Vector2Int origin, float floorY, Vector3 point)
        {
            Vector2 ground = new(point.x, point.z);
            if (StateAt(tiles, size, origin, ground) == Seen)
                return true;

            return point.y > floorY + VisionSubSystem.WallMinHeight
                && (StateAt(tiles, size, origin, ground + new Vector2(EdgeSlack, 0f)) == Seen
                    || StateAt(tiles, size, origin, ground - new Vector2(EdgeSlack, 0f)) == Seen
                    || StateAt(tiles, size, origin, ground + new Vector2(0f, EdgeSlack)) == Seen
                    || StateAt(tiles, size, origin, ground - new Vector2(0f, EdgeSlack)) == Seen);
        }

        /// <summary>
        /// A point's state: its tile's. In a wall, window or shut door it is that of the floor on the side of it the
        /// point is on, so the far side of a wall stays hidden.
        /// </summary>
        internal static byte StateAt(byte[] tiles, int size, Vector2Int origin, Vector2 point)
        {
            Vector2Int tile = new(Mathf.FloorToInt(point.x + 0.5f), Mathf.FloorToInt(point.y + 0.5f));
            Vector2Int cell = tile - origin;
            byte value = At(tiles, size, cell);
            if (IsFloor(value) || State(value) == Unseen)
                return State(value);

            Vector2 offset = point - tile;
            Vector2Int step = new(offset.x < 0f ? -1 : 1, offset.y < 0f ? -1 : 1);
            byte alongX = At(tiles, size, cell + new Vector2Int(step.x, 0));
            byte alongZ = At(tiles, size, cell + new Vector2Int(0, step.y));

            if (IsFloor(alongX) && IsFloor(alongZ))
            {
                // Floor both ways: the end of a wall or a pillar. A wall is cut along the way it runs.
                bool runsX = !IsFloor(At(tiles, size, cell - new Vector2Int(step.x, 0)));
                bool runsZ = !IsFloor(At(tiles, size, cell - new Vector2Int(0, step.y)));
                bool useX = runsX == runsZ ? Mathf.Abs(offset.x) > Mathf.Abs(offset.y) : runsZ;
                return State(useX ? alongX : alongZ);
            }

            if (IsFloor(alongX))
                return State(alongX);
            if (IsFloor(alongZ))
                return State(alongZ);

            byte corner = At(tiles, size, cell + step);
            return IsFloor(corner) ? State(corner) : Unseen;
        }

        private static bool IsFloor(byte value) => (value & Wall) == 0;

        /// <summary>Outside the grid counts as a wall out of sight.</summary>
        private static byte At(byte[] tiles, int size, Vector2Int cell) =>
            Inside(size, cell) ? tiles[cell.x + (cell.y * size)] : (byte)(Unseen | Wall);

        private static bool Inside(int size, Vector2Int cell) =>
            cell.x >= 0 && cell.y >= 0 && cell.x < size && cell.y < size;

        /// <summary>Floor, an open door's included.</summary>
        private static bool IsOpen(SightTileKind kind) => kind <= SightTileKind.Doorway;

        // Either sort of open door: both have a room behind to show.
        private static bool IsDoorway(SightTileKind kind) => kind is SightTileKind.GlassDoorway or SightTileKind.Doorway;

        private static bool IsClear(SightTileKind[] kinds, int size, Vector2Int cell) =>
            Inside(size, cell) && IsOpen(kinds[cell.x + (cell.y * size)]);

        /// <summary>
        /// The floor to look and walk from. Hugging a wall or a shut door puts the eye inside its tile, so it is then
        /// the floor on the side the eye stands, never the other one.
        /// </summary>
        private static Vector2Int EyeFloor(SightTileKind[] kinds, int size, Vector2Int eye, Vector2 offset)
        {
            if (IsClear(kinds, size, eye))
                return eye;

            Vector2Int alongX = new(offset.x < 0f ? -1 : 1, 0);
            Vector2Int alongZ = new(0, offset.y < 0f ? -1 : 1);
            bool xFirst = Mathf.Abs(offset.x) >= Mathf.Abs(offset.y);

            if (IsClear(kinds, size, eye + (xFirst ? alongX : alongZ)))
                return eye + (xFirst ? alongX : alongZ);
            if (IsClear(kinds, size, eye + (xFirst ? alongZ : alongX)))
                return eye + (xFirst ? alongZ : alongX);
            if (IsClear(kinds, size, eye + alongX + alongZ))
                return eye + alongX + alongZ;

            foreach (Vector2Int direction in Cardinals)
            {
                if (IsClear(kinds, size, eye + direction))
                    return eye + direction;
            }

            return eye;
        }

        /// <summary>
        /// Line of sight from the floor you're on, <paramref name="from"/>, and all the floor you could walk to within
        /// <paramref name="spread"/> tiles of it, with the walls around every floor tile reached. From tile middles only,
        /// so sight changes when you step to another tile and not as you move about in one. With a
        /// <paramref name="doorRange"/>, open doors end the line: <see cref="RevealRooms"/> takes it from there.
        /// </summary>
        private void CastSight(SightTileKind[] kinds, int size, Vector2Int eye, Vector2Int from, float spread, float doorRange)
        {
            if (_sight.Length != kinds.Length)
                _sight = new byte[kinds.Length];

            bool doorsStop = doorRange > 0f;
            _eyes.Clear();
            _eyes.Add(from);
            // Breadth first over the floor; an open door is walked through only when sight goes through it too.
            for (int i = 0; i < _eyes.Count; i++)
            {
                foreach (Vector2Int direction in Cardinals)
                {
                    Vector2Int next = _eyes[i] + direction;
                    if ((next - from).sqrMagnitude <= spread * spread && Inside(size, next)
                        && IsClear(kinds, size, next) && !(doorsStop && kinds[next.x + (next.y * size)] == SightTileKind.Doorway)
                        && !_eyes.Contains(next))
                        _eyes.Add(next);
                }
            }

            Array.Clear(_sight, 0, _sight.Length);
            foreach (Vector2Int looking in _eyes)
                VisionTileSight.Cast(kinds, _sight, size, looking, doorsStop);
            _sight[eye.x + (eye.y * size)] = InLine;

            for (int i = 0; i < kinds.Length; i++)
            {
                if (_sight[i] != 0 && IsOpen(kinds[i]) && !(doorsStop && kinds[i] == SightTileKind.Doorway))
                    MarkWallsAround(kinds, _sight, size, new Vector2Int(i % size, i / size), InLine);
            }
        }

        /// <summary>
        /// Shows the whole room behind every open door in sight and within <paramref name="range"/> tiles, as far as
        /// <see cref="RevealRadius"/> from it, and behind those found in there that are within range too. Where another way
        /// round joins the room to yours, each tile belongs to the side of the door it is the shorter walk from, so opening
        /// a door shows nothing more of your own side.
        /// </summary>
        private void RevealRooms(SightTileKind[] kinds, int size, Vector2Int from, float range, Vector2Int origin)
        {
            FindCompartment(kinds, size, from);
            _openings.Clear();
            _offered.Clear();
            for (int i = 0; i < kinds.Length; i++)
            {
                if (_sight[i] != 0)
                    Offer(kinds, size, i, from, range, origin);
            }

            while (_openings.Count > 0)
            {
                int index = _openings.Dequeue();
                Vector2Int opening = new(index % size, index / size);
                _room.Clear();
                _inRoom.Clear();
                _nearSide.Clear();
                bool joined = false;
                foreach (Vector2Int direction in Cardinals)
                {
                    Vector2Int next = opening + direction;
                    if (!Inside(size, next))
                        continue;

                    int cell = next.x + (next.y * size);
                    // The other half of a double door; else the floor on the far side from the room you're in.
                    if (IsDoorway(kinds[cell]))
                    {
                        _sight[cell] = InLine;
                        Offer(kinds, size, cell, from, range, origin);
                    }
                    else if (kinds[cell] == SightTileKind.Clear)
                    {
                        _inRoom.Add(cell);
                        bool isFar = IsFarSide(kinds, size, opening, direction);
                        (isFar ? _room : _nearSide).Add(cell);
                        joined |= isFar && _yours.ContainsKey(cell);
                    }
                }

                // A step at a time from both sides, the far one first: whichever reaches a tile first has it. Most rooms
                // are joined by nothing but the door, and need no near side.
                if (joined)
                    AddSidesPastDoors(kinds, size, opening);
                else
                    _nearSide.Clear();
                int far = 0;
                int near = 0;
                while (far < _room.Count)
                {
                    for (int end = _room.Count; far < end; far++)
                        RevealTile(kinds, size, new Vector2Int(_room[far] % size, _room[far] / size), opening, from, range, origin);
                    for (int end = _nearSide.Count; near < end; near++)
                        Spread(kinds, size, new Vector2Int(_nearSide[near] % size, _nearSide[near] / size), opening, _nearSide);
                }
            }

            _held.Clear();
            foreach (int index in _offered)
                _held.Add(origin + new Vector2Int(index % size, index / size));
        }

        /// <summary>
        /// Whether the floor next to an open door, in <paramref name="direction"/>, is behind it. Floor you can't walk to
        /// without a door always is. When another way round joins both sides (a counter in a gap in the wall, a breach),
        /// it is the side that is no shorter a walk than the other.
        /// </summary>
        private bool IsFarSide(SightTileKind[] kinds, int size, Vector2Int opening, Vector2Int direction)
        {
            Vector2Int side = opening + direction;
            if (!_yours.TryGetValue(side.x + (side.y * size), out int steps))
                return true;

            Vector2Int other = PastDoors(kinds, size, opening, -direction);
            return Inside(size, other) && _yours.TryGetValue(other.x + (other.y * size), out int otherSteps)
                && otherSteps <= steps;
        }

        /// <summary>The first tile in <paramref name="direction"/> that isn't an open door: past a second one straight behind this.</summary>
        private static Vector2Int PastDoors(SightTileKind[] kinds, int size, Vector2Int opening, Vector2Int direction)
        {
            Vector2Int tile = opening + direction;
            while (Inside(size, tile) && IsDoorway(kinds[tile.x + (tile.y * size)]))
                tile += direction;

            return tile;
        }

        /// <summary>Your floor on the other side of a second door touches that door, not this one: it is the near side too.</summary>
        private void AddSidesPastDoors(SightTileKind[] kinds, int size, Vector2Int opening)
        {
            foreach (Vector2Int direction in Cardinals)
            {
                // Only straight back from the far side, not along the wall past the other half of a double door.
                Vector2Int far = opening + direction;
                if (!_room.Contains(far.x + (far.y * size)))
                    continue;

                Vector2Int side = PastDoors(kinds, size, opening, -direction);
                int index = side.x + (side.y * size);
                if (Inside(size, side) && _yours.ContainsKey(index) && _inRoom.Add(index))
                    _nearSide.Add(index);
            }
        }

        /// <summary>
        /// The floor between you and any door or glass, which is what a door doesn't show: you see that by line. Nothing
        /// when you stand in a doorway, so both its sides show.
        /// </summary>
        private void FindCompartment(SightTileKind[] kinds, int size, Vector2Int from)
        {
            _compartment.Clear();
            _yours.Clear();
            int start = from.x + (from.y * size);
            if (kinds[start] != SightTileKind.Clear)
                return;

            _yours.Add(start, 0);
            _compartment.Add(start);
            for (int i = 0; i < _compartment.Count; i++)
            {
                Vector2Int cell = new(_compartment[i] % size, _compartment[i] / size);
                int steps = _yours[_compartment[i]] + 1;
                foreach (Vector2Int direction in Cardinals)
                {
                    Vector2Int next = cell + direction;
                    int index = next.x + (next.y * size);
                    if (Inside(size, next) && kinds[index] == SightTileKind.Clear && _yours.TryAdd(index, steps))
                        _compartment.Add(index);
                }
            }
        }

        /// <summary>One floor tile of a room being shown: it, its walls, and the floor it leads on to.</summary>
        private void RevealTile(SightTileKind[] kinds, int size, Vector2Int tile, Vector2Int opening, Vector2Int from,
            float range, Vector2Int origin)
        {
            _sight[tile.x + (tile.y * size)] = Revealed;
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    Vector2Int around = tile + new Vector2Int(x, y);
                    if (!Inside(size, around))
                        continue;

                    int index = around.x + (around.y * size);
                    if (kinds[index] == SightTileKind.Clear)
                        continue;

                    _sight[index] = InLine;
                    Offer(kinds, size, index, from, range, origin);
                }
            }

            Spread(kinds, size, tile, opening, _room);
        }

        /// <summary>Adds the floor a tile leads on to, in reach of the door and not taken yet, to its side of the door.</summary>
        private void Spread(SightTileKind[] kinds, int size, Vector2Int tile, Vector2Int opening, List<int> side)
        {
            foreach (Vector2Int direction in Cardinals)
            {
                Vector2Int next = tile + direction;
                if (Inside(size, next) && (next - opening).sqrMagnitude <= RevealRadius * RevealRadius
                    && kinds[next.x + (next.y * size)] == SightTileKind.Clear && _inRoom.Add(next.x + (next.y * size)))
                    side.Add(next.x + (next.y * size));
            }
        }

        /// <summary>Queues a door near enough to show what is behind it, once.</summary>
        private void Offer(SightTileKind[] kinds, int size, int index, Vector2Int from, float range, Vector2Int origin)
        {
            if (!IsDoorway(kinds[index]))
                return;

            Vector2Int cell = new(index % size, index / size);
            float limit = _held.Contains(origin + cell) ? range + HoldMargin : range;
            if ((cell - from).sqrMagnitude <= limit * limit && _offered.Add(index))
                _openings.Enqueue(index);
        }

        /// <summary>The walls and windows around a tile, corners included, so a room's corners aren't holes.</summary>
        private static void MarkWallsAround(SightTileKind[] kinds, byte[] marks, int size, Vector2Int cell, byte mark)
        {
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    Vector2Int around = cell + new Vector2Int(x, y);
                    // Not an open door: that is floor, and marking it here would stop a flood from walking through.
                    if (Inside(size, around) && !IsOpen(kinds[around.x + (around.y * size)]))
                        marks[around.x + (around.y * size)] = mark;
                }
            }
        }

        private void Seed(byte[] tiles, int index)
        {
            if (tiles[index] != 0)
                return;

            tiles[index] = Seen;
            _open.Enqueue(index);
        }

        private void Flood(SightTileKind[] kinds, byte[] tiles, int size, bool lookThroughPanes)
        {
            while (_open.Count > 0)
            {
                int index = _open.Dequeue();
                Vector2Int cell = new(index % size, index / size);

                MarkWallsAround(kinds, tiles, size, cell, Seen);

                foreach (Vector2Int direction in Cardinals)
                {
                    Vector2Int next = cell + direction;
                    if (!Inside(size, next))
                        continue;

                    SightTileKind kind = kinds[next.x + (next.y * size)];
                    if (IsOpen(kind))
                        Seed(tiles, next.x + (next.y * size));
                    else if (kind == SightTileKind.Pane && lookThroughPanes)
                        LookThrough(kinds, tiles, size, next, direction);
                }
            }
        }

        /// <summary>Straight on through one window, or a double one, to whatever is behind it.</summary>
        private void LookThrough(SightTileKind[] kinds, byte[] tiles, int size, Vector2Int cell, Vector2Int direction)
        {
            while (Inside(size, cell) && kinds[cell.x + (cell.y * size)] == SightTileKind.Pane)
            {
                tiles[cell.x + (cell.y * size)] = Seen;
                cell += direction;
            }

            if (!Inside(size, cell))
                return;

            int index = cell.x + (cell.y * size);
            if (IsOpen(kinds[index]))
                _acrossPanes.Add(index);
            else
                tiles[index] = Seen;
        }
    }
}
