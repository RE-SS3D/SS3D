using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// A slippery item on the floor, the banana peel first (cleaning.md §3). The server watches the standing bodies: one
    /// that moves onto the item squishes it, and if it was moving at a walk or faster it slips (<see cref="SlipLaunch.ServerSlip"/>).
    /// As in /tg/'s <c>/datum/component/slippery</c>, a slip happens on stepping on, not on standing there, so a body must
    /// step off before it can slip on the same item again, and walking is no protection; only
    /// <see cref="Galoshes"/> are. Held or stored, it does nothing,
    /// and while it skids away from a slip it slips nobody: the skid would otherwise run it under people who never walked
    /// onto it.
    /// </summary>
    [RequireComponent(typeof(Item))]
    public sealed class Slippery : NetworkBehaviour
    {
        /// <summary>Splat.ogg, a step onto it (`AssetDatabases.Sounds`, registered by the banana recipe).</summary>
        public const string SquishSound = "bbc50505d2224753aabe5f1dc915dcb1";

        /// <summary>Slip.ogg, /tg/'s slip (`sound/misc/slip.ogg`), registered by the banana recipe.</summary>
        public const string SlipSound = "d5cbca659db1e9e42a0885af437e0513";

        /// <summary>How close (m, flat) a body's feet must come to the item's centre to step on it.</summary>
        [SerializeField] private float _reach = 0.3f;

        /// <summary>Below this speed (m/s) a body steps on the item without slipping: shuffling, or nudged onto it.</summary>
        [SerializeField] private float _minSlipSpeed = 0.6f;

        /// <summary>The item shoots out from under the foot this fast (m/s) when someone slips on it.</summary>
        [SerializeField] private float _kickSpeed = 4.5f;

        /// <summary>
        /// How fast the skid dies away (1/s). The skid is frictionless and slows by this damping instead, so it starts
        /// sharp, slows fast, and goes about <c>speed / damping</c> metres whatever floor it's on.
        /// </summary>
        [SerializeField] private float _slideDamping = 1.4f;

        /// <summary>How fast (rad/s) it spins flat on the floor as it skids.</summary>
        [SerializeField] private float _slideSpin = 16f;

        /// <summary>The squash on everyone's screen; optional.</summary>
        [SerializeField] private SquishVisual _squish;

        /// <summary>Feet this far above or below the item (m) are not on it: a body on another deck, or the item in the air.</summary>
        private const float VerticalReach = 0.4f;

        /// <summary>Below this speed (m/s) a skid ends: the item's own friction comes back and stops it dead.</summary>
        private const float StopSpeed = 0.6f;

        /// <summary>The skid ends after this long (s) whatever happens.</summary>
        private const float MaxSlideSeconds = 3f;

        /// <summary>A skid can't end before this (s): the kick's hop has to land first.</summary>
        private const float MinSlideSeconds = 0.15f;

        private readonly HashSet<HumanoidLivingController> _onTop = new();
        private readonly List<HumanoidLivingController> _left = new();
        private readonly List<Collider> _ignored = new();
        private Item _item;
        private Rigidbody _rigidbody;
        private Collider _collider;
        private PhysicsMaterial _restMaterial;
        private PhysicsMaterial _slideMaterial;
        private float _restDamping;
        private float _restAngularDamping;
        private float _slideTime = -1f;

        public override void OnStartServer()
        {
            base.OnStartServer();
            _item = GetComponent<Item>();
            _rigidbody = GetComponent<Rigidbody>();
            _collider = GetComponent<Collider>();
            _restMaterial = _collider != null ? _collider.sharedMaterial : null;
            _onTop.Clear();
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            EndSlide();
            if (_slideMaterial != null)
            {
                Destroy(_slideMaterial);
            }
        }

        private void Update()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            if (_item.Container != null)
            {
                _onTop.Clear();
                EndSlide();
                return;
            }

            UpdateSlide();

            Vector3 position = transform.position;
            foreach (HumanoidLivingController body in BodySoftContact.Bodies)
            {
                if (body == null || !IsOver(body.transform.position, position, _reach))
                {
                    continue;
                }

                if (_onTop.Add(body))
                {
                    SteppedOn(body);
                }
            }

            _left.Clear();
            foreach (HumanoidLivingController body in _onTop)
            {
                if (body == null || !IsOver(body.transform.position, position, _reach))
                {
                    _left.Add(body);
                }
            }

            foreach (HumanoidLivingController body in _left)
            {
                _onTop.Remove(body);
            }
        }

        /// <summary>Whether feet at <paramref name="feet"/> stand on an item at <paramref name="item"/>.</summary>
        public static bool IsOver(Vector3 feet, Vector3 item, float reach)
        {
            if (Mathf.Abs(feet.y - item.y) > VerticalReach)
            {
                return false;
            }

            Vector2 flat = new(feet.x - item.x, feet.z - item.z);
            return flat.sqrMagnitude <= reach * reach;
        }

        /// <summary>
        /// Whether a body stepping on at <paramref name="velocity"/> slips, given it can (<see cref="SlipLaunch.CanSlip"/>).
        /// A <paramref name="skidding"/> item came to the body, not the other way round, so it only squishes.
        /// </summary>
        public static bool Slips(Vector3 velocity, float minSpeed, bool skidding)
        {
            if (skidding)
            {
                return false;
            }

            velocity.y = 0f;
            return velocity.sqrMagnitude >= minSpeed * minSpeed;
        }

        /// <summary>Server: everyone near hears someone slip at <paramref name="at"/>.</summary>
        internal static void PlaySlip(Vector3 at, NetworkObject source)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, SlipSound, at, source, false, 0.9f, Random.Range(0.92f, 1.12f), 1f, 14f);
            }
        }

        private void SteppedOn(HumanoidLivingController body)
        {
            // A body lying on the floor, or dragged over it, rolls over the item without a squish.
            if (!body.TryGetComponent(out Ragdoll ragdoll) || ragdoll.Presentation != BodyPresentationState.Locomotion)
            {
                return;
            }

            Vector3 velocity = body.StepVelocity;
            bool holds = body.TryGetComponent(out BodySoles soles) && soles.HoldsOn(FloorLiquidSlip.Water);
            bool slipped = !holds && Slips(velocity, _minSlipSpeed, _slideTime >= 0f) && SlipLaunch.ServerSlip(ragdoll, velocity);
            RpcSquish(slipped);
            // /tg/'s slip for a slip, a soft squish for a careful step; never quite the same pitch twice.
            if (!slipped)
            {
                if (SubSystems.TryGet(out AudioSubSystem audio))
                {
                    audio.PlayAudioSource(AudioType.Sfx, SquishSound, transform.position, NetworkObject, false,
                        0.4f, Random.Range(1f, 1.2f), 1f, 12f);
                }

                return;
            }

            PlaySlip(transform.position, NetworkObject);
            Kick(body, velocity);

            ActionMessageSubSystem messages = SubSystems.GetOrNull<ActionMessageSubSystem>();
            if (messages != null)
            {
                messages.Narrate(ActionMessageKeys.SlippedOn, body.NetworkObject, NetworkObject, null, ActionVisibility.Public);
            }
        }

        /// <summary>
        /// Shoots the item out from under the foot, roughly the way the body was going: a sharp flat skid, spinning,
        /// frictionless until it slows (<see cref="UpdateSlide"/>). It passes through the slipper's own body until then,
        /// or the falling body would land on it and stop it dead.
        /// </summary>
        private void Kick(HumanoidLivingController body, Vector3 velocity)
        {
            if (_rigidbody == null || _rigidbody.isKinematic)
            {
                return;
            }

            if (_collider != null)
            {
                foreach (Collider part in body.GetComponentsInChildren<Collider>())
                {
                    if (part != null && part != _collider)
                    {
                        Physics.IgnoreCollision(_collider, part, true);
                        _ignored.Add(part);
                    }
                }
            }

            Vector3 forward = velocity;
            forward.y = 0f;
            forward = Quaternion.AngleAxis(Random.Range(-30f, 30f), Vector3.up) * forward.normalized;
            float kick = _kickSpeed * Random.Range(0.8f, 1.25f);
            StartSlide();
            // Replace its motion outright so the kick is the same snap whatever it was doing; a small hop clears the shoe.
            _rigidbody.linearVelocity = forward * kick + Vector3.up * Random.Range(0.3f, 0.8f);
            _rigidbody.angularVelocity = Vector3.up * (_slideSpin * Random.Range(0.6f, 1.2f) * (Random.value < 0.5f ? -1f : 1f));
        }

        private void StartSlide()
        {
            if (_collider == null || _rigidbody == null)
            {
                return;
            }

            if (_slideMaterial == null)
            {
                // Minimum combine wins over the floor's average, so the skid ignores the floor's friction.
                _slideMaterial = new PhysicsMaterial("Skid")
                {
                    dynamicFriction = 0f,
                    staticFriction = 0f,
                    frictionCombine = PhysicsMaterialCombine.Minimum,
                    bounciness = 0f,
                    bounceCombine = PhysicsMaterialCombine.Minimum,
                };
            }

            if (_slideTime < 0f)
            {
                _restDamping = _rigidbody.linearDamping;
                _restAngularDamping = _rigidbody.angularDamping;
            }

            _collider.sharedMaterial = _slideMaterial;
            _rigidbody.linearDamping = _slideDamping;
            _rigidbody.angularDamping = _slideDamping;
            _slideTime = 0f;
        }

        private void UpdateSlide()
        {
            if (_slideTime < 0f)
            {
                return;
            }

            _slideTime += Time.deltaTime;
            Vector3 flat = _rigidbody != null ? _rigidbody.linearVelocity : Vector3.zero;
            flat.y = 0f;
            if (_slideTime >= MaxSlideSeconds || (_slideTime >= MinSlideSeconds && flat.sqrMagnitude < StopSpeed * StopSpeed))
            {
                EndSlide();
            }
        }

        /// <summary>The item's own friction comes back, which stops what's left of the skid within a few centimetres.</summary>
        private void EndSlide()
        {
            if (_slideTime < 0f)
            {
                return;
            }

            _slideTime = -1f;
            if (_collider != null)
            {
                _collider.sharedMaterial = _restMaterial;
                foreach (Collider part in _ignored)
                {
                    if (part != null)
                    {
                        Physics.IgnoreCollision(_collider, part, false);
                    }
                }
            }

            _ignored.Clear();

            if (_rigidbody != null)
            {
                _rigidbody.linearDamping = _restDamping;
                _rigidbody.angularDamping = _restAngularDamping;
            }
        }

        [ObserversRpc]
        private void RpcSquish(bool hard)
        {
            if (_squish != null)
            {
                _squish.Play(hard);
            }
        }
    }
}
