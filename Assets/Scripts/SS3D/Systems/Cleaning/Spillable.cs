using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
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
    /// into it pushes it, over if they ran. Held in a hand, it spills all of it when its holder falls down, and its holder can
    /// throw out what's in it (<see cref="ThrowOutInteraction"/>) when it's a bucket or a water jug (<c>_throwsOut</c>); a cup only pours out. Everyone sees the liquid fly (<see cref="LiquidDrops"/>),
    /// and the server pours it where it comes down. Stored, it is still. A glass one (<c>_shatterSpeed</c> over 0) breaks
    /// instead on a hard hit (<see cref="ShatterRules"/>): all of it spills, and sometimes a glass shard lies where it was.
    /// A bottle (<see cref="BreakableBottle"/>) keeps its drink until it lands when thrown, and leaves its broken self behind.
    /// Nothing spills from it while it is sealed (<see cref="SubstanceContainer.IsOpen"/>): a can's tab opens it.
    /// </summary>
    [RequireComponent(typeof(Item), typeof(SubstanceContainer))]
    public sealed class Spillable : NetworkBehaviour, IThrowReleaseHandler, IThrownHitHandler, IInteractionSourceExtension
    {
        // Seconds between two spills, so one knock that touches twice spills once.
        private const float Settle = 0.3f;

        // Seconds a throw's liquid flies to where it was aimed: from up close, to as far as FarThrow metres off.
        private const float NearFlight = 0.3f;
        private const float FarFlight = 0.55f;
        private const float FarThrow = 3f;

        // A throw comes down as a short, a middle and a long share, at these times the aim's distance; how much of it each is.
        private static readonly float[] ThrowReach = { 0.75f, 1f, 1.2f };
        private static readonly float[] ThrowShare = { 0.3f, 0.45f, 0.25f };

        // Metres its liquid starts off what its mouth is pushed into: a vessel that hits a wall may have its mouth in the wall.
        private const float OffTheWall = 0.05f;

        private static readonly ThrowOutInteraction ThrowOut = new();

        [Tooltip("Where its mouth is, in its own space: where the liquid leaves it.")]
        [SerializeField] private Vector3 _mouth = new(0f, 0.25f, 0f);

        [Tooltip("Degrees from upright past which all of it runs out.")]
        [SerializeField] private float _tipAngle = 65f;

        [Tooltip("How hard (m/s) it must hit something for some to slop out.")]
        [SerializeField] private float _sloshSpeed = 2.5f;

        [Tooltip("Whether its holder can throw out what's in it (a bucket, a water jug); a cup only pours out.")]
        [SerializeField] private bool _throwsOut = true;

        [Tooltip("How hard (m/s) it must hit something to break, as glass does; thrown, it breaks at the first thing it hits. 0: it never breaks.")]
        [SerializeField] private float _shatterSpeed;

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
        private BreakableBottle _bottle;
        private SubstanceContainer _container;
        private Rigidbody _rigidbody;
        private bool _thrown;
        private bool _shattered;
        private float _calmFrom;

        // The hand it's in, its body, and whether that body was down at the last look.
        private AttachedContainer _heldIn;
        private Ragdoll _holder;
        private bool _holderDown;

        bool IThrowReleaseHandler.UsesGrenadeThrow => false;

        private void Awake()
        {
            _item = GetComponent<Item>();
            _bottle = GetComponent<BreakableBottle>();
            _container = GetComponent<SubstanceContainer>();
            _rigidbody = GetComponent<Rigidbody>();
        }

        void IThrowReleaseHandler.ServerOnThrown(string throwerCkey) => _thrown = true;

        void IInteractionSourceExtension.GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions,
            InteractionEvent context)
        {
            if (_throwsOut)
            {
                interactions.Add(InteractionEntry.SourceOnly(ThrowOut));
            }
        }

        /// <summary>Whether it is thrown out of, it is open (a sealed can is not), and there is anything in it to throw out.</summary>
        internal bool CanThrowOut => _throwsOut && _container.IsOpen && !_container.IsEmpty && !_container.Locked;

        /// <summary>
        /// Server: throws all that's in it at <paramref name="aim"/>, in an arc from its mouth, as a bucket of water is flung.
        /// It comes down spread along the way it went, a share short of the aim and a share past it, each where its arc meets
        /// something solid, so none lands past a wall. Into a <paramref name="sink"/>, it goes down the drain.
        /// </summary>
        internal void ServerThrowOut(Vector3 aim, Sink sink)
        {
            if (!IsServerInitialized || !CanThrowOut || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            _calmFrom = Time.time + Settle;
            Vector3 mouth = transform.TransformPoint(_mouth);
            Vector3 across = aim - mouth;
            across.y = 0f;
            float seconds = Mathf.Lerp(NearFlight, FarFlight, across.magnitude / FarThrow);
            Vector3 velocity = (aim - mouth) / seconds - Physics.gravity * (0.5f * seconds);
            Color colour = LiquidDrops.ColourOf(FloorLiquidKinds.Current, _container.Entries);
            float litres = _container.CurrentVolumeMl * 0.001f;
            float spread = velocity.magnitude * 0.12f;

            if (sink != null)
            {
                _container.Empty(MatterAccount.Supply);
                ObserversSpill(mouth, velocity, colour, litres, spread, seconds);
                CleaningSounds.ServerPlay(CleaningSounds.Slosh, sink.transform.position, sink.NetworkObject, 0.6f, 0.85f);
                return;
            }

            float total = _container.CurrentVolumeMl;
            for (int i = 0; i < ThrowReach.Length; i++)
            {
                float shareMl = i == ThrowReach.Length - 1 ? _container.CurrentVolumeMl : total * ThrowShare[i];
                Vector3 going = new(velocity.x * ThrowReach[i], velocity.y, velocity.z * ThrowReach[i]);
                if (!liquids.Moves.TryLand(mouth, going, out Vector3 landed) || !liquids.Moves.PourOut(landed, _container, shareMl))
                {
                    _container.RemoveVolume(MatterAccount.Space, shareMl);
                }
            }

            ObserversSpill(mouth, velocity, colour, litres, spread, 0f);
        }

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

            // Broken, it holds nothing to spill and lies as any item does.
            if (_shattered)
            {
                return;
            }

            // A bottle's neck is narrow: spinning through the air it keeps its drink for where it breaks.
            bool flying = _thrown && _bottle != null;
            if (!flying && Vector3.Angle(transform.up, Vector3.up) > _tipAngle)
            {
                Spill(1f);
            }

            // A sealed can lies as any item does: a body walking into it sends nothing out of it and leaves it where it is.
            if (_container.IsOpen)
            {
                WalkedInto();
            }
        }

        private void OnCollisionEnter(Collision collision) => Knock(collision.relativeVelocity.magnitude);

        void IThrownHitHandler.ServerOnHitBody(GameObject body, float speed) => Knock(speed);

        // Something hit it, or it hit someone, at this speed (m/s).
        private void Knock(float impact)
        {
            if (!IsServerInitialized || _item.Container != null || _shattered)
            {
                return;
            }

            if (ShatterRules.Shatters(_shatterSpeed, impact, _thrown))
            {
                Shatter();
                return;
            }

            if (_thrown)
            {
                _thrown = false;
                Spill(1f);
                return;
            }

            if (impact > _sloshSpeed)
            {
                Spill(Mathf.Clamp(0.15f + (impact - _sloshSpeed) / (_sloshSpeed * 3f), 0.15f, 0.6f));
            }
        }

        // Server: it breaks where it is. Everything in it splashes out, one time in three a shard lies in its place
        // (ShatterRules.ShardChance), the glass's sound plays where it was, and it is gone, or a broken bottle stays. Anything that can't flow out (a
        // frozen remainder) goes with it: UnregisterContainer declares it on delete, so the ledger still balances.
        private void Shatter()
        {
            _shattered = true;
            _calmFrom = 0f;
            Spill(1f);
            Vector3 at = transform.position;
            if (Random.value < ShatterRules.ShardChance && SubSystems.TryGet(out ItemSubSystem items))
            {
                items.SpawnItem(Data.Generated.Items.GlassShard, at, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            }

            CleaningSounds.ServerPlay(CleaningSounds.GlassBreak[Random.Range(0, CleaningSounds.GlassBreak.Length)], at, null, 0.6f, 1.12f);
            if (_bottle != null)
            {
                _bottle.ServerBreak();
                return;
            }

            _item.Delete();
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
            if (_container.IsEmpty || !_container.IsOpen || Time.time < _calmFrom || !SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                return;
            }

            _calmFrom = Time.time + Settle;
            float spilledMl = _container.CurrentVolumeMl * share;
            Color colour = LiquidDrops.ColourOf(FloorLiquidKinds.Current, _container.Entries);
            Vector3 mouth = ClearMouth();
            Vector3 moving = _rigidbody != null ? _rigidbody.linearVelocity : Vector3.zero;
            Vector3 velocity = moving * 0.8f + shove + transform.up * 1.2f + Vector3.up * 0.4f;
            if (!liquids.Moves.TryLand(mouth, velocity, out Vector3 landed) || !liquids.Moves.PourOut(landed, _container, spilledMl))
            {
                _container.RemoveVolume(MatterAccount.Space, spilledMl);
            }

            ObserversSpill(mouth, velocity, colour, spilledMl * 0.001f, 0.9f, 0f);
        }

        // Its mouth, or just this side of what stands between its middle and its mouth: from inside a wall, liquid would fly on
        // through it.
        private Vector3 ClearMouth()
        {
            Vector3 mouth = transform.TransformPoint(_mouth);
            Vector3 middle = _rigidbody != null ? _rigidbody.worldCenterOfMass : transform.position;
            Vector3 reach = mouth - middle;
            float length = reach.magnitude;
            return length > 1e-4f && FloorLiquidGround.RaycastSolid(middle, reach / length, length, out RaycastHit wall)
                ? wall.point + (wall.normal * OffTheWall)
                : mouth;
        }

        // Each drop flies the given seconds, or until it lands when none are given, and then it splashes down where it lands
        // (into a sink, the sink's slosh plays instead).
        [ObserversRpc]
        private void ObserversSpill(Vector3 from, Vector3 velocity, Color colour, float litres, float spread, float seconds)
        {
            LiquidDrops.Splash(from, velocity, spread, colour, litres, seconds);
            if (seconds <= 0f)
            {
                FloorLiquidAudio.SplashWhereItLands(from, velocity, litres);
            }
        }
    }
}
