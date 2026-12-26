using System;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.StoragePanel
{
    /// <summary>
    /// A slot outside the storage panels registered as a drop peer of theirs: a Main HUD slot (equipment doll, gear strip,
    /// hands), whose container the item moves into, or one that deals with the drop itself (<see cref="Drop"/>): a slot of
    /// another character's Search view.
    /// </summary>
    public sealed class HudDropTarget
    {
        public VisualElement Element { get; }
        public AttachedContainer Container { get; }
        public Vector2Int Position { get; }
        public Func<Item> GetItem { get; }

        /// <summary>Whether the slot takes the item. Set with <see cref="Drop"/>, and null for a slot with a container.</summary>
        public Func<Item, bool> Takes { get; }

        /// <summary>What letting an item it takes go over the slot does, in place of moving it into <see cref="Container"/>.</summary>
        public Action<Item> Drop { get; }

        public HudDropTarget(VisualElement element, Func<Item, bool> takes, Action<Item> drop)
        {
            Element = element;
            Takes = takes;
            Drop = drop;
        }

        public HudDropTarget(VisualElement element, AttachedContainer container, Vector2Int position, Func<Item> getItem)
        {
            Element = element;
            Container = container;
            Position = position;
            GetItem = getItem;
        }
    }
}
