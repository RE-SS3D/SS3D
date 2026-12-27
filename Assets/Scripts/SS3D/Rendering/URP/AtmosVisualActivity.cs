using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>
    /// Says which fullscreen atmos passes have something to draw in the camera's view. Each marches every pixel, about
    /// 3.4 ms of GPU for the three at 1440p, and most of the time most of them change none: one warm or breathed-in room
    /// anywhere on the station used to run all three. The atlas is kept as blocks of cells, and a block is only read
    /// again when it is in view after a change.
    /// </summary>
    public sealed class AtmosVisualActivity
    {
        /// <summary>Cells to a block's side.</summary>
        public const int BlockSize = 16;

        // The shaders' room temperature, 293.15 K: a cell is hot above it, and gas is measured against air at it.
        private const float RoomTemperature = 293.15f;

        // The atlas is read between cells, so what a cell holds shows up to one cell away.
        private const float ReadMargin = 1f;

        private readonly byte _steamFrom;
        private readonly byte _smokeFrom;
        private readonly Plane[] _view = new Plane[6];
        private AtmosVisualPeaks[] _blocks = System.Array.Empty<AtmosVisualPeaks>();
        private bool[] _isStale = System.Array.Empty<bool>();
        private AtmosAtlasCells _cells;
        private float _referencePressure;
        private int _columns;

        /// <param name="steamFrom">The least vapour byte that shows as steam.</param>
        /// <param name="smokeFrom">The least tobacco smoke byte that shows.</param>
        public AtmosVisualActivity(byte steamFrom, byte smokeFrom)
        {
            _steamFrom = steamFrom;
            _smokeFrom = smokeFrom;
        }

        /// <summary>The atlas has new cells. Cheap: they are read when a camera next looks at them.</summary>
        public void Changed(in AtmosAtlasCells cells)
        {
            _cells = cells;
            _columns = (cells.Width + BlockSize - 1) / BlockSize;
            int count = _columns * ((cells.Height + BlockSize - 1) / BlockSize);
            if (_blocks.Length != count)
            {
                _blocks = new AtmosVisualPeaks[count];
                _isStale = new bool[count];
            }

            System.Array.Fill(_isStale, true);
        }

        /// <summary>The peaks of every block <paramref name="camera"/> can see, and of the shuttles', wherever they fly.</summary>
        /// <param name="height">How high the gas reaches, metres above the floor.</param>
        /// <param name="margin">How far the shaders shift where they read the atlas, metres.</param>
        /// <param name="referencePressure">The renderer's standard atmosphere, kPa.</param>
        public AtmosVisualPeaks InView(Camera camera, float height, float margin, float referencePressure)
        {
            GeometryUtility.CalculateFrustumPlanes(camera, _view);
            if (!Mathf.Approximately(referencePressure, _referencePressure))
            {
                _referencePressure = referencePressure;
                System.Array.Fill(_isStale, true);
            }

            AtmosVisualPeaks peaks = default;
            Vector3 size = new(BlockSize + (2f * (ReadMargin + margin)), height, BlockSize + (2f * (ReadMargin + margin)));
            for (int i = 0; i < _blocks.Length; i++)
            {
                // Cell (0, 0) is centred on the origin.
                float middle = (BlockSize - 1) * 0.5f;
                Vector3 centre = new(_cells.Origin.x + ((i % _columns) * BlockSize) + middle, height * 0.5f,
                    _cells.Origin.y + ((i / _columns) * BlockSize) + middle);
                bool isShuttles = _cells.ShuttlesFrom is { } from && _cells.Origin.x + (((i % _columns) + 1) * BlockSize) > from;
                if (isShuttles || GeometryUtility.TestPlanesAABB(_view, new Bounds(centre, size)))
                {
                    peaks.Include(Block(i));
                }
            }

            return peaks;
        }

        /// <summary>The peaks of the whole atlas.</summary>
        public AtmosVisualPeaks Everywhere(float referencePressure)
        {
            _referencePressure = referencePressure;
            AtmosVisualPeaks peaks = default;
            for (int i = 0; i < _blocks.Length; i++)
            {
                _isStale[i] = true;
                peaks.Include(Block(i));
            }

            return peaks;
        }

        private AtmosVisualPeaks Block(int index)
        {
            if (_isStale[index])
            {
                _blocks[index] = Read(index % _columns * BlockSize, index / _columns * BlockSize);
                _isStale[index] = false;
            }

            return _blocks[index];
        }

        private AtmosVisualPeaks Read(int fromX, int fromZ)
        {
            if (_cells.Scatter == null || _cells.Emission == null || _cells.Misc == null)
            {
                return AtmosVisualPeaks.Unknown;
            }

            AtmosVisualPeaks peaks = default;
            int toX = Mathf.Min(fromX + BlockSize, _cells.Width);
            int toZ = Mathf.Min(fromZ + BlockSize, _cells.Height);
            for (int z = fromZ; z < toZ; z++)
            {
                for (int x = fromX; x < toX; x++)
                {
                    int cell = (z * _cells.Width) + x;
                    peaks.Fire |= _cells.Fire[cell] > AtmosVisualPeaks.Visible;
                    peaks.Haze |= _cells.Haze != null && ((byte)_cells.Haze[cell] >= _steamFrom || _cells.Haze[cell] >> 8 >= _smokeFrom);
                    float heat = Heat(_cells.Temperature[cell]);
                    peaks.Heat = Mathf.Max(peaks.Heat, heat);

                    Color32 gas = _cells.Composition[cell];
                    bool isHot = heat > 0f && _cells.Temperature[cell] > _cells.IgnitionTemperature;
                    if (isHot || gas.r > 0 || gas.g > 0 || gas.b > 0 || gas.a > 0)
                    {
                        ReadGas(x, z, gas, isHot, ref peaks);
                    }
                }
            }

            return peaks;
        }

        // Between two cells the shaders see a blend of both, so a gas counts with the most pressure and heat around it.
        private void ReadGas(int x, int z, Color32 gas, bool isHot, ref AtmosVisualPeaks peaks)
        {
            float open = 0f;
            float pooled = 0f;
            float drive = 0f;
            for (int channel = 0; channel < 4; channel++)
            {
                float share = gas[channel] / 255f;
                float scatter = _cells.Scatter[channel].w;
                if (scatter > AtmosVisualPeaks.Visible)
                {
                    bool isPooled = _cells.Misc[channel].z > 0.5f;
                    open = isPooled ? open : Mathf.Max(open, share);
                    pooled = isPooled ? Mathf.Max(pooled, share) : pooled;
                }

                drive = Mathf.Max(drive, share * Mathf.Max(scatter, Mathf.Max(_cells.Emission[channel].w, _cells.Misc[channel].x)));
            }

            // Plain air, nearly every cell of a station.
            if (drive <= 0f && !isHot)
            {
                return;
            }

            float pressure = 0f;
            float coldest = float.MaxValue;
            float hottest = 0f;
            bool canGlow = false;
            for (int nearZ = Mathf.Max(z - 1, 0); nearZ <= Mathf.Min(z + 1, _cells.Height - 1); nearZ++)
            {
                for (int nearX = Mathf.Max(x - 1, 0); nearX <= Mathf.Min(x + 1, _cells.Width - 1); nearX++)
                {
                    int near = (nearZ * _cells.Width) + nearX;
                    pressure = Mathf.Max(pressure, _cells.Pressure[near]);
                    coldest = Mathf.Min(coldest, _cells.Temperature[near]);
                    hottest = Mathf.Max(hottest, _cells.Temperature[near]);
                    canGlow |= _cells.Fire[near] > AtmosVisualPeaks.Visible || _cells.Composition[near].a > 0;
                }
            }

            float atmospheres = pressure / Mathf.Max(coldest, RoomTemperature) * RoomTemperature / Mathf.Max(_referencePressure, 1e-3f);
            float fog = Mathf.Max(atmospheres - 1f, 0f) * drive;
            peaks.OpenGas = Mathf.Max(peaks.OpenGas, open * atmospheres);
            peaks.PooledGas = Mathf.Max(peaks.PooledGas, pooled * atmospheres);
            peaks.Fog = Mathf.Max(peaks.Fog, fog);
            peaks.HotFog = Mathf.Max(peaks.HotFog, fog * Heat(hottest));
            peaks.Glows |= isHot && canGlow;
        }

        private float Heat(float temperature) =>
            Mathf.Clamp01((temperature - RoomTemperature) / Mathf.Max(_cells.IgnitionTemperature - RoomTemperature, 1f));
    }
}
