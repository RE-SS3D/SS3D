using System;
using UnityEngine.UIElements;

namespace SS3D.Systems.Tile.MapEditor.UI
{
    /// <summary>
    /// The Substances tab's amount popover: how many litres of liquid or moles of gas a click places or Delete takes away, 1 to
    /// 1000 on a slider that is finer low down. The wheel over the map sets them too. Also says when a Substances popover no
    /// longer fits the open sub-tab.
    /// </summary>
    internal static class MapEditorSubstanceForm
    {
        public const string PopoverKey = "substance";

        /// <summary>
        /// Whether the open popover belongs to another sub-tab than <paramref name="subcategory"/>, and should close.
        /// <paramref name="builtFor"/> is the sub-tab the amount popover was built for
        /// (<see cref="MapEditorViewModel.SubstancePopoverFor"/>).
        /// </summary>
        public static bool IsStale(string openPopover, MapEditorSubcategory subcategory, MapEditorSubcategory builtFor) =>
            (openPopover == MapEditorView.GasMarkerPopover && subcategory != MapEditorSubcategory.StartingAir)
            || (openPopover == PopoverKey && subcategory != builtFor);

        public static void Build(VisualElement container, MapEditorViewModel viewModel)
        {
            bool isGas = viewModel.CurrentSubcategory == MapEditorSubcategory.Gases;
            viewModel.SubstancePopoverFor = isGas ? MapEditorSubcategory.Gases : MapEditorSubcategory.Liquids;
            float Get() => isGas ? viewModel.GasMoles : viewModel.LiquidLitres;

            Action<float> show = MapEditorSliderRow.Add(container, "Amount", Get(), MapEditorSubstances.LeastAmount,
                MapEditorSubstances.MostAmount, isGas ? " mol" : " L", amount =>
                {
                    if (isGas)
                        viewModel.GasMoles = amount;
                    else
                        viewModel.LiquidLitres = amount;
                }, MapEditorSubstances.Round);

            Label hint = new("Or scroll over the map");
            hint.AddToClassList("map-editor-popover-hint");
            container.Add(hint);

            // The wheel changes the amount with the popover open: the slider follows it until the popover goes.
            void Follow() => show(Get());
            viewModel.LiquidLitresChanged += Follow;
            viewModel.GasMolesChanged += Follow;
            container.RegisterCallback<DetachFromPanelEvent>(_ =>
            {
                viewModel.LiquidLitresChanged -= Follow;
                viewModel.GasMolesChanged -= Follow;
            });
        }
    }
}
