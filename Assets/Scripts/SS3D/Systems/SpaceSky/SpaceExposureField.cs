using System;
using UnityEngine;

namespace SS3D.Systems.SpaceSky
{
    /// <summary>What a tile does with starlight (rendering-lighting.md §9).</summary>
    public enum SpaceCell : byte
    {
        /// <summary>Open space: nothing, a lattice or a catwalk. Fully lit; the source.</summary>
        Open = 0,

        /// <summary>Floor, plating, a window, a girder or a glass door: lit by spill, and passes it on.</summary>
        Passable = 1,

        /// <summary>A wall or a solid door: blocks the spill. Its outer faces still catch the light (see the shader).</summary>
        Opaque = 2,
    }

    /// <summary>
    /// One value per tile, 0-1: how much starlight reaches it. Open space is 1; the light spills <c>range</c> tiles onto
    /// passable tiles (through windows, breaches and open floor), keeping <c>falloff</c> per tile, as /tg/'s space turfs
    /// light the turfs within their starlight range; walls stop it and stay 0, so bilinear filtering never leaks light
    /// through a wall into the room behind. Pure arrays, no Unity objects: the tile walk fills it
    /// (<see cref="SpaceExposureBuilder"/>) and <see cref="SpaceSkySubSystem"/> uploads <see cref="Values"/>.
    /// </summary>
    public sealed class SpaceExposureField
    {
        private SpaceCell[] _cells = Array.Empty<SpaceCell>();
        private float[] _light = Array.Empty<float>();
        private float[] _next = Array.Empty<float>();
        private byte[] _values = Array.Empty<byte>();

        /// <summary>World tile coordinates of cell (0, 0).</summary>
        public int OriginX { get; private set; }

        public int OriginZ { get; private set; }

        public int Width { get; private set; }

        public int Height { get; private set; }

        /// <summary>Row-major (x fastest), one byte per cell; valid after <see cref="Propagate"/>.</summary>
        public byte[] Values => _values;

        /// <summary>Covers the given tiles; every cell starts as open space.</summary>
        public void Reset(int originX, int originZ, int width, int height)
        {
            OriginX = originX;
            OriginZ = originZ;
            Width = Mathf.Max(1, width);
            Height = Mathf.Max(1, height);
            int count = Width * Height;
            if (_cells.Length != count)
            {
                _cells = new SpaceCell[count];
                _light = new float[count];
                _next = new float[count];
                _values = new byte[count];
            }
            else
            {
                Array.Clear(_cells, 0, count);
            }
        }

        /// <summary>Sets the tile at world tile coordinates; ignored outside the field.</summary>
        public void Set(int tileX, int tileZ, SpaceCell cell)
        {
            int x = tileX - OriginX;
            int z = tileZ - OriginZ;
            if (x < 0 || z < 0 || x >= Width || z >= Height)
            {
                return;
            }

            _cells[z * Width + x] = cell;
        }

        public SpaceCell Get(int tileX, int tileZ)
        {
            int x = tileX - OriginX;
            int z = tileZ - OriginZ;
            if (x < 0 || z < 0 || x >= Width || z >= Height)
            {
                return SpaceCell.Open;
            }

            return _cells[z * Width + x];
        }

        /// <summary>The light at a tile, 0-1; outside the field is open space.</summary>
        public float LightAt(int tileX, int tileZ)
        {
            int x = tileX - OriginX;
            int z = tileZ - OriginZ;
            if (x < 0 || z < 0 || x >= Width || z >= Height)
            {
                return 1f;
            }

            return _light[z * Width + x];
        }

        /// <summary>
        /// Spreads the light: open cells 1, then <paramref name="range"/> steps where each passable cell takes the brightest
        /// of its four neighbours times <paramref name="falloff"/>. Outside the field counts as open space.
        /// </summary>
        public void Propagate(int range, float falloff)
        {
            int count = Width * Height;
            for (int i = 0; i < count; i++)
            {
                _light[i] = _cells[i] == SpaceCell.Open ? 1f : 0f;
            }

            falloff = Mathf.Clamp01(falloff);
            for (int step = 0; step < range; step++)
            {
                Array.Copy(_light, _next, count);
                for (int z = 0; z < Height; z++)
                {
                    int row = z * Width;
                    for (int x = 0; x < Width; x++)
                    {
                        int i = row + x;
                        if (_cells[i] != SpaceCell.Passable)
                        {
                            continue;
                        }

                        float brightest = Mathf.Max(Mathf.Max(Neighbour(x - 1, z), Neighbour(x + 1, z)),
                            Mathf.Max(Neighbour(x, z - 1), Neighbour(x, z + 1)));
                        float spilled = brightest * falloff;
                        if (spilled > _next[i])
                        {
                            _next[i] = spilled;
                        }
                    }
                }

                (_light, _next) = (_next, _light);
            }

            for (int i = 0; i < count; i++)
            {
                _values[i] = (byte)Mathf.RoundToInt(Mathf.Clamp01(_light[i]) * 255f);
            }
        }

        /// <summary>A neighbour's light this step; opaque cells pass none on, and off the field is open space.</summary>
        private float Neighbour(int x, int z)
        {
            if (x < 0 || z < 0 || x >= Width || z >= Height)
            {
                return 1f;
            }

            int i = z * Width + x;
            return _cells[i] == SpaceCell.Opaque ? 0f : _light[i];
        }
    }
}
