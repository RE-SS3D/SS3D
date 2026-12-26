using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// The icon of an item that looks different as it is used, such as a lit cigarette (<see cref="IIconPose"/>). Every item of a
    /// kind in the same state shares one picture, so a lighter flicked all round is drawn twice, not each time.
    /// </summary>
    public static class ItemStateIcons
    {
        [ProcessScoped("pictures of kinds of items, the same in every session")]
        private static readonly Dictionary<(string Kind, int Look), Sprite> Icons = new();

        /// <summary>
        /// Client: gives <paramref name="item"/> the icon of its state <paramref name="look"/>, in every slot that shows it.
        /// Its <see cref="IIconPose"/> already knows the state.
        /// </summary>
        public static void Show(Item item, int look)
        {
            AttachedContainer holder = item.Container;
            if (holder == null)
            {
                // Lying about, no slot shows it: it is drawn when one next asks.
                item.ItemSprite = null;
                return;
            }

            (string, int) key = (item.Asset != null ? item.Asset.Id : item.name, look);
            if (!Icons.TryGetValue(key, out Sprite icon) || icon == null)
            {
                icon = item.GenerateIcon();
                Icons[key] = icon;
            }

            item.ItemSprite = icon;
            holder.InvokeOnContentChanged(item, item, ContainerChangeType.None);
        }
    }
}
