using UnityEngine;

namespace SS3D.Rendering.URP
{
    /// <summary>The CPU copy of an atmos atlas and the gas profiles it draws with, as <see cref="AtmosVisualActivity"/> reads it.</summary>
    public struct AtmosAtlasCells
    {
        /// <summary>World tile of cell (0, 0).</summary>
        public Vector2Int Origin;
        public int Width;
        public int Height;

        public float[] Pressure;
        public float[] Temperature;
        public Color32[] Composition;
        public float[] Fire;

        /// <summary>Water vapour in the low byte and tobacco smoke in the high one; null when there is neither to show.</summary>
        public ushort[] Haze;

        /// <summary>Per composition channel, as the shaders get them; null counts as able to draw anything.</summary>
        public Vector4[] Scatter;
        public Vector4[] Emission;
        public Vector4[] Misc;

        /// <summary>Kelvin at which plasma lights: hotter than this, fire and plasma glow.</summary>
        public float IgnitionTemperature;

        /// <summary>From this tile (x) on the cells are shuttles', drawn somewhere else than here. Unset: there are none.</summary>
        public int? ShuttlesFrom;
    }
}
