using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// Keeps a glowing item's light off while the item is out of sight: storing one hides its renderers and leaves lights alone.
    /// It goes through <see cref="BodyLight"/>, so produce in the hand of someone in a disposal unit or a pipe stays dark too.
    /// Only a glow that <see cref="PlantGlow"/> made for an item has one, so produce that doesn't glow runs nothing.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class ItemGlow : MonoBehaviour
    {
        private BodyLight _lamp;
        private Item _item;

        public void Follow(Item item)
        {
            _item = item;
            _lamp = BodyLight.Of(GetComponent<Light>());
            _lamp.Switch(item.IsShown);
        }

        private void LateUpdate()
        {
            if (_item != null)
            {
                _lamp.Switch(_item.IsShown);
            }
        }
    }
}
