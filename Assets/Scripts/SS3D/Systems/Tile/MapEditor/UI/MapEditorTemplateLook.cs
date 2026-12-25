using SS3D.Systems.Tile.MapEditor.TileGroups;
using System;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// What a template's card and the save form share: its picture and its kind's colour. A kind's colour is a class per
    /// part (MapEditor.uss, Templates): <c>map-editor-tpl-fill--</c>, <c>-ink--</c> and <c>-edge--</c> with the kind's style.
    /// </summary>
    internal static class MapEditorTemplateLook
    {
        public const string RoomStyle = "rooms";
        public const string ShuttleStyle = "shuttle";

        /// <summary>Pixels a tile takes in a picture.</summary>
        private const int TilePixels = 8;

        public static string StyleOf(TileGroupUse use) => use == TileGroupUse.Shuttle ? ShuttleStyle : RoomStyle;

        /// <summary>A plain area filled with the colour.</summary>
        public static VisualElement Fill(string style, string className)
        {
            VisualElement element = new() { pickingMode = PickingMode.Ignore };
            element.AddToClassList(className);
            element.AddToClassList("map-editor-tpl-fill--" + style);
            return element;
        }

        public static VisualElement Icon(MapEditorIconsSo icons, string path, string className, string style = null)
        {
            VisualElement icon = MapEditorChrome.Icon(icons != null ? icons.At(path) : null, className);
            if (style != null)
                icon.AddToClassList("map-editor-tpl-ink--" + style);
            return icon;
        }

        public static Label Text(string text, string className)
        {
            Label label = new(text.ToUpperInvariant()) { pickingMode = PickingMode.Ignore, enableRichText = false };
            label.AddToClassList("map-editor-template__text");
            label.AddToClassList(className);
            return label;
        }

        public static string SizeOf(TileGroupSummary template) => $"{template.Size.x} × {template.Size.y}";

        /// <summary>The template from above, north up.</summary>
        public static VisualElement Picture(TileGroupSummary template, string className)
        {
            int width = Math.Max(1, template.Size.x);
            int height = Math.Max(1, template.Size.y);
            Texture2D texture = new(width * TilePixels, height * TilePixels, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp,
                hideFlags = HideFlags.DontSave,
            };
            Color32[] pixels = new Color32[texture.width * texture.height];
            for (int y = 0; y < texture.height; y++)
            {
                for (int x = 0; x < texture.width; x++)
                    pixels[y * texture.width + x] = PixelOf(template.KindAt(x / TilePixels, y / TilePixels), x % TilePixels, y % TilePixels);
            }

            texture.SetPixels32(pixels);
            texture.Apply(false, true);

            Image image = new() { image = texture, scaleMode = ScaleMode.ScaleToFit, pickingMode = PickingMode.Ignore };
            image.AddToClassList(className);
            image.RegisterCallback<DetachFromPanelEvent>(_ => UnityEngine.Object.Destroy(texture));
            return image;
        }

        /// <summary>Walls and doors fill their tile; what stands on a floor leaves a rim of it, and a line parts the tiles.</summary>
        private static Color32 PixelOf(TileGroupCellKind kind, int x, int y)
        {
            bool standsOnFloor = kind is TileGroupCellKind.Seat or TileGroupCellKind.Object;
            if (standsOnFloor && x > 0 && y > 0 && x < TilePixels - 1 && y < TilePixels - 1)
                return TileGroupColors.InPicture(kind);

            if (standsOnFloor || kind == TileGroupCellKind.Floor)
                return x == 0 || y == 0 ? TileGroupColors.PictureGrid : TileGroupColors.InPicture(TileGroupCellKind.Floor);

            return TileGroupColors.InPicture(kind);
        }
    }
}
