using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// The icons of items that look different as they are used, such as a lit cigarette (<see cref="IIconPose"/>). Every item of a
    /// kind in the same state shares one picture, so a lighter flicked all round is drawn twice, not each time. The
    /// <see cref="ItemSubSystem"/> keeps them.
    /// </summary>
    public sealed class ItemStateIcons
    {
        private readonly Dictionary<(string Kind, int Look), Sprite> _icons = new();

        /// <summary>
        /// Client: gives <paramref name="item"/> the icon of its state <paramref name="look"/>, in every slot that shows it.
        /// Its <see cref="IIconPose"/> already knows the state.
        /// </summary>
        public static void Show(Item item, int look)
        {
            // Lying about, no slot shows it: it is drawn when one next asks.
            AttachedContainer holder = item.Container;
            item.ItemSprite = holder != null && SubSystems.TryGet(out ItemSubSystem items) ? items.StateIcons.Of(item, look) : null;
            if (holder != null)
            {
                holder.InvokeOnContentChanged(item, item, ContainerChangeType.None);
            }
        }

        private Sprite Of(Item item, int look)
        {
            (string, int) key = (item.Asset != null ? item.Asset.Id : item.name, look);
            if (!_icons.TryGetValue(key, out Sprite icon) || icon == null)
            {
                icon = item.GenerateIcon();
                _icons[key] = icon;
            }

            return icon;
        }
    }
}
