using System.Collections.Generic;
using SS3D.Core.Behaviours;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Server: a locker dragged with its door open loses its contents on the way, topmost first, one for each stretch it
    /// travels. Shut, it keeps everything. The items become ordinary loose ones the moment they leave the heap; they only
    /// pass through the locker's own solid until they are out of it.
    /// </summary>
    [RequireComponent(typeof(Locker))]
    public sealed class LockerSpill : MonoBehaviour
    {
        /// <summary>The locker travels this far for each item it loses, metres.</summary>
        public const float MetresPerItem = 0.22f;

        private const float SecondsBetween = 0.09f;

        /// <summary>A step longer than this is a teleport, not a drag, metres.</summary>
        private const float LongestStep = 1f;

        private const float JoltOnLoss = 0.45f;

        /// <summary>An item whose middle is still in the locker after this long is stored again, seconds.</summary>
        private const float StuckSeconds = 1.5f;

        /// <summary>An item out of the locker that still moves after this long counts as lying where it is, seconds.</summary>
        private const float RestSeconds = 3f;

        /// <summary>What falls out gains at least this on the locker until it is clear, so the locker can't roll over it, metres per second.</summary>
        private const float ClearingSpeed = 1.5f;

        /// <summary>The top of the locker's own floor, which an item on its way out doesn't sink into, metres.</summary>
        private const float FloorHeight = 0.08f;

        private const float Tumble = 5f;

        private struct Falling
        {
            public Item Item;

            /// <summary>Out of the locker, on its way to rest on the floor.</summary>
            public bool Clear;

            /// <summary>When it left the heap, or the locker once it is clear.</summary>
            public float Since;
        }

        private readonly List<Falling> _falling = new();
        private Locker _locker;
        private Draggable _draggable;
        private LockerContents _contents;
        private AttachedContainer _container;
        private Vector3 _last;
        private float _travelled;
        private float _sinceLast;

        private void Awake()
        {
            _locker = GetComponent<Locker>();
            _draggable = GetComponent<Draggable>();
            _contents = GetComponentInChildren<LockerContents>(true);
            _container = _contents != null ? _contents.GetComponent<AttachedContainer>() : null;
            if (_draggable != null)
            {
                _draggable.ServerMoved += Wake;
            }
        }

        private void OnDestroy()
        {
            if (_draggable != null)
            {
                _draggable.ServerMoved -= Wake;
            }
        }

        private void Wake() => enabled = true;

        /// <summary>Server: only while it is dragged or something falls out of it. In between it is off.</summary>
        private void FixedUpdate()
        {
            if (!_locker.IsServerInitialized || _draggable == null || _container == null)
            {
                enabled = false;
                return;
            }

            Vector3 at = transform.position;
            Vector3 step = at - _last;
            _last = at;
            step.y = 0f;
            WatchFalling(step / Time.fixedDeltaTime);
            if (!_draggable.Dragged || !_locker.IsOpen.Value || step.sqrMagnitude > LongestStep * LongestStep)
            {
                _travelled = 0f;
                enabled = _draggable.Dragged || _falling.Count > 0;
                return;
            }

            _sinceLast += Time.fixedDeltaTime;
            _travelled += step.magnitude;
            if (_travelled < MetresPerItem || _sinceLast < SecondsBetween)
            {
                return;
            }

            Item item = _contents.Topmost();
            if (item != null)
            {
                _travelled = 0f;
                _sinceLast = 0f;
                Drop(item, step / Time.fixedDeltaTime);
            }
        }

        /// <summary>
        /// Server, as the door shuts: loose items lying in the locker, thrown in or dropped by someone standing there, are stored
        /// (/tg/ <c>take_contents</c>) before the locker is solid where they lie. One there is no room for is pushed out by it.
        /// </summary>
        internal void ServerTakeIn()
        {
            if (PeerGuard.RefuseOnClient(this) || _container == null)
            {
                return;
            }

            Bounds around = _locker.Walls.Around;
            foreach (Collider found in Physics.OverlapBox(around.center, around.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
            {
                Item item = found.GetComponentInParent<Item>();
                if (item != null && !item.IsInContainer() && IsInside(item))
                {
                    _container.AddItem(item);
                }
            }
        }

        private void Drop(Item item, Vector3 carried)
        {
            _container.RemoveItem(item);
            if (item.Container != null)
            {
                return;
            }

            item.GiveOwnership(null);
            ItemLifecycle.ServerTrack(item);
            _contents.Jolt(JoltOnLoss);
            Ignore(item, true);
            _falling.Add(new Falling { Item = item, Since = Time.time });
            Guide(item, carried);
        }

        /// <summary>
        /// Makes what fell out solid to the locker again once it is clear, and puts back what didn't make it. The map then
        /// keeps the place where it comes to rest.
        /// </summary>
        private void WatchFalling(Vector3 carried)
        {
            for (int i = _falling.Count - 1; i >= 0; i--)
            {
                Falling falling = _falling[i];
                Item item = falling.Item;
                if (item == null)
                {
                    _falling.RemoveAt(i);
                    continue;
                }

                bool taken = item.IsInContainer();
                if (falling.Clear)
                {
                    bool moves = item.TryGetComponent(out Rigidbody loose) && !loose.IsSleeping();
                    if (!taken && moves && Time.time - falling.Since < RestSeconds)
                    {
                        continue;
                    }

                    if (!taken)
                    {
                        ItemLifecycle.ServerTrack(item);
                    }

                    _falling.RemoveAt(i);
                    continue;
                }

                bool leaving = !taken && Touches(item);
                bool stuck = leaving && Time.time - falling.Since >= StuckSeconds;
                bool storedAgain = stuck && IsInside(item) && _container.AddItem(item);
                if (leaving && !storedAgain && (!stuck || IsInside(item)))
                {
                    Guide(item, carried);
                    continue;
                }

                Ignore(item, false);
                if (taken || storedAgain)
                {
                    _falling.RemoveAt(i);
                    continue;
                }

                if (item.TryGetComponent(out Rigidbody body) && !body.isKinematic)
                {
                    body.angularVelocity = Random.insideUnitSphere * Tumble;
                }

                _falling[i] = new Falling { Item = item, Clear = true, Since = Time.time };
            }
        }

        /// <summary>
        /// Until it is clear, the item slides straight out of the front and nothing else: turning or drifting sideways would
        /// put it through the locker's walls. It carries the locker's own speed, so the locker can't overtake it.
        /// </summary>
        private void Guide(Item item, Vector3 carried)
        {
            if (!item.TryGetComponent(out Rigidbody body) || body.isKinematic)
            {
                return;
            }

            float fall = body.linearVelocity.y;
            if (Lowest(item) - transform.position.y < FloorHeight)
            {
                fall = Mathf.Max(fall, 0f);
            }

            Vector3 leaving = Vector3.ClampMagnitude(carried, 4f) + (transform.forward * ClearingSpeed);
            body.linearVelocity = new Vector3(leaving.x, fall, leaving.z);
            body.angularVelocity = Vector3.zero;
        }

        private static float Lowest(Item item)
        {
            float lowest = float.PositiveInfinity;
            foreach (Collider part in item.NativeColliders)
            {
                if (part != null && part.enabled && !part.isTrigger)
                {
                    lowest = Mathf.Min(lowest, part.bounds.min.y);
                }
            }

            return lowest;
        }

        private bool Touches(Item item)
        {
            Bounds around = _locker.Walls.Around;
            foreach (Collider part in item.NativeColliders)
            {
                if (part != null && part.enabled && !part.isTrigger && part.bounds.Intersects(around))
                {
                    return true;
                }
            }

            return false;
        }

        /// <summary>
        /// Its middle is still in the locker. One that only leans on the front is out, held there by what lies before it or
        /// by who drags the locker: it stays where it is.
        /// </summary>
        private bool IsInside(Item item)
        {
            Bounds around = _locker.Walls.Around;
            Vector3 middle = item.transform.position;
            foreach (Collider part in item.NativeColliders)
            {
                if (part != null && part.enabled && !part.isTrigger)
                {
                    middle = part.bounds.center;
                    break;
                }
            }

            return around.Contains(new Vector3(middle.x, around.center.y, middle.z));
        }

        private void Ignore(Item item, bool ignore)
        {
            foreach (Collider part in item.NativeColliders)
            {
                if (part != null && part.enabled && part.gameObject.activeInHierarchy)
                {
                    _locker.Walls.Ignore(part, ignore);
                }
            }
        }
    }
}
