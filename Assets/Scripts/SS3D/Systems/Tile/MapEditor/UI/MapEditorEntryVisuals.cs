#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using SS3D.Data.AssetDatabases;
using SS3D.Systems.Tile.FloorVisuals;
using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>What a palette entry looks like and is called: its render, a decal or marker, or its tab's glyph.</summary>
    internal static class MapEditorEntryVisuals
    {
        /// <summary>
        /// Whether a catalog key stands for something other than a tile or item asset (decal, marker, paint swatch, liquid,
        /// gas).
        /// </summary>
        public static bool IsVirtual(MapEditorCatalogEntry entry) =>
            MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out _)
            || MapEditorSpawnCatalog.IsSpawnKey(entry.AssetName)
            || MapEditorGasMarkerCatalog.TryDecode(entry.AssetName, out _)
            || MapEditorFloorPaintCatalog.TryDecode(entry.AssetName, out _)
            || MapEditorWallPanelCatalog.TryDecode(entry.AssetName, out _)
            || MapEditorLiquidCatalog.TryDecode(entry.AssetName, out _)
            || MapEditorGasCatalog.TryDecode(entry.AssetName, out _);

        public static string Tooltip(MapEditorCatalogEntry entry)
        {
            if (MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out ushort decalId)
                && FloorDecalCatalog.Get()?.TryGet(decalId, out FloorDecalDefinition decal) == true)
                return decal.DisplayName;

            if (MapEditorSpawnCatalog.IsSpawnKey(entry.AssetName))
                return MapEditorSpawnCatalog.DisplayName(entry.AssetName);

            if (MapEditorFloorPaintCatalog.TryDecode(entry.AssetName, out int paintIndex))
                return FloorPaint.NameOf(paintIndex);

            if (MapEditorWallPanelCatalog.TryDecode(entry.AssetName, out WallPanelKind panel))
                return MapEditorWallPanelCatalog.DisplayName(panel) + " panelling";

            if (MapEditorLiquidCatalog.TryDecode(entry.AssetName, out string liquidId))
                return MapEditorLiquidCatalog.DisplayName(liquidId);

            if (MapEditorGasCatalog.TryDecode(entry.AssetName, out string gasId))
                return MapEditorGasCatalog.DisplayName(gasId);

            return entry.AssetName;
        }

        /// <summary>Draws what the entry looks like into <paramref name="icon"/>: its render, a decal or marker, or the tab's glyph.</summary>
        public static void Style(VisualElement icon, MapEditorIconsSo icons, MapEditorCatalogEntry entry, GenericObjectSo asset)
        {
            bool isFloorDecal = MapEditorFloorDecalCatalog.TryDecode(entry.AssetName, out ushort decalId);
            bool isSpawn = MapEditorSpawnCatalog.IsSpawnKey(entry.AssetName);
            bool isGasMarker = MapEditorGasMarkerCatalog.TryDecode(entry.AssetName, out GasMarkerKind gasKind);
            bool isFloorPaint = MapEditorFloorPaintCatalog.TryDecode(entry.AssetName, out int paintIndex);

            FloorDecalDefinition floorDecal = null;
            if (isFloorDecal)
                FloorDecalCatalog.Get()?.TryGet(decalId, out floorDecal);

            if (floorDecal?.Texture != null)
            {
                icon.style.backgroundImage = new StyleBackground(floorDecal.Texture);
            }
            else if (isSpawn && icons?.GetSpawnIcon(entry.AssetName) is Background spawnIcon && spawnIcon != default)
            {
                icon.style.backgroundImage = new StyleBackground(spawnIcon);
                bool hostile = MapEditorSpawnCatalog.TryDecode(entry.AssetName, out SpawnPointKind kind, out _, out _)
                                  && kind is SpawnPointKind.Antagonist or SpawnPointKind.Creature;
                icon.AddToClassList(hostile ? "map-editor-slot__icon--spawn-antag" : "map-editor-slot__icon--spawn-job");
                icon.EnableInClassList("map-editor-slot__icon--job-symbol", spawnIcon.sprite != null);
            }
            else if (isGasMarker && icons?.GetSubcategoryIcon(MapEditorSubcategory.StartingAir) is VectorImage gasIcon)
            {
                StyleGlyph(icon, gasIcon, MapEditorGasMarkerCatalog.PinColor(gasKind));
            }
            else if (isFloorPaint)
            {
                icon.style.backgroundColor = (Color)FloorPaint.ColorOf(paintIndex);
                icon.AddToClassList("map-editor-slot__icon--paint");
            }
            else if (MapEditorWallPanelCatalog.TryDecode(entry.AssetName, out WallPanelKind panel))
            {
                StylePanel(icon, panel);
            }
            else if (MapEditorLiquidCatalog.TryDecode(entry.AssetName, out string liquidId))
            {
                StyleBall(icon, MapEditorLiquidCatalog.ColorOf(liquidId));
            }
            else if (MapEditorGasCatalog.TryDecode(entry.AssetName, out string gasId)
                     && icons?.GetSubcategoryIcon(MapEditorSubcategory.Gases) is VectorImage cloudIcon)
            {
                // The Gases glyph in the gas's colour, lifted like its cloud so a dark gas shows on the dark cell.
                StyleGlyph(icon, cloudIcon, MapEditorGasCloudShape.Shade(MapEditorGasCatalog.ColorOf(gasId), 1f));
            }
            else if (asset?.icon != null)
            {
                icon.style.backgroundImage = new StyleBackground(asset.icon);
            }
            else if (icons?.GetSubcategoryIcon(entry.Subcategory) is VectorImage glyph)
            {
                // No render (most tiles have no icon sprite): the sub-tab's glyph at the empty-slot alpha.
                icon.style.backgroundImage = new StyleBackground(glyph);
                icon.AddToClassList("map-editor-slot__icon--glyph");
            }
        }

        /// <summary>The swatch's corner radius (<c>.map-editor-slot__icon--paint</c> in MapEditor.uss).</summary>
        private const float SwatchRadiusPx = 10f;

        /// <summary>A panel swatch: its colour over a dark kick strip, with a seam across it when split and planks for wood.</summary>
        private static void StylePanel(VisualElement icon, WallPanelKind kind)
        {
            Color color = MapEditorWallPanelCatalog.SwatchColor(kind);
            Color seam = Color.Lerp(color, Color.black, 0.45f);
            icon.style.backgroundColor = color;
            icon.AddToClassList("map-editor-slot__icon--paint");

            // Not clipped by the swatch (a clipping mask draws it white), so the strip rounds its own corners.
            VisualElement kick = Stripe(icon, seam);
            kick.style.left = 0f;
            kick.style.right = 0f;
            kick.style.bottom = 0f;
            kick.style.height = Length.Percent(20f);
            kick.style.borderBottomLeftRadius = SwatchRadiusPx;
            kick.style.borderBottomRightRadius = SwatchRadiusPx;

            if (MapEditorWallPanelCatalog.IsSplit(kind))
            {
                VisualElement split = Stripe(icon, seam);
                split.style.left = 0f;
                split.style.right = 0f;
                split.style.top = Length.Percent(40f);
                split.style.height = 2f;
            }

            if (kind != WallPanelKind.Wood)
                return;

            for (int plank = 1; plank < 4; plank++)
            {
                VisualElement gap = Stripe(icon, seam);
                gap.style.top = 0f;
                gap.style.bottom = Length.Percent(20f);
                gap.style.left = Length.Percent(plank * 25f);
                gap.style.width = 2f;
            }
        }

        /// <summary>A liquid's swatch: the ball a click places, with a rim that shows black oil on the dark cell.</summary>
        private static void StyleBall(VisualElement icon, Color color)
        {
            icon.style.backgroundColor = color;
            icon.AddToClassList("map-editor-slot__icon--liquid");
            Color rim = Color.Lerp(color, Color.white, 0.35f);
            icon.style.borderTopColor = rim;
            icon.style.borderRightColor = rim;
            icon.style.borderBottomColor = rim;
            icon.style.borderLeftColor = rim;

            VisualElement shine = new() { pickingMode = PickingMode.Ignore };
            shine.AddToClassList("map-editor-slot__liquid-shine");
            icon.Add(shine);
        }

        /// <summary>
        /// A sub-tab's glyph in a colour that comes with the entry (a starting-air pin's kind, a gas), so no USS class can hold
        /// it: Starting Air's pins and the Gases clouds.
        /// </summary>
        private static void StyleGlyph(VisualElement icon, VectorImage glyph, Color tint)
        {
            icon.style.backgroundImage = new StyleBackground(glyph);
            icon.style.unityBackgroundImageTintColor = tint;
            icon.AddToClassList("map-editor-slot__icon--marker");
        }

        private static VisualElement Stripe(VisualElement icon, Color color)
        {
            VisualElement stripe = new() { pickingMode = PickingMode.Ignore };
            stripe.style.position = Position.Absolute;
            stripe.style.backgroundColor = color;
            icon.Add(stripe);
            return stripe;
        }
    }
}
