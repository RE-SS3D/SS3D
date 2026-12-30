using FishNet.Object;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Utils;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Server: an item in the air after a throw, until it hits someone or something. Loose items and bodies don't collide in
    /// physics (nobody trips over a pen), so this looks ahead of the item each physics step for a body in its way, and has it
    /// bounce off (<see cref="ThrownHit"/>). Put on an item the first time it is thrown.
    /// </summary>
    public sealed class ThrownItem : MonoBehaviour
    {
        /// <summary>Slower than this it has stopped flying, m/s.</summary>
        private const float SlowSpeed = 1f;

        /// <summary>What is swept of the item's box: less at the corners, which few items fill, and never thinner than this, metres.</summary>
        private const float Trim = 0.85f;
        private const float LeastHalf = 0.05f;

        private readonly RaycastHit[] _hits = new RaycastHit[24];
        private Item _item;
        private Rigidbody _body;
        private NetworkObject _thrower;
        private Bounds _shape;
        private int _bodies;
        private int _solid;

        /// <summary>
        /// Server: <paramref name="thrower"/> has just thrown <paramref name="item"/>. Tells the item, and watches its way. It
        /// never hits the thrower, whose hand it leaves.
        /// </summary>
        public static void ServerBegin(Item item, NetworkObject thrower, string throwerCkey)
        {
            if (item.TryGetComponent(out Rigidbody body))
            {
                ThrownItem flight = item.TryGetComponent(out ThrownItem before) ? before : item.gameObject.AddComponent<ThrownItem>();
                flight.Begin(item, body, thrower);
            }

            foreach (IThrowReleaseHandler handler in item.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(throwerCkey);
            }
        }

        /// <summary>The middle of the item's box: a toolbox hangs a quarter of a metre off its pivot.</summary>
        private Vector3 Centre => _body.position + (_body.rotation * _shape.center);

        private void Begin(Item item, Rigidbody body, NetworkObject thrower)
        {
            _item = item;
            _body = body;
            _thrower = thrower;
            _shape = ShapeOf(item);
            _bodies = LayerMask.GetMask("Characters", HealthLayers.BodyPartsLayerName);
            _solid = LayerMask.GetMask("Default", "Walls");
            enabled = true;
        }

        private void FixedUpdate()
        {
            Vector3 velocity = _body != null ? _body.linearVelocity : Vector3.zero;
            float speed = velocity.magnitude;
            if (_item == null || _item.Holder.Kind != HolderKind.None || _body.isKinematic || speed < SlowSpeed)
            {
                enabled = false;
                return;
            }

            if (TryFindBody(velocity / speed, speed * Time.fixedDeltaTime, out RaycastHit hit, out HumanHealthController person))
            {
                ServerHit(hit, person, velocity);
            }
        }

        // The floor, a wall, a locker or another item: the throw is over, and what rolls on hits nobody.
        private void OnCollisionEnter(Collision collision) => enabled = false;

        /// <summary>The nearest person (<paramref name="person"/>) or creature in the way, with nothing solid before them.</summary>
        private bool TryFindBody(Vector3 way, float ahead, out RaycastHit nearest, out HumanHealthController person)
        {
            nearest = default;
            person = null;
            Vector3 centre = Centre;
            float closest = float.PositiveInfinity;
            // The zones of a standing body are triggers.
            int count = Physics.BoxCastNonAlloc(centre, _shape.extents, way, _hits, _body.rotation, ahead, _bodies, QueryTriggerInteraction.Collide);
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance >= closest || (_thrower != null && hit.collider.transform.IsChildOf(_thrower.transform)))
                {
                    continue;
                }

                // A person is their zones, not the wider capsule they walk with.
                HumanHealthController human = hit.collider.TryGetComponent(out ZoneTargetCollider _)
                    ? hit.collider.GetComponentInParent<HumanHealthController>()
                    : null;
                Transform body = human != null ? human.transform : hit.collider.GetComponentInParent<ICreatureHealth>()?.Root;
                if (body == null || IsBehindWall(centre, hit.collider, body))
                {
                    continue;
                }

                closest = hit.distance;
                nearest = hit;
                person = human;
            }

            return !float.IsPositiveInfinity(closest);
        }

        /// <summary>Someone close behind a thin pane is within the sweep before the pane is.</summary>
        private bool IsBehindWall(Vector3 centre, Collider surface, Transform body) =>
            Physics.Linecast(centre, surface.NearestPoint(centre), out RaycastHit wall, _solid, QueryTriggerInteraction.Ignore)
            && !wall.collider.transform.IsChildOf(body);

        private void ServerHit(RaycastHit hit, HumanHealthController person, Vector3 velocity)
        {
            enabled = false;
            Vector3 at = hit.collider.NearestPoint(Centre);
            // Paper glides into someone and falls: nothing to feel.
            if (ThrowFlight.For(_item).Gravity >= 1f)
            {
                MeleeAudio.ServerPlayThrownHit(at, ThrownHitRules.Volume(ThrowRules.ThrownWeight(_item)));
                if (person != null)
                {
                    ThrownHit.ServerLand(_item, person, hit.collider.GetComponent<ZoneTargetCollider>().Zone, velocity);
                }

                if (_thrower != null && _thrower.TryGetComponent(out CombatInteractionNetwork combat))
                {
                    combat.ObserversNotifyItemStruck(_item.NetworkObject, -velocity.normalized);
                }
            }

            // It started inside them when the distance is 0, and the hit has no surface.
            _body.linearVelocity = ThrownHitRules.Rebound(velocity, hit.distance > 0f ? hit.normal : -velocity);
            _body.angularVelocity *= 0.5f;
            foreach (IThrownHitHandler handler in _item.GetComponents<IThrownHitHandler>())
            {
                handler.ServerOnHitBody(velocity.magnitude);
            }
        }

        /// <summary>
        /// The box around the item's solid parts, turning with it. Read off the shapes themselves: a collider's own bounds only
        /// catch up with an item moved out of a hand at the next physics step.
        /// </summary>
        private static Bounds ShapeOf(Item item)
        {
            Matrix4x4 toItem = Matrix4x4.TRS(item.transform.position, item.transform.rotation, Vector3.one).inverse;
            Bounds shape = default;
            bool any = false;
            foreach (Collider part in item.GetComponentsInChildren<Collider>())
            {
                if (!part.enabled || part.isTrigger)
                {
                    continue;
                }

                Bounds box = ItemMeshCopy.Transformed(LocalBox(part), toItem * part.transform.localToWorldMatrix);
                if (any)
                {
                    shape.Encapsulate(box);
                }
                else
                {
                    shape = box;
                    any = true;
                }
            }

            shape.extents = Vector3.Max(shape.extents * Trim, Vector3.one * LeastHalf);
            return shape;
        }

        private static Bounds LocalBox(Collider part) => part switch
        {
            BoxCollider box => new Bounds(box.center, box.size),
            SphereCollider sphere => new Bounds(sphere.center, Vector3.one * (sphere.radius * 2f)),
            CapsuleCollider capsule => new Bounds(capsule.center, CapsuleSize(capsule)),
            MeshCollider { sharedMesh: not null } mesh => mesh.sharedMesh.bounds,
            _ => default,
        };

        private static Vector3 CapsuleSize(CapsuleCollider capsule)
        {
            Vector3 size = Vector3.one * (capsule.radius * 2f);
            size[capsule.direction] = Mathf.Max(capsule.height, size[capsule.direction]);
            return size;
        }
    }
}
