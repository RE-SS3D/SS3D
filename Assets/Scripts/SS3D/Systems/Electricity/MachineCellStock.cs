using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// The power cell a machine's circuit board asks for, held in a hidden slot: /tg/'s chem and booze dispensers keep
    /// theirs in <c>component_parts</c>. A mapped machine gets a new one; a machine built from a frame keeps the cell that
    /// went into the frame, charged as it was. Teardown releases the slot like any other machine container, so the
    /// same cell comes back out and no fresh, full one is made (construction.md §9a).
    /// </summary>
    public sealed class MachineCellStock : NetworkBehaviour, IFrameBuiltMachine, IStorageAccessGate
    {
        [SerializeField]
        [Tooltip("The hidden slot the cell sits in.")]
        private AttachedContainer _slot;

        [SerializeField]
        [Tooltip("The cell a mapped machine starts with: the one its circuit board asks for.")]
        private GameObject _startingCell;

        // Nothing takes the cell out but teardown.
        public bool AllowsStorageAccess => false;

        public AttachedContainer Slot => _slot;

        /// <summary>The board part this keeps, by the starting cell's name (<c>PowerCell</c>).</summary>
        public string CellPartName => _startingCell != null ? _startingCell.name : string.Empty;

        public override void OnStartServer()
        {
            base.OnStartServer();
            PackStartingCell();
        }

        public bool KeepsPart(string partAssetName) =>
            !string.IsNullOrEmpty(partAssetName) && partAssetName == CellPartName;

        public void ServerBuiltFromFrame(List<Item> frameParts)
        {
            if (_slot == null || frameParts == null)
            {
                return;
            }

            ItemLifecycle.ServerDeleteContents(_slot.gameObject);
            for (int i = frameParts.Count - 1; i >= 0; i--)
            {
                Item item = frameParts[i];
                if (item != null && item.TryGetComponent(out PowerCellItem _) && _slot.AddItem(item))
                {
                    frameParts.RemoveAt(i);
                }
            }
        }

        // Synchronous, so a frame build that follows in the same frame replaces it.
        private void PackStartingCell()
        {
            if (_slot == null || !_slot.Empty || _startingCell == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            items.SpawnItemInContainer(_startingCell, _slot);
        }
    }
}
