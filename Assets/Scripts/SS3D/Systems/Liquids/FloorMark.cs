using UnityEngine;

namespace SS3D.Systems.Liquids
{
    /// <summary>What left a mark on a floor, and so its outline.</summary>
    public enum FloorMarkShape : byte
    {
        ShoeLeft = 0,
        ShoeRight = 1,
        FootLeft = 2,
        FootRight = 3,
        Drip = 4,

        /// <summary>The wet film a mop leaves over a whole tile.</summary>
        Film = 5,
    }

    /// <summary>
    /// One mark of liquid on a floor, a footprint, a drip or a mopped tile's film, as the server keeps it (<see cref="FloorMarks"/>) and sends it.
    /// Its slot is its name: a new mark in a slot takes the old one's place. Only fields go over the wire.
    /// </summary>
    public struct FloorMark
    {
        private const float PerMetre = 1000f;

        public ushort Slot;
        public FloorMarkShape Shape;

        /// <summary>How much of it there is, in 255ths; 0 for none: it was taken away.</summary>
        public byte Strength;

        /// <summary>Centimetres long.</summary>
        public byte Size;

        /// <summary>Which way it points, in 256ths of a turn from world +Z.</summary>
        public byte Turn;

        /// <summary>Where it lies, in millimetres.</summary>
        public int X;
        public int Y;
        public int Z;

        /// <summary>The liquids in it and the share of each (<see cref="FloorLiquidMix.Pack"/>).</summary>
        public uint Kinds;
        public uint Shares;

        /// <summary>Seconds it had been drying when it was sent. Under 0, the coats laid over it have so long to go first.</summary>
        public short Age;

        public readonly Vector3 Position => new(X / PerMetre, Y / PerMetre, Z / PerMetre);

        public readonly float Yaw => Turn * (360f / 256f);

        public readonly Vector2Int Tile => FloorLiquidView.TileUnder(Position).Grid;

        public readonly bool IsPrint => Shape < FloorMarkShape.Drip;

        public readonly bool IsFilm => Shape == FloorMarkShape.Film;

        public static FloorMark At(Vector3 point, float yaw, FloorMarkShape shape, float metres, float strength, in FloorLiquidMix mix)
        {
            FloorMark mark = new()
            {
                Shape = shape,
                Strength = (byte)Mathf.RoundToInt(Mathf.Clamp01(strength) * 255f),
                Size = (byte)Mathf.Clamp(Mathf.RoundToInt(metres * 100f), 1, 255),
                Turn = (byte)(Mathf.RoundToInt(Mathf.Repeat(yaw, 360f) * (256f / 360f)) & 255),
                X = Mathf.RoundToInt(point.x * PerMetre),
                Y = Mathf.RoundToInt(point.y * PerMetre),
                Z = Mathf.RoundToInt(point.z * PerMetre),
            };
            mix.Pack(out mark.Kinds, out mark.Shares);
            return mark;
        }
    }
}
