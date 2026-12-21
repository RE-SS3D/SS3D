using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using System;
using UnityEngine;

namespace SS3D.Systems.Tile.MapEditor.Gases
{
    /// <summary>
    /// Substances › Gases (creative-mode.md §2): holds a gas and how many moles a click places or Delete takes away. The ghost
    /// is a cloud of that many moles; pointing at a tile says what is in its cloud ("Cloud: 50 mol Plasma").
    /// </summary>
    public sealed class MapEditorGasTab : MapEditorSubstanceTab
    {
        /// <param name="openPopover">Opens the popover with a key (<see cref="MapEditorView.OpenPopover"/>).</param>
        public MapEditorGasTab(MapEditorViewModel viewModel, ConstructionHologramManager holograms, Action<string> openPopover)
            : base(viewModel, holograms, openPopover) =>
            viewModel.GasMolesChanged += HoldAgain;

        protected override MapEditorSubcategory Tab => MapEditorSubcategory.Gases;

        protected override string Unit => " mol";

        protected override float Amount
        {
            get => ViewModel.GasMoles;
            set => ViewModel.GasMoles = value;
        }

        protected override bool IsAvailable => MapEditorGases.Current != null;

        protected override bool TryDecode(string assetName, out string id) => MapEditorGasCatalog.TryDecode(assetName, out id);

        protected override string Encode(string id) => MapEditorGasCatalog.Encode(id);

        protected override string LabelOf(string id, float amount) => MapEditorGasCatalog.Label(id, amount);

        protected override string DescribeTile(Vector3 point) => MapEditorGases.Current.DescribeTile(point);

        protected override bool TryGetAt(Vector3 point, out string id, out float amount) =>
            MapEditorGases.Current.TryGetCloud(point, out id, out amount);
    }
}
