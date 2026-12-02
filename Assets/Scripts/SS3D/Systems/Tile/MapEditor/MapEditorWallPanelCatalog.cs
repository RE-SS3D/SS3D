using SS3D.Systems.Construction;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Stable catalog keys for Upper › Wall Panels (<c>wall-panel:Metal</c>), one per <see cref="WallPanelKind"/>, and how
    /// the palette shows them. Maps with the dual-grid walls draw every metal shade as one steel panel, so there the
    /// palette offers only Metal and Wood (<see cref="AllowedOn"/>).
    /// </summary>
    public static class MapEditorWallPanelCatalog
    {
        public const string Prefix = "wall-panel:";

        public static readonly WallPanelKind[] Kinds =
        {
            WallPanelKind.Metal, WallPanelKind.MetalSplit, WallPanelKind.Dark, WallPanelKind.DarkSplit,
            WallPanelKind.Light, WallPanelKind.LightSplit, WallPanelKind.Wood,
        };

        public static string Encode(WallPanelKind kind) => Prefix + kind;

        public static bool TryDecode(string assetName, out WallPanelKind kind)
        {
            kind = WallPanelKind.None;
            return !string.IsNullOrEmpty(assetName)
                   && assetName.StartsWith(Prefix, StringComparison.OrdinalIgnoreCase)
                   && Enum.TryParse(assetName.Substring(Prefix.Length), true, out kind)
                   && kind != WallPanelKind.None
                   && Enum.IsDefined(typeof(WallPanelKind), kind);
        }

        /// <summary>"Split Dark": the palette's and cursor badge's name.</summary>
        public static string DisplayName(WallPanelKind kind) => kind switch
        {
            WallPanelKind.MetalSplit => "Split Metal",
            WallPanelKind.DarkSplit => "Split Dark",
            WallPanelKind.LightSplit => "Split Light",
            _ => kind.ToString(),
        };

        /// <summary>Whether the palette offers <paramref name="kind"/> on a map with, or without, the dual-grid walls.</summary>
        public static bool AllowedOn(WallPanelKind kind, bool experimentalWalls) =>
            !experimentalWalls || kind is WallPanelKind.Metal or WallPanelKind.Wood;

        public static bool IsSplit(WallPanelKind kind) =>
            kind is WallPanelKind.MetalSplit or WallPanelKind.DarkSplit or WallPanelKind.LightSplit;

        /// <summary>The swatch's colour, close to the panel's palette colour.</summary>
        public static Color SwatchColor(WallPanelKind kind) => kind switch
        {
            WallPanelKind.Dark or WallPanelKind.DarkSplit => new Color(0.30f, 0.31f, 0.35f),
            WallPanelKind.Light or WallPanelKind.LightSplit => new Color(0.84f, 0.85f, 0.87f),
            WallPanelKind.Wood => new Color(0.42f, 0.26f, 0.16f),
            _ => new Color(0.56f, 0.57f, 0.62f),
        };
    }
}
