using SS3D.Attributes;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Server: the front of a delivery chute (/tg/ <c>delivery_chute/Bumped</c>). A body that walks into it, a loose thing
    /// pushed or thrown into it, and a crate or locker dragged or shoved into it go in; what only lies or stands beside it
    /// stays. The chute puts it on itself at run
    /// time. Walking and pushing are read by overlap each physics step, since a body its own client moves raises no
    /// collision here; a throw is read from its hit, as it can reach the chute from above that space.
    /// </summary>
    public sealed class DisposalChuteMouth : MonoBehaviour
    {
        /// <summary>How far ahead of the chute's middle, and to either side, the mouth reaches, m.</summary>
        private const float Reach = 0.75f;

        private const float HalfWidth = 0.4f;

        /// <summary>How much further out things are watched, so what comes in is seen coming, m.</summary>
        private const float Watch = 0.5f;

        /// <summary>How much closer something must get in one step to be moving in, m; less is settling.</summary>
        private const float MovedIn = 0.005f;

        /// <summary>/tg/: a mob now and then hits the edge instead, so two chutes can't pass it back and forth forever.</summary>
        private const float EdgeChance = 0.02f;

        /// <summary>A hit slower than this is something set down or settling against it, m/s.</summary>
        private const float ThrownSpeed = 1.5f;

        [RoundScoped]
        private static readonly Collider[] Hits = new Collider[64];

        /// <summary>Thrown things that hit it, taken in the next frame: an item can't enter a container from a physics callback.</summary>
        private readonly List<Item> _hit = new();

        private Dictionary<Component, float> _last = new();
        private Dictionary<Component, float> _now = new();
        private DisposalUnit _unit;

        private void Awake() => _unit = GetComponent<DisposalUnit>();

        private void OnCollisionEnter(Collision collision)
        {
            if (_unit == null || !_unit.IsServerInitialized
                || collision.relativeVelocity.sqrMagnitude < ThrownSpeed * ThrownSpeed)
            {
                return;
            }

            Item item = collision.rigidbody != null ? collision.rigidbody.GetComponentInParent<Item>() : null;
            if (item == null || item.Holder.Kind != HolderKind.None || _hit.Contains(item))
            {
                return;
            }

            // Thrown from the front, and not onto its back half. With nobody behind the throw, where it struck says.
            Vector3 struck = collision.GetContact(0).point;
            Vector3 from = item.ThrownBy != null ? item.ThrownBy.transform.position : struck;
            if (_unit.OpenTo(from) && Vector3.Dot(struck - transform.position, transform.forward) > 0f)
            {
                _hit.Add(item);
            }
        }

        private void Update()
        {
            foreach (Item item in _hit)
            {
                // Picked up again in the frame between: leave it where it is.
                if (item != null && item.Holder.Kind == HolderKind.None)
                {
                    _unit.ServerCatch(item);
                }
            }

            _hit.Clear();
        }

        private void FixedUpdate()
        {
            if (_unit == null || !_unit.IsServerInitialized)
            {
                return;
            }

            Vector3 front = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            float depth = Reach + Watch;
            Vector3 centre = transform.position + (front * (depth * 0.5f)) + (Vector3.up * 0.6f);
            int count = Physics.OverlapBoxNonAlloc(centre, new Vector3(HalfWidth, 0.7f, depth * 0.5f), Hits,
                Quaternion.LookRotation(front, Vector3.up), Physics.AllLayers, QueryTriggerInteraction.Ignore);

            _now.Clear();
            for (int i = 0; i < count; i++)
            {
                if (Hits[i].transform.IsChildOf(transform))
                {
                    continue;
                }

                HumanoidBodyStateMachine body = Hits[i].GetComponentInParent<HumanoidBodyStateMachine>();
                Item item = body == null ? Hits[i].GetComponentInParent<Item>() : null;
                FurnitureParcel furniture = body == null && item == null
                    ? Hits[i].GetComponentInParent<FurnitureParcel>()
                    : null;
                Component thing = body != null ? body : item != null ? item : furniture;
                if (thing == null || _now.ContainsKey(thing))
                {
                    continue;
                }

                Vector3 offset = thing.transform.position - transform.position;
                float ahead = Vector3.Dot(offset, front);
                if (ahead <= 0f || Mathf.Abs(Vector3.Dot(offset, Vector3.Cross(Vector3.up, front))) > HalfWidth)
                {
                    continue;
                }

                _now.Add(thing, ahead);
                // A crate's middle can't come as near as a body's; how far its front face has got is what counts.
                float nearest = furniture != null ? ahead - HalfDepth(Hits[i].bounds, front) : ahead;
                if (!_last.TryGetValue(thing, out float before) || (before - ahead <= MovedIn && !IsPressed(item)))
                {
                    continue;
                }

                if (nearest > Reach)
                {
                    // On its way in: the doors are open by the time it is here. A chute at its flush keeps them shut.
                    if (!_unit.Flushing)
                    {
                        _unit.ServerOpenDoors();
                    }

                    continue;
                }

                if (body != null)
                {
                    if (Random.value >= EdgeChance && !_unit.Holds(body.gameObject))
                    {
                        _unit.ServerTryTakeIn(body.gameObject);
                    }
                }
                else if (furniture != null)
                {
                    _unit.ServerCatch(furniture);
                }
                else if (item.Holder.Kind == HolderKind.None)
                {
                    _unit.ServerCatch(item);
                }
            }

            (_last, _now) = (_now, _last);
        }

        /// <summary>A belt holds it against the chute, which was busy as it came.</summary>
        private static bool IsPressed(Item item) => item != null && item.TryGetComponent(out BeltRide ride) && ride.Pressing;

        private static float HalfDepth(Bounds bounds, Vector3 front) =>
            (Mathf.Abs(front.x) * bounds.extents.x) + (Mathf.Abs(front.z) * bounds.extents.z);

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            System.Array.Clear(Hits, 0, Hits.Length);
            return 0;
        }
    }
}
