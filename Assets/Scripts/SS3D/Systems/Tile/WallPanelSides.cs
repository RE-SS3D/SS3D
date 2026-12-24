using SS3D.Attributes;
using UnityEngine;

namespace SS3D.Systems.Tile
{
    /// <summary>What covers one side of a wall: the 2021 wall panels, in three shades (each whole or split) or wood.</summary>
    public enum WallPanelKind : byte
    {
        None = 0,
        Metal = 1,
        MetalSplit = 2,
        Dark = 3,
        DarkSplit = 4,
        Light = 5,
        LightSplit = 6,
        Wood = 7,
    }

    /// <summary>
    /// A wall's panelling as the map editor edits it, face by face. Construction's <c>WallPanels</c> is the one there is;
    /// the map editor reaches it through this, so the tile layer doesn't depend on construction.
    /// </summary>
    public interface IWallPanelSides
    {
        /// <summary>A <see cref="WallPanelKind"/> per side, side n in bits 8n..8n+7 (as synced and saved).</summary>
        uint Sides { get; }

        Transform transform { get; }

        WallPanelKind Get(int side);

        /// <summary>Whether <paramref name="side"/> faces open floor (not another wall) and can take a panel.</summary>
        bool IsOpen(int side);

        /// <summary>
        /// The sides one panel fitted to <paramref name="side"/> covers, a bit per side: a classic wall's whole wrap (two
        /// at an outside corner, three at a wall end, four on a pillar), a dual-grid wall's side alone. 0 when the side
        /// joins another wall.
        /// </summary>
        int PanelGroup(int side);

        /// <summary>The open side facing <paramref name="from"/>, or -1 when every side joins another wall.</summary>
        int SideToward(Vector3 from);

        /// <summary>Server: every side at once (map editor undo).</summary>
        void ServerSetSides(uint sides);

        /// <summary>This machine only: draws <paramref name="sides"/> instead of the real panels until <see cref="ClearPreview"/>.</summary>
        void SetPreview(uint sides);

        void ClearPreview();
    }

    /// <summary>The panellable walls by cell, and the per-side bit layout of their <see cref="IWallPanelSides.Sides"/>.</summary>
    public static class WallPanelSides
    {
        [RoundScoped]
        private static readonly CellMap<IWallPanelSides> Registry = new();

        /// <summary>The panellable wall at <paramref name="cell"/> (x east, y north), or null.</summary>
        public static IWallPanelSides At(TileCoord cell) =>
            Registry.TryGetValue(cell, out IWallPanelSides wall) && !IsGone(wall) ? wall : null;

        public static void Register(TileCoord cell, IWallPanelSides wall) => Registry[cell] = wall;

        /// <summary>Forgets <paramref name="wall"/> at <paramref name="cell"/>, unless another wall took the cell since.</summary>
        public static void Unregister(TileCoord cell, IWallPanelSides wall)
        {
            if (Registry.TryGetValue(cell, out IWallPanelSides here) && ReferenceEquals(here, wall))
                Registry.Remove(cell);
        }

        /// <summary>Whether <paramref name="wall"/> is gone: null, or a destroyed component.</summary>
        public static bool IsGone(IWallPanelSides wall) => wall == null || (wall is Object unityObject && unityObject == null);

        /// <summary>
        /// <paramref name="sideMask"/> widened to every side its panels cover (<see cref="IWallPanelSides.PanelGroup"/>),
        /// open sides only. One editor click then panels a classic corner, end or pillar whole, as crew fitting does,
        /// instead of storing one face of a wrap that draws on all of them.
        /// </summary>
        public static int Widen(IWallPanelSides wall, int sideMask)
        {
            int widened = 0;
            for (int side = 0; side < 4; side++)
            {
                if ((sideMask & (1 << side)) != 0)
                    widened |= wall.PanelGroup(side);
            }

            return widened;
        }

        /// <summary>The sides after <paramref name="quarterTurns"/> clockwise: a byte per side, so the bits turn by eight.</summary>
        public static uint Turn(uint sides, int quarterTurns)
        {
            int bits = (quarterTurns & 3) * 8;
            return bits == 0 ? sides : (sides << bits) | (sides >> (32 - bits));
        }

        /// <summary>The sides of a wall two rooms share: those of <paramref name="landing"/>, and what was there where it has none.</summary>
        public static uint Merge(uint standing, uint landing)
        {
            for (int side = 0; side < 4; side++)
            {
                if (KindOn(landing, side) is var kind and not WallPanelKind.None)
                    standing = With(standing, 1 << side, kind);
            }

            return standing;
        }

        /// <summary><paramref name="sides"/> with every side in <paramref name="sideMask"/> (a bit per side) set to <paramref name="kind"/>.</summary>
        public static uint With(uint sides, int sideMask, WallPanelKind kind)
        {
            for (int side = 0; side < 4; side++)
            {
                if ((sideMask & (1 << side)) == 0)
                    continue;

                sides &= ~(0xFFu << (side * 8));
                sides |= (uint)kind << (side * 8);
            }

            return sides;
        }

        public static WallPanelKind KindOn(uint sides, int side) => (WallPanelKind)((sides >> (side * 8)) & 0xFF);

        /// <summary>
        /// The side in <paramref name="sideMask"/> (a bit per side, clockwise from north) that faces <paramref name="toward"/>,
        /// an offset from the wall's centre (x east, y north); -1 when the mask is empty.
        /// </summary>
        public static int Facing(int sideMask, Vector2 toward)
        {
            int best = -1;
            float bestDot = float.NegativeInfinity;
            for (int side = 0; side < 4; side++)
            {
                if ((sideMask & (1 << side)) == 0)
                    continue;

                float dot = side switch { 0 => toward.y, 1 => toward.x, 2 => -toward.y, _ => -toward.x };
                if (dot > bestDot)
                {
                    bestDot = dot;
                    best = side;
                }
            }

            return best;
        }

        [SessionReset(StateScope.Round)]
        private static int ResetStatics() => Registry.Clear();
    }
}
