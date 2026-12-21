using Coimbra;
using UnityEngine;

namespace SS3D.Systems.Tile.FloorVisuals
{
    /// <summary>
    /// The colour of each <see cref="TilePaint"/>, the map editor's Tile Paints. Edit them in Project Settings › SS3D ›
    /// Assets › Tile Paint Colors; painted floors redraw at once. Colours are sRGB, as the colour picker shows them.
    /// </summary>
    [ProjectSettings("SS3D/Assets", "Tile Paint Colors")]
    public sealed class TilePaintColors : ScriptableSettings
    {
        [SerializeField]
        private Color _darkBlue = DefaultOf(TilePaint.DarkBlue);

        [SerializeField]
        private Color _red = DefaultOf(TilePaint.Red);

        [SerializeField]
        private Color _yellow = DefaultOf(TilePaint.Yellow);

        [SerializeField]
        private Color _blue = DefaultOf(TilePaint.Blue);

        [SerializeField]
        private Color _purple = DefaultOf(TilePaint.Purple);

        [SerializeField]
        private Color _brown = DefaultOf(TilePaint.Brown);

        [SerializeField]
        private Color _green = DefaultOf(TilePaint.Green);

        [SerializeField]
        private Color _grey = DefaultOf(TilePaint.Grey);

        [SerializeField]
        private Color _black = DefaultOf(TilePaint.Black);

        [SerializeField]
        private Color _white = DefaultOf(TilePaint.White);

        [SerializeField]
        private Color _darkGreen = DefaultOf(TilePaint.DarkGreen);

        [SerializeField]
        private Color _darkRed = DefaultOf(TilePaint.DarkRed);

        [SerializeField]
        private Color _maroon = DefaultOf(TilePaint.Maroon);

        /// <summary>A paint's colour from the settings asset, or its default until the asset is loaded. White for none.</summary>
        public static Color Get(TilePaint paint)
        {
            TilePaintColors settings = GetOrFind<TilePaintColors>();
            return settings != null ? settings.ColorOf(paint) : DefaultOf(paint);
        }

        /// <summary>The colours the project ships with, as <c>TilePaintColorsSettings.asset</c> holds them.</summary>
        public static Color DefaultOf(TilePaint paint) => paint switch
        {
            TilePaint.DarkBlue => Hex(0x1652b7),
            TilePaint.Red => Hex(0xb20500),
            TilePaint.Yellow => Hex(0xffd200),
            TilePaint.Blue => Hex(0x3497ec),
            TilePaint.Purple => Hex(0x831fc5),
            TilePaint.Brown => Hex(0xd6873a),
            TilePaint.Green => Hex(0x4dd465),
            TilePaint.Grey => Hex(0xb9b9b9),
            TilePaint.Black => Hex(0x1f2124),
            TilePaint.White => Hex(0xf0f0f0),
            TilePaint.DarkGreen => Hex(0x439c1e),
            // Darker than Red, which already sits where /tg/'s dark red does (#B11111).
            TilePaint.DarkRed => Hex(0x800e1e),
            TilePaint.Maroon => Hex(0x791500),
            _ => Color.white,
        };

        protected override void OnValidate()
        {
            base.OnValidate();
#if UNITY_EDITOR
            // After the inspector finishes: the redraw rebuilds a texture, which OnValidate shouldn't do itself.
            UnityEditor.EditorApplication.delayCall += FloorPaintView.RedrawColors;
#endif
        }

        private Color ColorOf(TilePaint paint) => paint switch
        {
            TilePaint.DarkBlue => _darkBlue,
            TilePaint.Red => _red,
            TilePaint.Yellow => _yellow,
            TilePaint.Blue => _blue,
            TilePaint.Purple => _purple,
            TilePaint.Brown => _brown,
            TilePaint.Green => _green,
            TilePaint.Grey => _grey,
            TilePaint.Black => _black,
            TilePaint.White => _white,
            TilePaint.DarkGreen => _darkGreen,
            TilePaint.DarkRed => _darkRed,
            TilePaint.Maroon => _maroon,
            _ => Color.white,
        };

        private static Color Hex(int rgb) => new Color32((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 0xff);
    }
}
