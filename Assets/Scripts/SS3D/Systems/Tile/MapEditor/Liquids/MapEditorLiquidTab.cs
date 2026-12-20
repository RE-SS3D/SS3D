using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Liquids
{
    /// <summary>
    /// Substances › Liquids (creative-mode.md §2): holds a liquid and how many litres a click places or Delete takes away. The
    /// ghost is a ball of that many litres; pointing at a tile says what is in its ball and on its floor ("Floor: 12 L water,
    /// 3.1 L blood · 48 cm").
    /// </summary>
    public sealed class MapEditorLiquidTab : MapEditorSubstanceTab
    {
        /// <param name="openPopover">Opens the popover with a key (<see cref="MapEditorView.OpenPopover"/>).</param>
        public MapEditorLiquidTab(MapEditorViewModel viewModel, ConstructionHologramManager holograms, Action<string> openPopover)
            : base(viewModel, holograms, openPopover) =>
            viewModel.LiquidLitresChanged += HoldAgain;

        protected override MapEditorSubcategory Tab => MapEditorSubcategory.Liquids;

        protected override string Unit => " L";

        protected override float Amount
        {
            get => ViewModel.LiquidLitres;
            set => ViewModel.LiquidLitres = value;
        }

        protected override bool IsAvailable => MapEditorLiquids.Current != null;

        protected override bool TryDecode(string assetName, out string id) => MapEditorLiquidCatalog.TryDecode(assetName, out id);

        protected override string Encode(string id) => MapEditorLiquidCatalog.Encode(id);

        protected override string LabelOf(string id, float amount) => MapEditorLiquidCatalog.Label(id, amount);

        protected override string DescribeTile(Vector3 point) => MapEditorLiquids.Current.DescribeTile(point);

        protected override bool TryGetAt(Vector3 point, out string id, out float amount) =>
            MapEditorLiquids.Current.TryGetBall(point, out id, out amount);
    }
}
