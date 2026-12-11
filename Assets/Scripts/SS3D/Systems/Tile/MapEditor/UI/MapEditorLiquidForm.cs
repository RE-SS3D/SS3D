using System;
using SS3D.Systems.Tile.MapEditor.Liquids;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Liquids tab's popover: how many litres a click places or Delete takes away, 1 L to a flood on a slider that is finer
    /// low down. The wheel sets them too, while a click is held on the map.
    /// </summary>
    internal static class MapEditorLiquidForm
    {
        public const string PopoverKey = "liquid";

        public static void Build(VisualElement container, MapEditorViewModel viewModel)
        {
            Action<float> show = MapEditorSliderRow.Add(container, "Amount", viewModel.LiquidLitres, MapEditorLiquids.LeastLitres,
                MapEditorLiquids.MostLitres, " L", litres => viewModel.LiquidLitres = litres, MapEditorLiquids.Round);

            Label hint = new("Or hold a click and scroll");
            hint.AddToClassList("map-editor-popover-hint");
            container.Add(hint);

            // The wheel changes the amount with the popover open: the slider follows it until the popover goes.
            void Follow() => show(viewModel.LiquidLitres);
            viewModel.LiquidLitresChanged += Follow;
            container.RegisterCallback<DetachFromPanelEvent>(_ => viewModel.LiquidLitresChanged -= Follow);
        }
    }
}
