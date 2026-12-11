using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// An open container that spills what's in it when it's knocked about (cleaning.md §3): thrown, it splashes all of it out
    /// where it hits, as an open cup does in /tg/; tipped over, it runs out; a hard knock slops some out; and a body that walks
    /// into it pushes it, over if they ran. Held in a hand, it spills all of it when its holder falls down. Everyone sees the
    /// liquid fly (<see cref="LiquidDrops"/>), and the server pours it where it comes down. Stored, it is still.
    /// </summary>
    [RequireComponent(typeof(Item), typeof(SubstanceContainer))]
    public sealed class Spillable : NetworkBehaviour, IThrowReleaseHandler
    {
        // Seconds between two spills, so one knock that touches twice spills once.
        private const float Settle = 0.3f;

        [Tooltip("Where its mouth is, in its own space: where the liquid leaves it.")]
        [SerializeField] private Vector3 _mouth = new(0f, 0.25f, 0f);

        [Tooltip("Degrees from upright past which all of it runs out.")]
        [SerializeField] private float _tipAngle = 65f;

        [Tooltip("How hard (m/s) it must hit something for some to slop out.")]
        [SerializeField] private float _sloshSpeed = 2.5f;

        [Tooltip("How close (m, flat) a body's feet come to it to walk into it.")]
        [SerializeField] private float _reach = 0.4f;

        [Tooltip("Metres a second it is pushed for each the body was going: at a walk, and at a run.")]
        [SerializeField] private Vector2 _kick = new(0.5f, 0.9f);

        [Tooltip("Speeds (m/s): under the first a body shoves it low; over the second it catches the rim and tips it.")]
        [SerializeField] private Vector2 _knockSpeed = new(2f, 3.5f);

        [Tooltip("Share of what's in it a bump slops out: at a walk, and at a run.")]
        [SerializeField] private Vector2 _bumpSlop = new(0.08f, 0.25f);

        private readonly HashSet<HumanoidLivingController> _touching = new();
        private readonly List<HumanoidLivingController> _left = new();

        private Item _item;
        private SubstanceContainer _container;
        private Rigidbody _rigidbody;
        private bool _thrown;
        private float _calmFrom;

        // The hand it's in, its body, and whether that body was down at the last look.
        private AttachedContainer _heldIn;
        private Ragdoll _holder;
        private bool _holderDown;

        bool IThrowReleaseHandler.UsesGrenadeThrow => false;

        private void Awake()
        {
            _item = GetComponent<Item>();
            _container = GetComponent<SubstanceContainer>();
            _rigidbody = GetComponent<Rigidbody>();
        }

        void IThrowReleaseHandler.ServerOnThrown(string throwerCkey) => _thrown = true;

        private void Update()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (_item.Container != null)
            {
                _touching.Clear();
                _thrown = false;
                WatchHolder(_item.Container);
                return;
            }

            _heldIn = null;

            if (Vector3.Angle(transform.up, Vector3.up) > _tipAngle)
            {
                Spill(1f);
            }

            WalkedInto();
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (!IsServerInitialized || _item.Container != null)
            {
                return;
            }

            if (_thrown)
            {
                _thrown = false;
                Spill(1f);
                return;
            }

            float speed = collision.relativeVelocity.magnitude;
            if (speed > _sloshSpeed)
            {
                Spill(Mathf.Clamp(0.15f + (speed - _sloshSpeed) / (_sloshSpeed * 3f), 0.15f, 0.6f));
            }
        }

        // Held in a hand: all of it goes when the holder falls down (slipped, knocked down, collapsed), on the way they were
        // going. Picked up by someone already down, it waits for the next fall.
        private void WatchHolder(AttachedContainer container)
        {
            if (container != _heldIn)
            {
                _heldIn = container;
                _holder = container.ContainerType == ContainerType.Hand ? container.GetComponentInParent<Ragdoll>() : null;
                _holderDown = IsDown(_holder);
                return;
            }

            bool down = IsDown(_holder);
            if (down && !_holderDown)
            {
                Vector3 going = _holder.TryGetComponent(out HumanoidLivingController body) ? body.StepVelocity : Vector3.zero;
                going.y = 0f;
                Spill(1f, going.sqrMagnitude > 0.04f ? going : _holder.transform.forward * 0.8f);
            }

            _holderDown = down;
        }

        private static bool IsDown(Ragdoll body) => body != null && (body.IsKnockedDown || body.IsDowned);

        private void WalkedInto()
        {
            Vector3 here = transform.position;
            foreach (HumanoidLivingController body in BodySoftContact.Bodies)
            {
                if (body != null && IsNear(body.transform.position, here) && _touching.Add(body))
                {
                    Push(body.StepVelocity);
                }
            }

            _left.Clear();
            foreach (HumanoidLivingController body in _touching)
            {
                if (body == null || !IsNear(body.transform.position, here))
                {
                    _left.Add(body);
                }
            }

            foreach (HumanoidLivingController body in _left)
            {
                _touching.Remove(body);
            }
        }

        private bool IsNear(Vector3 feet, Vector3 here)
        {
            Vector2 flat = new(feet.x - here.x, feet.z - here.z);
            return flat.sqrMagnitude < _reach * _reach && Mathf.Abs(feet.y - here.y) < 0.6f;
        }

        // Away the way they were going: a walker shoves it low and slops some out, a runner catches the rim and knocks it over.
        private void Push(Vector3 velocity)
        {
            velocity.y = 0f;
            float speed = velocity.magnitude;
            if (_rigidbody == null || _rigidbody.isKinematic || speed < 0.3f)
            {
                return;
            }

            float run = Mathf.InverseLerp(_knockSpeed.x, _knockSpeed.y, speed);
            Vector3 at = Vector3.Lerp(_rigidbody.worldCenterOfMass, transform.TransformPoint(_mouth), run);
            _rigidbody.AddForceAtPosition(velocity * (Mathf.Lerp(_kick.x, _kick.y, run) * _rigidbody.mass), at, ForceMode.Impulse);
            Spill(Mathf.Lerp(_bumpSlop.x, _bumpSlop.y, run), velocity * 0.5f);
        }

        /// <summary>
        /// Server: throws <paramref name="share"/> of what's in it out of its mouth, faster by <paramref name="shove"/> when it
        /// was just pushed (the push moves it only at the next physics step).
        /// </summary>
        private void Spill(float share, Vector3 shove = default)
        {
            if (_container.IsEmpty || Time.time < _calmFrom || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            _calmFrom = Time.time + Settle;
            List<MixtureEntry> spilled = _container.Take(_container.CurrentVolumeMl * share);
            Vector3 mouth = transform.TransformPoint(_mouth);
            Vector3 moving = _rigidbody != null ? _rigidbody.linearVelocity : Vector3.zero;
            Vector3 velocity = moving * 0.8f + shove + transform.up * 1.2f + Vector3.up * 0.4f;
            float litres = 0f;
            foreach (MixtureEntry entry in spilled)
            {
                litres += entry.VolumeMl * 0.001f;
            }

            if (LiquidDrops.Land(mouth, velocity, out Vector3 landed, out _))
            {
                liquids.ServerPour(landed, spilled);
            }

            ObserversSpill(mouth, velocity, LiquidDrops.ColourOf(FloorLiquidKinds.Current, spilled), litres);
            CleaningSounds.ServerPlay(CleaningSounds.Splash, mouth, NetworkObject, Mathf.Lerp(0.35f, 0.8f, Mathf.Clamp01(litres / 3f)));
        }

        [ObserversRpc]
        private void ObserversSpill(Vector3 from, Vector3 velocity, Color colour, float litres) =>
            LiquidDrops.Splash(from, velocity, 0.9f, colour, litres);
    }
}
