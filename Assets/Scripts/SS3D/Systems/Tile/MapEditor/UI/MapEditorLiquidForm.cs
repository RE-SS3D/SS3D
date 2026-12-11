using SS3D.Systems.Tile.MapEditor.Liquids;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>The Liquids tab's popover: how many litres a click places.</summary>
    internal static class MapEditorLiquidForm
    {
        public const string PopoverKey = "liquid";

        public static void Build(VisualElement container, MapEditorViewModel viewModel)
        {
            MapEditorSliderRow.Add(container, "Amount", viewModel.LiquidLitres, MapEditorLiquids.LeastLitres, MapEditorLiquids.MostLitres,
                " L", litres => viewModel.LiquidLitres = Mathf.Round(litres));
        }
    }
}
