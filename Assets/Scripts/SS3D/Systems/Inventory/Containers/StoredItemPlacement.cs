using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// Puts a stored item where its container keeps it: out of sight inside, in plain view in an open one, or let go again.
    /// So what shows and what holds it always change together (Documents/architecture/TECH_DEBT.md §1.40). <see cref="AttachedContainer"/> calls it as items
    /// come and go, and a container that shows what it holds (an open locker) calls it as it opens and shuts.
    /// </summary>
    public static class StoredItemPlacement
    {
        /// <summary>Puts the item away: hidden and held inside, as the container keeps its items.</summary>
        public static void PutAway(AttachedContainer container, Item item)
        {
            if (container.HideItems)
            {
                item.SetVisibility(false);
                ItemStorageHistory.Stored(item);
            }

            if (container.AttachItems && !container.HasCustomDisplay)
            {
                item.transform.SetParent(container.transform, false);
                item.transform.localPosition = container.AttachmentOffset;
            }
        }

        /// <summary>Shows the item where it is stored, hanging from <paramref name="holder"/>.</summary>
        public static void Display(Item item, Transform holder)
        {
            item.SetVisibility(true);
            ItemStorageHistory.Forget(item);
            item.transform.SetParent(holder, false);
            item.transform.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        }

        /// <summary>The item left its container: it can be seen again.</summary>
        public static void Reveal(AttachedContainer container, Item item)
        {
            if (container.HideItems)
            {
                item.SetVisibility(true);
                ItemStorageHistory.LeftStorage(item);
            }
        }

        /// <summary>
        /// Lets the item go from <paramref name="holder"/>, where it is. False when something else holds it already, as on a
        /// client that heard of that first.
        /// </summary>
        public static bool LetGo(Item item, Transform holder)
        {
            if (item == null || item.transform.parent != holder)
            {
                return false;
            }

            item.transform.SetParent(null, true);
            return true;
        }
    }
}
