#if UNITY_EDITOR
using System;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers.Editor
{
    /// <summary>How the studio shades an icon: as the game does, flat albedo, or albedo under one soft key light.</summary>
    public enum ItemIconShading
    {
        /// <summary>The game's <c>Unlit/ObjectIcon</c>: the HUD icons' own look.</summary>
        Game,

        /// <summary>Albedo, intensity and emission only; pairs with ambient occlusion for depth.</summary>
        Unlit,

        /// <summary>Albedo under a wide key light from the upper left.</summary>
        Soft,
    }

    /// <summary>
    /// The baker's look, one setting for every icon it bakes (export only; the game's HUD icons keep
    /// <see cref="ItemIconShading.Game"/> with no effects). Each effect is a level, so the window offers snapped steps.
    /// </summary>
    [Serializable]
    public struct ItemIconLook
    {
        public static readonly string[] ShadingLabels = { "GAME", "UNLIT", "SOFT" };
        public static readonly string[] AmbientLabels = { "OFF", "LOW", "MED", "HIGH" };
        public static readonly string[] EdgeLabels = { "OFF", "SOFT", "STRONG" };
        public static readonly string[] OutlineLabels = { "OFF", "DARK", "LIGHT" };
        public static readonly string[] WidthLabels = { "1 PX", "2 PX", "3 PX" };
        public static readonly string[] SharpenLabels = { "OFF", "LOW", "HIGH" };

        private static readonly float[] AmbientStrengths = { 0f, 0.6f, 1f, 1.5f };
        private static readonly float[] EdgeStrengths = { 0f, 0.35f, 0.7f };
        private static readonly float[] SharpenAmounts = { 0f, 0.45f, 1f };

        public ItemIconShading Shading;
        public int Ambient;
        public int Edges;
        public int Outline;
        public int OutlineWidth;
        public int Sharpen;

        /// <summary>The game's look with no effects: a bake that matches the HUD icon.</summary>
        public static ItemIconLook GameLook => new() { Shading = ItemIconShading.Game, OutlineWidth = 1 };

        public float AmbientStrength => AmbientStrengths[Mathf.Clamp(Ambient, 0, AmbientStrengths.Length - 1)];

        public float EdgeStrength => EdgeStrengths[Mathf.Clamp(Edges, 0, EdgeStrengths.Length - 1)];

        public float SharpenAmount => SharpenAmounts[Mathf.Clamp(Sharpen, 0, SharpenAmounts.Length - 1)];

        /// <summary>Outline width in final pixels (1 to 3).</summary>
        public int OutlinePixels => Mathf.Clamp(OutlineWidth, 0, 2) + 1;

        public bool HasOutline => Outline is 1 or 2;

        public Color32 OutlineColor => Outline == 2 ? new Color32(242, 242, 240, 255) : new Color32(14, 14, 14, 255);

        /// <summary>Ambient occlusion and edge lines need the geometry pass.</summary>
        public bool NeedsGeometry => AmbientStrength > 0f || EdgeStrength > 0f;

        public override string ToString() =>
            $"{ShadingLabels[(int)Shading]} · AO {AmbientLabels[Mathf.Clamp(Ambient, 0, 3)]} · EDGES {EdgeLabels[Mathf.Clamp(Edges, 0, 2)]} · "
            + $"OUTLINE {OutlineLabels[Mathf.Clamp(Outline, 0, 2)]}{(HasOutline ? " " + OutlinePixels + " PX" : string.Empty)} · "
            + $"SHARPEN {SharpenLabels[Mathf.Clamp(Sharpen, 0, 2)]}";
    }
}
#endif
