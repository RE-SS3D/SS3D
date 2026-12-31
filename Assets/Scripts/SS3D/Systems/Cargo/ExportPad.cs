using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// Where Cargo stands what it sells (cargo.md §7), in place of the supply shuttle's floor. The ordering console sells
    /// what is on every pad at once (<see cref="ExportSale"/>). What is bolted down or being dragged isn't on it.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ExportPad : MonoBehaviour
    {
        [SerializeField]
        [Tooltip("The trigger box over the pad: what is in it is for sale.")]
        private BoxCollider _over;

        private readonly MachineSpot _spot = new();

        private void OnEnable() => SceneRegistry<ExportPad>.Register(this);

        private void OnDisable() => SceneRegistry<ExportPad>.Unregister(this);

        /// <summary>Server: whether <paramref name="item"/> lies on one of the pads.</summary>
        public static bool IsOnOne(Item item)
        {
            foreach (ExportPad pad in SceneRegistry<ExportPad>.All)
            {
                if (pad != null)
                {
                    pad._spot.Look(pad._over);
                    foreach (Item lying in pad._spot.Items)
                    {
                        if (lying == item)
                        {
                            return true;
                        }
                    }
                }
            }

            return false;
        }

        /// <summary>
        /// Server: adds what stands on the pad to <paramref name="goods"/>. False when somebody, or a living creature, is on it.
        /// </summary>
        public bool Look(ICollection<GameObject> goods)
        {
            _spot.Look(_over);
            foreach (Item item in _spot.Items)
            {
                goods.Add(item.gameObject);
            }

            foreach (Draggable piece in _spot.Furniture)
            {
                goods.Add(piece.gameObject);
            }

            return _spot.Bodies.Count == 0 && _spot.Flingables.Count == 0;
        }
    }
}
