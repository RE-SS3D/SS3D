using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Botany
{
    /// <summary>
    /// Keeps a glowing item's light off while the item is out of sight: storing one hides its renderers and leaves lights alone.
    /// Only a glow that <see cref="PlantGlow"/> made for an item has one, so produce that doesn't glow runs nothing.
    /// </summary>
    [RequireComponent(typeof(Light))]
    public sealed class ItemGlow : MonoBehaviour
    {
        private Light _light;
        private Item _item;

        public void Follow(Item item)
        {
            _item = item;
            _light = GetComponent<Light>();
            _light.enabled = item.IsShown;
        }

        private void LateUpdate()
        {
            if (_item != null)
            {
                _light.enabled = _item.IsShown;
            }
        }
    }
}
