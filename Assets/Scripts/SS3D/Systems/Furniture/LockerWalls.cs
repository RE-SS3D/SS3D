using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// What of a locker is solid (design inventory-storage.md §8). Shut, all of it: the prefab's one box. Open, its back, sides and
    /// top, so a body can walk in at the front and stand in it, as onto an open closet's tile in /tg/. Every peer sets its own as
    /// the door opens and shuts (<see cref="Locker"/>, which adds one to itself).
    /// </summary>
    public sealed class LockerWalls : MonoBehaviour
    {
        /// <summary>Thin, as a body half a metre wide has to pass between the two sides, metres.</summary>
        private const float SideThickness = 0.02f;

        /// <summary>
        /// Thicker than the sheet that is drawn: whoever stands against it is in the middle of the locker and not in its back, and a
        /// shove from the next tile still finds something to push them against, metres.
        /// </summary>
        private const float BackThickness = 0.1f;

        private readonly List<BoxCollider> _others = new();
        private BoxCollider _box;
        private Bounds _whole;

        /// <summary>The space the shut locker takes up, in the world.</summary>
        public Bounds Around
        {
            get
            {
                Bounds around = _box != null ? _box.bounds : new Bounds(transform.position, Vector3.zero);
                foreach (BoxCollider other in _others)
                {
                    if (other.enabled)
                    {
                        around.Encapsulate(other.bounds);
                    }
                }

                return around;
            }
        }

        private void Awake()
        {
            _box = GetComponent<BoxCollider>();
            if (_box != null)
            {
                _whole = new Bounds(_box.center, _box.size);
            }
        }

        public void SetOpen(bool open)
        {
            if (_box == null)
            {
                return;
            }

            if (open && _others.Count == 0)
            {
                Vector3 low = _whole.min;
                Vector3 high = _whole.max;
                Add(low, new Vector3(low.x + SideThickness, high.y, high.z));
                Add(new Vector3(high.x - SideThickness, low.y, low.z), high);
                Add(new Vector3(low.x, high.y - SideThickness, low.z), high);
            }

            foreach (BoxCollider other in _others)
            {
                other.enabled = open;
            }

            // The prefab's box stays on, as the back: what falls out of a dragged locker is set to pass through it.
            Vector3 size = open ? new Vector3(_whole.size.x, _whole.size.y, BackThickness) : _whole.size;
            _box.size = size;
            _box.center = open ? new Vector3(_whole.center.x, _whole.center.y, _whole.min.z + (BackThickness * 0.5f)) : _whole.center;
        }

        /// <summary>Lets <paramref name="part"/> through the locker, or no longer.</summary>
        public void Ignore(Collider part, bool ignore)
        {
            if (_box != null)
            {
                Physics.IgnoreCollision(part, _box, ignore);
            }

            foreach (BoxCollider other in _others)
            {
                if (other.enabled)
                {
                    Physics.IgnoreCollision(part, other, ignore);
                }
            }
        }

        private void Add(Vector3 low, Vector3 high)
        {
            BoxCollider wall = gameObject.AddComponent<BoxCollider>();
            wall.center = (low + high) * 0.5f;
            wall.size = high - low;
            wall.sharedMaterial = _box.sharedMaterial;
            _others.Add(wall);
        }
    }
}
