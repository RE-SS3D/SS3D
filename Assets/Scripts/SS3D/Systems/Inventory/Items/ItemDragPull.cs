using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Entities.Dragging;
using UnityEngine;

namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// Server: pulls a dragged item along every physics step (<see cref="ItemDrag.Pull"/>), and tells
    /// <see cref="DragContacts"/> which floors lie level with it, so the edges between floor tiles don't stop it. Added to an
    /// item the first time it is dragged, and on only while it is: a station holds hundreds of loose items, and a FixedUpdate
    /// on every one of them cost more than the drags. It is also how a dragged item is placed (<see cref="IDragPlaceable"/>),
    /// so <see cref="Item"/> doesn't grow.
    /// </summary>
    [AddComponentMenu("")]
    internal sealed class ItemDragPull : MonoBehaviour, IDragPlaceable
    {
        /// <summary>How far around the item floors are looked for, m: further than it moves in a step.</summary>
        private const float FloorSearchMargin = 0.2f;

        [RoundScoped]
        private static readonly Collider[] Nearby = new Collider[128];

        private readonly List<Collider> _solids = new();

        /// <summary>The floors level with the item's underside, by collider instance id. Physics reads it during its step.</summary>
        private readonly HashSet<int> _levelFloors = new();

        private Item _item;
        private ItemDrag _drag;
        private Rigidbody _rigidbody;

        public static void Begin(Item item, ItemDrag drag, Rigidbody rigidbody)
        {
            if (!item.TryGetComponent(out ItemDragPull pull))
            {
                pull = item.gameObject.AddComponent<ItemDragPull>();
            }

            pull._item = item;
            pull._drag = drag;
            pull._rigidbody = rigidbody;
            pull.enabled = true;
            pull.TakeContacts();
        }

        private void FixedUpdate()
        {
            if (_drag == null || !_drag.InProgress)
            {
                enabled = false;
                return;
            }

            FindLevelFloors();
            _drag.Pull(_item, _rigidbody);
        }

        /// <summary>Server, while dragged: the rope pulls the item along <paramref name="route"/> (<see cref="ItemDrag.Place"/>).</summary>
        public void ServerPlace(IReadOnlyList<Vector3> route)
        {
            if (_drag != null && _item != null)
            {
                _drag.Place(_item, route);
            }
        }

        private void OnDisable() => ReleaseContacts();

        private void TakeContacts()
        {
            ReleaseContacts();
            GetComponentsInChildren(_solids);
            // What lies inside the item (a toolbox's contents) has its own body, or its colliders off.
            _solids.RemoveAll(solid => solid.isTrigger || !solid.enabled || solid.attachedRigidbody != _rigidbody);
            foreach (Collider solid in _solids)
            {
                DragContacts.SlideOver(solid, _levelFloors);
            }
        }

        private void ReleaseContacts()
        {
            foreach (Collider solid in _solids)
            {
                DragContacts.Release(solid);
            }

            _solids.Clear();
            _levelFloors.Clear();
        }

        /// <summary>Finds the fixed colliders around the item that are no higher than its underside.</summary>
        private void FindLevelFloors()
        {
            _levelFloors.Clear();
            if (!TryGetBounds(out Bounds item))
            {
                return;
            }

            int count = Physics.OverlapBoxNonAlloc(item.center, item.extents + (Vector3.one * FloorSearchMargin), Nearby,
                Quaternion.identity, Physics.AllLayers, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Collider near = Nearby[i];
                if (near.attachedRigidbody == null && DragRules.IsLevelFloor(near.bounds.max.y, item.min.y))
                {
                    _levelFloors.Add(near.GetInstanceID());
                }
            }
        }

        private bool TryGetBounds(out Bounds bounds)
        {
            bounds = default;
            bool any = false;
            foreach (Collider solid in _solids)
            {
                if (solid == null || !solid.enabled)
                {
                    continue;
                }

                if (any)
                {
                    bounds.Encapsulate(solid.bounds);
                }
                else
                {
                    bounds = solid.bounds;
                }

                any = true;
            }

            return any;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Nearby, 0, Nearby.Length);
            return 0;
        }
    }
}
