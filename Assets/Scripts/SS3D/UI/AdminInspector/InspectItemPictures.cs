using FishNet;
using FishNet.Object;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.AdminInspector
{
    /// <summary>
    /// An item's own picture for a cell or a worn slot (the bible draws the game's item renders there): the inventory's icon
    /// (<see cref="Item.ItemSprite"/>, made once per item on this client) of the spawned object a row links to. None when this
    /// client hasn't that object or can't render (batch mode); the well then shows a glyph.
    /// </summary>
    internal static class InspectItemPictures
    {
        public static Sprite For(InspectTarget target)
        {
            // No manager (EditMode): InstanceFinder would log its absence.
            if (target.Kind != InspectTargetKind.Object || FishNet.Managing.NetworkManager.Instances.Count == 0 || InstanceFinder.ClientManager == null
                || !InstanceFinder.ClientManager.Objects.Spawned.TryGetValue(target.ObjectId, out NetworkObject found) || found == null)
            {
                return null;
            }

            Item item = found.GetComponent<Item>();
            return item != null ? item.ItemSprite : null;
        }

        /// <summary>Puts <paramref name="target"/>'s picture in <paramref name="well"/> as <paramref name="picClass"/>, or the box glyph.</summary>
        public static void Fill(VisualElement well, InspectTarget target, string picClass)
        {
            Sprite sprite = For(target);
            if (sprite == null)
            {
                well.Add(Ui.Icon("insp-cell__icon", "insp-icon--box"));
                return;
            }

            VisualElement pic = Ui.Box(picClass);
            pic.name = "insp-pic";
            pic.style.backgroundImage = new StyleBackground(sprite);
            well.Add(pic);
        }
    }
}
