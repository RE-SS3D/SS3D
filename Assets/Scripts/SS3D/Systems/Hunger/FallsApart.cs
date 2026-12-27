using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using Random = UnityEngine.Random;

namespace SS3D.Systems.Hunger
{
    /// <summary>
    /// Food stacked from loose parts that comes apart on a hard knock (hunger.md §3): a burger. Thrown, it does at the first thing
    /// it hits; let fall, at <see cref="KnockSpeed"/> or faster. The server puts each part where it stood in the stack, sends it
    /// off a little, and deletes the whole. A bitten one has lost its share of the parts, from the top.
    /// </summary>
    [RequireComponent(typeof(Item), typeof(Rigidbody))]
    public sealed class FallsApart : MonoBehaviour, IThrowReleaseHandler
    {
        /// <summary>
        /// Metres a second it must hit something at to come apart: as a glass breaks (<c>ShatterRules.GlassSpeed</c>), so a drop from
        /// the hand or a knock off a table does it, and a shove along the floor or being set down doesn't.
        /// </summary>
        public const float KnockSpeed = 3.5f;

        // Metres a second each part goes off sideways, and radians a second it turns, at most.
        private const float Scatter = 0.8f;
        private const float Tumble = 5f;

        // How long a throw counts as one: longer than any flight, and over soon if someone caught it.
        private const float ThrowSeconds = 3f;

        // The share of the whole's speed after the knock that its parts keep.
        private const float KeptSpeed = 0.5f;

        /// <summary>One part of the stack.</summary>
        [Serializable]
        public struct Part
        {
            [Tooltip("What falls out.")]
            public Item Prefab;

            [Tooltip("Where it stands in the whole, in the whole's own space.")]
            public Vector3 Position;
        }

        [SerializeField]
        [Tooltip("What it is stacked from, bottom first.")]
        private Part[] _parts = Array.Empty<Part>();

        private Item _item;
        private Rigidbody _rigidbody;
        private float _thrownUntil = float.NegativeInfinity;
        private bool _apart;

        public IReadOnlyList<Part> Parts => _parts;

        bool IThrowReleaseHandler.UsesGrenadeThrow => false;

        private void Awake()
        {
            _item = GetComponent<Item>();
            _rigidbody = GetComponent<Rigidbody>();
        }

        /// <summary>How many of <paramref name="parts"/> are left of food with <paramref name="bitesLeft"/> of its bites.</summary>
        public static int PartsLeft(int parts, int bitesLeft, int bites) =>
            bites <= 0 ? parts : Mathf.CeilToInt(parts * (float)bitesLeft / bites);

        void IThrowReleaseHandler.ServerOnThrown(string throwerCkey) => _thrownUntil = Time.time + ThrowSeconds;

        private void OnCollisionEnter(Collision collision)
        {
            if (_apart || !_item.IsServerInitialized || _item.Container != null)
            {
                return;
            }

            if (Time.time < _thrownUntil || collision.relativeVelocity.magnitude >= KnockSpeed)
            {
                ServerComeApart();
            }
        }

        private void ServerComeApart()
        {
            if (!SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            _apart = true;
            int left = TryGetComponent(out EdibleItemExtension food) ? PartsLeft(_parts.Length, food.BitesLeft, food.Bites) : _parts.Length;
            Vector3 going = _rigidbody.linearVelocity * KeptSpeed;
            for (int i = 0; i < left; i++)
            {
                Item part = items.SpawnItem(_parts[i].Prefab.Asset.Id, transform.TransformPoint(_parts[i].Position), transform.rotation, false);
                Vector2 aside = Random.insideUnitCircle * Scatter;
                part.ServerLaunch(going + new Vector3(aside.x, 0f, aside.y), Random.insideUnitSphere * Tumble);
            }

            _item.Delete();
        }
    }
}
