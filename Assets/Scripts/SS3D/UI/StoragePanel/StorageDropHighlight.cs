using System;
using System.Collections.Generic;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// The slots' colours while an item is dragged (owner, 2026-12-25): every slot that can't take it is red, on the HUD and in
    /// the open panels, and the one under the pointer is blue when it can. The slot the item came from stays as it is.
    /// </summary>
    internal sealed class StorageDropHighlight
    {
        /// <summary>Contents can change under a drag, so the red slots are asked again this often while the pointer moves.</summary>
        private const float RefreshSeconds = 0.2f;

        private readonly IReadOnlyCollection<StoragePanelView> _panels;
        private readonly IEnumerable<HudDropTarget> _hudTargets;
        private readonly Func<Item, HudDropTarget, bool> _fitsHud;
        private readonly HashSet<VisualElement> _rejecting = new();

        private Item _item;
        private AttachedContainer _source;
        private StorageSlot _sourceSlot;
        private VisualElement _accepting;
        private float _nextRefresh;

        /// <param name="panels">The open panels, live.</param>
        /// <param name="hudTargets">The HUD's wells and the open Search view's slots, live.</param>
        /// <param name="fitsHud">Whether a drop on that well would take the item.</param>
        public StorageDropHighlight(IReadOnlyCollection<StoragePanelView> panels, IEnumerable<HudDropTarget> hudTargets, Func<Item, HudDropTarget, bool> fitsHud)
        {
            _panels = panels;
            _hudTargets = hudTargets;
            _fitsHud = fitsHud;
        }

        public void Begin(Item item, AttachedContainer source, StorageSlot sourceSlot)
        {
            Clear();
            _item = item;
            _source = source;
            _sourceSlot = sourceSlot;
            MarkRejecting();
        }

        /// <summary>The pointer moved to <paramref name="hovered"/>, a panel's cell or a HUD well, or to neither (null).</summary>
        public void Point(VisualElement hovered)
        {
            if (_item == null)
            {
                return;
            }

            if (Time.unscaledTime >= _nextRefresh)
            {
                MarkRejecting();
            }

            VisualElement accepting = hovered != null && !_rejecting.Contains(hovered) && !IsSource(hovered) ? hovered : null;
            if (accepting == _accepting)
            {
                return;
            }

            Show(_accepting, SlotDropState.None);
            Show(accepting, SlotDropState.Valid);
            _accepting = accepting;
        }

        public void Clear()
        {
            foreach (VisualElement slot in _rejecting)
            {
                Show(slot, SlotDropState.None);
            }

            _rejecting.Clear();
            Show(_accepting, SlotDropState.None);
            _accepting = null;
            _item = null;
            _source = null;
            _sourceSlot = null;
        }

        private void MarkRejecting()
        {
            _nextRefresh = Time.unscaledTime + RefreshSeconds;
            foreach (StoragePanelView panel in _panels)
            {
                foreach (StorageSlot slot in panel.Slots)
                {
                    Mark(slot, slot != _sourceSlot && !InventoryDrop.Takes(_item, slot.BoundItem)
                        && !panel.Container.CanContainItemAtPosition(_item, slot.Position));
                }
            }

            foreach (HudDropTarget target in _hudTargets)
            {
                // A well with no container (the body lacks that slot) still rejects.
                if (target.Element != null)
                {
                    Mark(target.Element, !IsSource(target.Element) && !_fitsHud(_item, target));
                }
            }
        }

        private void Mark(VisualElement slot, bool rejects)
        {
            if (!rejects)
            {
                if (_rejecting.Remove(slot))
                {
                    Show(slot, SlotDropState.None);
                }

                return;
            }

            if (_rejecting.Add(slot))
            {
                if (slot == _accepting)
                {
                    _accepting = null;
                }

                Show(slot, SlotDropState.Invalid);
            }
        }

        private bool IsSource(VisualElement slot)
        {
            if (slot is StorageSlot)
            {
                return slot == _sourceSlot;
            }

            foreach (HudDropTarget target in _hudTargets)
            {
                if (target.Element == slot)
                {
                    return target.Container != null && target.Container == _source;
                }
            }

            return false;
        }

        private static void Show(VisualElement slot, SlotDropState state)
        {
            slot?.EnableInClassList("inventory-slot--valid-drop", state == SlotDropState.Valid);
            slot?.EnableInClassList("inventory-slot--invalid-drop", state == SlotDropState.Invalid);
        }
    }
}
