using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The place a machine works on (its mouth, the plate of a mass driver): a trigger box on the prefab. Finds what is in it
    /// on the server.
    /// </summary>
    internal sealed class MachineSpot
    {
        private Collider[] _found = new Collider[64];
        private readonly AirlockDoorway _bodies = new();
        private readonly List<Item> _items = new();
        private readonly List<Draggable> _furniture = new();
        private readonly List<IFlingTarget> _flingables = new();

        public IReadOnlyList<Item> Items => _items;

        public IReadOnlyList<Draggable> Furniture => _furniture;

        /// <summary>Living creatures in the box (<see cref="IFlingTarget"/>); dead ones come in <see cref="Furniture"/>.</summary>
        public IReadOnlyList<IFlingTarget> Flingables => _flingables;

        /// <summary>Everybody in the box by where they stand or lie; the same test an airlock closes by.</summary>
        public IReadOnlyList<Entity> Bodies => _bodies.Bodies;

        /// <summary>The skeletons in the box, which are nobody (<see cref="AirlockDoorway.Remains"/>).</summary>
        public IReadOnlyList<BodyDraggable> Remains => _bodies.Remains;

        public void Look(BoxCollider box)
        {
            _items.Clear();
            _furniture.Clear();
            _flingables.Clear();
            _bodies.Scan(box, safetiesOn: true);
            Transform at = box.transform;
            int count;
            while ((count = Physics.OverlapBoxNonAlloc(at.TransformPoint(box.center), box.size * 0.5f, _found, at.rotation,
                Physics.AllLayers, QueryTriggerInteraction.Ignore)) == _found.Length)
            {
                // Full: there may be more, and nothing in the box may be missed.
                _found = new Collider[_found.Length * 2];
            }

            for (int i = 0; i < count; i++)
            {
                // A held or stored item's colliders are off, but one worn on a body in the box isn't loose either.
                if (_found[i].GetComponentInParent<Item>() is Item item && item != null)
                {
                    if (item.Holder.Kind == HolderKind.None && !item.Anchored && !item.Deleting && !_items.Contains(item))
                    {
                        _items.Add(item);
                    }
                }
                else if (_found[i].GetComponentInParent<Draggable>() is Draggable piece && piece != null && !piece.IsLocked
                    && !piece.Dragged && !_furniture.Contains(piece))
                {
                    _furniture.Add(piece);
                }
                else if (_found[i].GetComponentInParent<IFlingTarget>() is IFlingTarget flingable && flingable != null
                    && !_flingables.Contains(flingable))
                {
                    _flingables.Add(flingable);
                }
            }
        }
    }
}
