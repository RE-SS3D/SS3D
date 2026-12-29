using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// Server: one item riding conveyor belts, put on it the first time a belt takes it. Left to physics, a pile jams at a bend,
    /// a long thing catches on a wall and something always falls off, and /tg/'s belts lose nothing. So a rider touches
    /// nothing, keeps its height and its pose, and goes where the belt under its middle takes it, until it is picked up,
    /// dragged, knocked away or carried off the last belt. A shut door or a wall ahead stops it.
    /// The mass driver sends it off the same way (<see cref="ServerFling"/>).
    /// </summary>
    internal sealed class BeltRide : MonoBehaviour
    {
        /// <summary>Something pushed it when its speed is this far off what its belt gave it, m/s: it is let go.</summary>
        private const float KnockedSpeed = 1f;

        /// <summary>And the belts leave it alone this long.</summary>
        private const float FreeSeconds = 0.6f;

        /// <summary>How far ahead of its middle it looks for a shut door, metres.</summary>
        private const float Ahead = 0.3f;

        /// <summary>And a machine that stands on the floor, which it comes right up to: a delivery chute takes it from there.</summary>
        private const float AheadOfMachine = 0.1f;

        private const float LayWithin = 0.15f;
        private const float RestSeconds = 0.2f;
        private const float RestSpeed = 0.02f;
        private const float SettleSpeed = 1.5f;
        private const float Gap = 0.01f;

        /// <summary>Drawn from beside a belt it has this long to get over it.</summary>
        private const float DrawSeconds = 0.6f;

        /// <summary>Things thrown together keep passing through each other this long after they are clear of the door.</summary>
        private const float ApartSeconds = 10f;

        private const int Nothing = 0;
        private const int Everything = ~0;

        private readonly List<Rigidbody> _bodies = new();
        private Item _item;
        private Rigidbody _body;
        private Vector2 _scatter;

        /// <summary>How far its lowest point is under its pivot.</summary>
        private float _foot;
        private Vector3 _given;
        private float _freeUntil;
        private float _clearAt;
        private float _apartUntil;
        private bool _flung;
        private bool _pressing;
        private Vector3 _draw;
        private float _drawTop;
        private float _drawUntil;

        /// <summary>One at rest looks again then: a heap on the driver costs next to nothing.</summary>
        private float _restsUntil;

        /// <summary>Its belt pushes it against a machine or a door.</summary>
        public bool Pressing => enabled && _pressing;

        /// <summary>
        /// Server: <paramref name="item"/> rides from here on. False for one something holds, one on a rope, or one just knocked
        /// off a belt.
        /// </summary>
        public static bool ServerBegin(Item item)
        {
            if (!TryGet(item, out BeltRide ride))
            {
                return false;
            }

            if (ride.enabled && !ride._flung)
            {
                return true;
            }

            // One just thrown isn't taken back before it is through the door.
            if (Time.time < ride._freeUntil || (ride.enabled && Time.time < ride._clearAt) || !item.ServerLaunch(Vector3.zero, Vector3.zero))
            {
                return false;
            }

            ride.Hold(Everything);
            ride._flung = false;
            ride._given = Vector3.zero;
            ride._restsUntil = 0f;
            // It may have been put here this very step.
            Physics.SyncTransforms();
            ride._foot = item.transform.position.y - LowestOf(item);
            ride.enabled = true;
            return true;
        }

        /// <summary>
        /// Server: takes <paramref name="item"/> from beside a belt onto it, at <paramref name="velocity"/> and up to
        /// <paramref name="top"/>, through whatever holds it there (<see cref="CarrierEdge"/>).
        /// </summary>
        public static void ServerDraw(Item item, Vector3 velocity, float top)
        {
            if (ServerBegin(item) && item.TryGetComponent(out BeltRide ride))
            {
                ride._draw = velocity;
                ride._drawTop = top;
                ride._drawUntil = Time.time + DrawSeconds;
            }
        }

        /// <summary>
        /// Server: lets <paramref name="item"/> out onto the belt under <paramref name="at"/> on <paramref name="map"/>, to ride whether
        /// it runs yet or not. False with no belt there, or when the item stays where it is.
        /// </summary>
        public static bool ServerLay(Item item, Vector3 at, int map)
        {
            if (item == null || !ConveyorBelt.TryGetAt(at, map, out IItemCarrier carrier))
            {
                return false;
            }

            Vector2 off = Random.insideUnitCircle * LayWithin;
            return ItemLifecycle.ServerReleaseToWorld(item, new Vector3(at.x + off.x, carrier.TopHeight + Gap, at.z + off.y),
                Quaternion.Euler(0f, Random.value * 360f, 0f), onSurface: true) && ServerBegin(item);
        }

        /// <summary>
        /// Server: throws <paramref name="item"/> at <paramref name="velocity"/>. For <paramref name="clearSeconds"/> it touches nothing,
        /// so neither a door's frame nor what flies beside it stops it; then whatever has a floor under it is solid to it again.
        /// </summary>
        public static bool ServerFling(Item item, Vector3 velocity, float clearSeconds)
        {
            if (!TryGet(item, out BeltRide ride) || !item.ServerLaunch(velocity, Vector3.zero, continuous: true))
            {
                return false;
            }

            ride.Hold(Everything);
            ride._flung = true;
            ride._given = velocity;
            ride._clearAt = Time.time + clearSeconds;
            ride._apartUntil = ride._clearAt + ApartSeconds;
            ride.enabled = true;
            return true;
        }

        private static bool TryGet(Item item, out BeltRide ride)
        {
            ride = null;
            if (item == null || item.Deleting || item.Holder.Kind != HolderKind.None || item.Dragged || item.Anchored
                || !item.TryGetComponent(out Rigidbody body))
            {
                return false;
            }

            if (!item.TryGetComponent(out ride))
            {
                ride = item.gameObject.AddComponent<BeltRide>();
                ride.enabled = false;
                ride._item = item;
                ride._body = body;
                ride._scatter = new Vector2(Random.Range(-1f, 1f), Random.Range(-1f, 1f));
            }

            return true;
        }

        private static float LowestOf(Item item)
        {
            float lowest = float.PositiveInfinity;
            foreach (Collider collider in item.NativeColliders)
            {
                if (collider != null && collider.enabled && !collider.isTrigger)
                {
                    lowest = Mathf.Min(lowest, collider.bounds.min.y);
                }
            }

            return float.IsPositiveInfinity(lowest) ? item.transform.position.y : lowest;
        }

        private void FixedUpdate()
        {
            if (_item == null || _item.Holder.Kind != HolderKind.None || _item.Dragged || _body.isKinematic)
            {
                End();
            }
            else if (_flung)
            {
                Fly();
            }
            else
            {
                Ride(Time.fixedDeltaTime);
            }
        }

        private void OnDisable() => Hold(Nothing);

        private void Fly()
        {
            if (Time.time >= _apartUntil)
            {
                End();
            }
            else if (Time.time >= _clearAt)
            {
                // Asked at once: on a slow server its turn may come after it has fallen below the deck.
                if (_body.useGravity == HumanoidSpaceSupport.IsUnsupportedAt(transform.position))
                {
                    _item.ServerCheckSupport();
                }

                // The deck, not whether the station's gravity is on: over one, walls stop it. Loose organs share the walls' layer, so in space it touches nothing: a knock could send it back to the door.
                bool isInSpace = HumanoidSpaceSupport.GetDeckAt(transform.position) == HumanoidSupportState.Unsupported;
                int passes = isInSpace ? Everything : 1 << gameObject.layer;
                if (_body.excludeLayers != passes)
                {
                    Hold(passes);
                }
            }
            else
            {
                Send(_given, 0f);
            }
        }

        private void Ride(float seconds)
        {
            Vector3 going = _body.linearVelocity;
            if (new Vector2(going.x - _given.x, going.z - _given.z).sqrMagnitude > KnockedSpeed * KnockedSpeed)
            {
                _freeUntil = Time.time + FreeSeconds;
                End();
                return;
            }

            if (Time.time < _restsUntil)
            {
                Send(Vector3.zero, 0f);
                return;
            }

            Vector3 at = _body.worldCenterOfMass;
            int map = TileMaps.TileOf(transform).MapId;
            if (!ConveyorBelt.TryGetAt(at, map, out IItemCarrier carrier))
            {
                if (Time.time >= _drawUntil)
                {
                    End();
                    return;
                }

                _given = _draw;
                Send(_draw + (Vector3.up * Mathf.Clamp((_drawTop + Gap + _foot - transform.position.y) / seconds, -SettleSpeed, SettleSpeed)), 0f);
                return;
            }

            Vector3 velocity = carrier.CarryAt(at, _scatter, out float turn);
            _pressing = IsShutAhead(at, velocity, map);
            if (_pressing)
            {
                velocity = Vector3.zero;
                turn = 0f;
            }

            _given = velocity;
            float rise = carrier.TopHeight + Gap + _foot - transform.position.y;
            // One taken in the air goes on falling as it would.
            float fall = Mathf.Max(SettleSpeed, (Physics.gravity.magnitude * seconds) - going.y);
            velocity.y = Mathf.Clamp(rise / seconds, -fall, SettleSpeed);
            if (velocity.sqrMagnitude < RestSpeed * RestSpeed)
            {
                _given = velocity = Vector3.zero;
                _restsUntil = Time.time + (RestSeconds * Random.Range(0.5f, 1f));
            }

            Send(velocity, _bodies.Count > 1 ? 0f : turn);
        }

        /// <summary>Every body of the item goes at <paramref name="velocity"/>, and what gravity adds this step is taken off before.</summary>
        private void Send(Vector3 velocity, float turn)
        {
            foreach (Rigidbody body in _bodies)
            {
                if (body != null && !body.isKinematic)
                {
                    body.linearVelocity = body.useGravity ? velocity - (Physics.gravity * Time.fixedDeltaTime) : velocity;
                    body.angularVelocity = new Vector3(0f, turn, 0f);
                }
            }
        }

        private static bool IsShutAhead(Vector3 at, Vector3 velocity, int map)
        {
            if (velocity.sqrMagnitude < 0.0001f)
            {
                return false;
            }

            TileCoord here = ConveyorBelt.TileAt(at, map);
            Vector3 way = velocity.normalized;
            Vector3 near = at + (way * AheadOfMachine);
            TileCoord next = ConveyorBelt.TileAt(at + (way * Ahead), map);
            return ConveyorBelt.IsShut(here, next) || ConveyorBelt.IsPaned(here, next)
                || (ConveyorBelt.IsMachine(here, ConveyorBelt.TileAt(near, map)) && !ConveyorBelt.TryGetAt(near, map, out IItemCarrier _));
        }

        private void Hold(int layers)
        {
            if (layers != Nothing || _bodies.Count == 0)
            {
                GetComponentsInChildren(true, _bodies);
                // Not those of what is stored in it: taken out on the way, that is on its own.
                _bodies.RemoveAll(body => body.GetComponentInParent<Item>(true) != _item);
            }

            foreach (Rigidbody body in _bodies)
            {
                if (body != null)
                {
                    body.excludeLayers = layers;
                }
            }
        }

        private void End()
        {
            _pressing = false;
            enabled = false;
        }
    }
}
