using FishNet.Object;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Inventory.Items;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// Server: the opening on top of a unit that catches what is thrown at it (/tg/ <c>hitby</c>): three in four drop in,
    /// the rest bounce off the rim. A trigger the unit puts on itself at run time.
    /// </summary>
    public sealed class DisposalMouth : MonoBehaviour
    {
        /// <summary>Slower than this an item was set down or is settling, not thrown, m/s.</summary>
        private const float ThrownSpeed = 1.5f;

        private const float DropInChance = 0.75f;

        /// <summary>Thrown items over the opening, taken in the next frame: an item can't enter a container from a physics callback.</summary>
        private readonly List<Item> _thrown = new();

        private DisposalUnit _unit;
        private Item _bounced;
        private float _bouncedAt;

        public static void Create(DisposalUnit unit)
        {
            Bounds bounds = default;
            bool found = false;
            foreach (Renderer renderer in unit.GetComponentsInChildren<Renderer>())
            {
                if (!found)
                {
                    bounds = renderer.bounds;
                    found = true;
                }
                else
                {
                    bounds.Encapsulate(renderer.bounds);
                }
            }

            float top = found ? bounds.max.y : unit.transform.position.y + 1f;
            GameObject mouth = new("DisposalMouth") { layer = LayerMask.NameToLayer("Ignore Raycast") };
            mouth.transform.SetParent(unit.transform, false);
            mouth.transform.position = new Vector3(unit.transform.position.x, top + 0.15f, unit.transform.position.z);
            BoxCollider trigger = mouth.AddComponent<BoxCollider>();
            trigger.isTrigger = true;
            trigger.size = new Vector3(0.7f, 0.3f, 0.7f);
            mouth.AddComponent<DisposalMouth>()._unit = unit;
        }

        private void OnTriggerEnter(Collider other)
        {
            if (_unit == null || !_unit.IsServerInitialized)
            {
                return;
            }

            Item item = other.GetComponentInParent<Item>();
            Rigidbody body = other.attachedRigidbody;
            if (item == null || body == null || item.Holder.Kind != HolderKind.None
                || body.linearVelocity.sqrMagnitude < ThrownSpeed * ThrownSpeed
                || (item == _bounced && Time.time < _bouncedAt + 1f) || _thrown.Contains(item))
            {
                return;
            }

            _thrown.Add(item);
        }

        private void Update()
        {
            if (_thrown.Count == 0)
            {
                return;
            }

            foreach (Item item in _thrown)
            {
                // Picked up again in the frame between: leave it where it is.
                if (item != null && item.Holder.Kind == HolderKind.None)
                {
                    Land(item);
                }
            }

            _thrown.Clear();
        }

        private void Land(Item item)
        {
            // Read first: going into the unit's container isn't a throw any more.
            NetworkObject thrower = item.ThrownBy;
            if (Random.value < DropInChance && _unit.ServerCatch(item))
            {
                _unit.ServerSayThrown(ActionMessageKeys.DisposalLanded, thrower, item);
                return;
            }

            _unit.ServerSayThrown(ActionMessageKeys.DisposalBounced, thrower, item);

            _bounced = item;
            _bouncedAt = Time.time;
            Vector3 away = item.transform.position - _unit.transform.position;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : DisposalEffects.AnyWay();
            item.ServerLaunch((away * 2f) + (Vector3.up * 2f), Random.insideUnitSphere * 8f);
        }
    }
}
