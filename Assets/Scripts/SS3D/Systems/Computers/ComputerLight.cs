using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// A device's small light, as each client shows it: a glow in every direction, in a hand, in the ID slot or lying about
    /// (/tg/ <c>comp_light_luminosity</c>). Shut in a bag it shows nothing. It only runs while lit.
    /// </summary>
    public sealed class ComputerLight : MonoBehaviour
    {
        [SerializeField] private Light _light;

        private BodyLight _lamp;
        private Item _item;

        public void Show(bool lit, Color colour)
        {
            _light.color = colour;
            enabled = lit;
            if (!lit)
            {
                Lamp.Switch(false);
            }
        }

        private BodyLight Lamp => _lamp != null ? _lamp : _lamp = BodyLight.Of(_light);

        private void Awake()
        {
            // A copy that never spawns (the inventory icon's preview clone) must not shine.
            _item = GetComponentInParent<Item>();
            Lamp.Switch(false);
            enabled = false;
        }

        private void LateUpdate()
        {
            AttachedContainer container = _item != null ? _item.Container : null;
            Lamp.Switch(container == null || container.Type is ContainerType.Hand or ContainerType.Identification);
        }
    }
}
