using System.Collections.Generic;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// What a body puts on the floor of its own (cleaning.md §2): it throws up when toxins make it sick, as in /tg/, and
    /// pees or poops when its player holds M and clicks the floor or an open container (<see cref="HandWasteExtension"/>).
    /// A bladder and a bowel fill up slowly and unseen; there's no meter, and nothing happens if they're left full.
    /// Everyone sees the liquid leave (<see cref="LiquidDrops"/>); the server pours it where it was aimed, or adds it to the
    /// container, and what the container can't take runs over onto the floor. On <c>Human.prefab</c>
    /// (<c>BodyWastePrefabSetup</c>).
    /// </summary>
    public sealed class BodyWaste : NetworkActor
    {
        /// <summary>Seconds a pee takes.</summary>
        public const float PeeSeconds = 2.5f;

        /// <summary>Seconds a poop takes.</summary>
        public const float PoopSeconds = 1.5f;

        // Litres each holds when full, and seconds it takes to fill from empty; it starts the round part full.
        private const float BladderLitres = 0.35f;
        private const float BladderSeconds = 480f;
        private const float BowelLitres = 0.25f;
        private const float BowelSeconds = 900f;

        // Too little to bother: "You don't need to go."
        private const float LeastToGo = 0.08f;

        // How sick toxins make a body before it throws up (as examine's "You feel nauseous"), how often then on average and at
        // the most, and how much comes up.
        private const float NauseousToxin = 0.25f;
        private const float VomitEvery = 40f;
        private const float VomitGap = 15f;
        private const float VomitLitres = 0.3f;

        // Seconds between the stream's pours, and drops a second in it.
        private const float StreamStep = 0.25f;
        private const float StreamDrops = 45f;

        // Seconds a pee's arc and a poop's drop take to reach a spot a metre away, and the shortest and longest.
        private const float SecondsAMetre = 0.3f;
        private static readonly Vector2 FlightSeconds = new(0.18f, 0.5f);

        private HumanHealthController _health;
        private Transform _head;
        private Transform _hips;

        private float _bladder;
        private float _bowel;
        private float _nextVomit;

        // M held: on the owner, read from the key; on the server, as the owner last said.
        private bool _aiming;

        // The stream: litres a second and where it goes (server), and where it leaves, how fast and for how long each drop
        // flies (every peer). Zero rate: none.
        private float _streamRate;
        private float _streamPoured;
        private WasteAim _streamAim;
        private Vector3 _streamFrom;
        private Vector3 _streamVelocity;
        private float _streamFlight;
        private Color _streamColour;
        private float _streamUntil;

        /// <summary>
        /// The player holds M: a click with an empty hand is this body's own business. The owner reads the key here, when
        /// the click's interactions are gathered, so the server hears of it before it hears of the click.
        /// </summary>
        internal bool IsAiming
        {
            get
            {
                if (IsOwner)
                {
                    PollAim();
                }

                return _aiming;
            }
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _health = GetComponent<HumanHealthController>();
            _head = FindBone(transform, "head");
            _hips = FindBone(transform, "hips");
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _bladder = BladderLitres * Random.Range(0.4f, 0.9f);
            _bowel = BowelLitres * Random.Range(0.3f, 0.8f);
            _nextVomit = Time.time + VomitGap;
        }

        /// <summary>
        /// Aimed by one of this body's own hands, within its reach, at the floor or an open container: nobody makes anyone
        /// else go.
        /// </summary>
        internal bool CanAim(InteractionEvent interactionEvent) =>
            interactionEvent.Source.GetRootSource() is Hand hand && hand.GetComponentInParent<BodyWaste>() == this
            && InteractionExtensions.RangeCheck(interactionEvent) && WasteAim.TryResolve(interactionEvent, out _);

        /// <summary>Server: starts peeing where it's aimed, or says there's no need. False if it didn't start.</summary>
        internal bool ServerStartPee(InteractionEvent interactionEvent)
        {
            if (!IsServerInitialized || !WasteAim.TryResolve(interactionEvent, out WasteAim aim) || !TryGo(_bladder))
            {
                return false;
            }

            Vector3 from = Hips() + Toward(aim.Point) * 0.12f - Vector3.up * 0.05f;
            float flight = FlightTo(from, aim.Point);
            _streamAim = aim;
            _streamRate = _bladder / PeeSeconds;
            _streamPoured = 0f;
            // Here too: on a dedicated server the RPC isn't run.
            _streamFrom = from;
            _streamVelocity = ThrowRules.LaunchVelocity(from, aim.Point, Physics.gravity, flight);
            Color colour = LiquidDrops.ColourOf(FloorLiquidKinds.Current, Of(ReagentIds.Urine, 1f));
            ObserversStream(from, _streamVelocity, flight, colour, PeeSeconds);
            Narrate(aim.Into != null ? ActionMessageKeys.PeesInto : ActionMessageKeys.Pees, ActionVisibility.Public, aim.Into);
            CleaningSounds.ServerPlay(CleaningSounds.Pour, aim.Point, NetworkObject, 0.5f, 1.1f);
            return true;
        }

        /// <summary>Server: the stream stops, done or broken off.</summary>
        internal void ServerStopPee()
        {
            if (!IsServerInitialized || _streamRate <= 0f)
            {
                return;
            }

            _streamRate = 0f;
            ObserversStopStream();
        }

        /// <summary>Server: whether there's enough to poop; says so if not.</summary>
        internal bool ServerCanPoop() => IsServerInitialized && TryGo(_bowel);

        /// <summary>Server: poops where it's aimed.</summary>
        internal void ServerPoop(InteractionEvent interactionEvent)
        {
            if (!IsServerInitialized || _bowel < LeastToGo || !WasteAim.TryResolve(interactionEvent, out WasteAim aim))
            {
                return;
            }

            Vector3 from = Hips() - Vector3.up * 0.12f;
            float flight = FlightTo(from, aim.Point);
            Vector3 velocity = ThrowRules.LaunchVelocity(from, aim.Point, Physics.gravity, flight);
            List<MixtureEntry> mess = Of(ReagentIds.Feces, _bowel);
            Put(aim, ReagentIds.Feces, _bowel);
            _bowel = 0f;
            ObserversSplash(from, velocity, 0.15f, LiquidDrops.ColourOf(FloorLiquidKinds.Current, mess), mess[0].VolumeMl * 0.001f, flight);
            Narrate(aim.Into != null ? ActionMessageKeys.PoopsInto : ActionMessageKeys.Poops, ActionVisibility.Public, aim.Into);
            CleaningSounds.ServerPlay(CleaningSounds.Splat, aim.Point, NetworkObject, 0.6f, 0.75f);
        }

        /// <summary>Server: throws up in front of the body, as a body sick on toxins does now and then.</summary>
        public void ServerVomit()
        {
            if (!IsServerInitialized)
            {
                return;
            }

            Vector3 forward = Flat(transform.forward);
            Vector3 from = Head() + forward * 0.15f - Vector3.up * 0.08f;
            Throw(ReagentIds.Vomit, VomitLitres, from, forward * 1.5f + Vector3.down * 0.3f, 0.45f);
            _nextVomit = Time.time + VomitGap;
            Narrate(ActionMessageKeys.ThrowsUp, ActionVisibility.Public);
            CleaningSounds.ServerPlay(CleaningSounds.Splat, from, NetworkObject, 0.8f);
        }

        private void Update()
        {
            if (IsOwner)
            {
                PollAim();
            }

            if (IsServerInitialized)
            {
                ServerTick();
            }

            if (IsClientInitialized && Time.time < _streamUntil)
            {
                int drops = Mathf.Max(0, Mathf.RoundToInt(StreamDrops * Time.deltaTime + Random.value - 0.5f));
                for (int i = 0; i < drops; i++)
                {
                    LiquidDrops.Throw(_streamFrom, _streamVelocity + Random.insideUnitSphere * 0.08f, Random.Range(0.02f, 0.035f), _streamColour,
                        _streamFlight);
                }
            }
        }

        // The owner tells the server when M goes down or up, so the server offers the same interactions the click asks for.
        private void PollAim()
        {
            bool held = SubSystems.TryGet(out InputSubSystem input) && input.Metabolism != null && input.Metabolism.IsPressed();
            if (held == _aiming)
            {
                return;
            }

            _aiming = held;
            CmdAim(held);
        }

        [ServerRpc]
        private void CmdAim(bool held) => _aiming = held;

        private void ServerTick()
        {
            float dt = Time.deltaTime;
            _bladder = Mathf.Min(BladderLitres, _bladder + BladderLitres / BladderSeconds * dt);
            _bowel = Mathf.Min(BowelLitres, _bowel + BowelLitres / BowelSeconds * dt);

            if (_streamRate > 0f)
            {
                _streamPoured += _streamRate * dt;
                if (_streamPoured >= _streamRate * StreamStep || _bladder <= _streamPoured)
                {
                    float litres = Mathf.Min(_streamPoured, _bladder);
                    _bladder -= litres;
                    _streamPoured = 0f;
                    Put(_streamAim, ReagentIds.Urine, litres);
                }
            }

            if (_health == null)
            {
                return;
            }

            HealthSnapshot health = _health.Snapshot;
            if (health.IsConscious && health.State != HealthState.Dead
                && health.Pools.ToxinConcentration >= NauseousToxin && Time.time >= _nextVomit && Random.value < dt / VomitEvery)
            {
                ServerVomit();
            }
        }

        // Enough to go, or the player is told there's no need.
        private bool TryGo(float litres)
        {
            if (litres >= LeastToGo)
            {
                return true;
            }

            Narrate(ActionMessageKeys.NoNeedToGo, ActionVisibility.TargetOnly);
            return false;
        }

        // Into the container, what it can take; the rest, or all of it on a floor, poured where it was aimed.
        private static void Put(WasteAim aim, string reagentId, float litres)
        {
            if (aim.Into != null)
            {
                litres -= aim.Into.Add(reagentId, litres * 1000f) * 0.001f;
            }

            if (litres > 1e-4f && SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                liquids.ServerPour(aim.Point, reagentId, litres);
            }
        }

        private void Throw(string reagentId, float litres, Vector3 from, Vector3 velocity, float spread)
        {
            List<MixtureEntry> mess = Of(reagentId, litres);
            if (LiquidDrops.Land(from, velocity, out Vector3 landed, out _) && SubSystems.TryGet(out FloorLiquidSubSystem liquids))
            {
                liquids.ServerPour(landed, mess);
            }

            ObserversSplash(from, velocity, spread, LiquidDrops.ColourOf(FloorLiquidKinds.Current, mess), litres, 0f);
        }

        private void Narrate(string key, ActionVisibility visibility, SubstanceContainer into = null)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                NetworkObject body = NetworkObject;
                messages.Narrate(key, visibility == ActionVisibility.TargetOnly ? null : body,
                    visibility == ActionVisibility.TargetOnly ? body : null, into != null ? into.NetworkObject : null, visibility);
            }
        }

        // Flight: seconds each drop flies, or 0 to fly until it meets something solid.
        [ObserversRpc]
        private void ObserversSplash(Vector3 from, Vector3 velocity, float spread, Color colour, float litres, float flight) =>
            LiquidDrops.Splash(from, velocity, spread, colour, litres, flight);

        [ObserversRpc]
        private void ObserversStream(Vector3 from, Vector3 velocity, float flight, Color colour, float seconds)
        {
            _streamFrom = from;
            _streamVelocity = velocity;
            _streamFlight = flight;
            _streamColour = colour;
            _streamUntil = Time.time + seconds;
        }

        [ObserversRpc]
        private void ObserversStopStream() => _streamUntil = 0f;

        private Vector3 Head() => _head != null ? _head.position : transform.position + Vector3.up * 1.55f;

        private Vector3 Hips() => _hips != null ? _hips.position : transform.position + Vector3.up * 0.95f;

        // Flat, from the body toward a point; forward if it's straight below.
        private Vector3 Toward(Vector3 point)
        {
            Vector3 toward = point - transform.position;
            toward.y = 0f;
            return toward.sqrMagnitude > 1e-4f ? toward.normalized : Flat(transform.forward);
        }

        private static float FlightTo(Vector3 from, Vector3 to)
        {
            Vector3 flat = to - from;
            flat.y = 0f;
            return Mathf.Clamp(flat.magnitude * SecondsAMetre, FlightSeconds.x, FlightSeconds.y);
        }

        private static Vector3 Flat(Vector3 forward)
        {
            forward.y = 0f;
            return forward.sqrMagnitude > 1e-6f ? forward.normalized : Vector3.forward;
        }

        private static List<MixtureEntry> Of(string reagentId, float litres) => new() { new MixtureEntry(reagentId, litres * 1000f) };

        private static Transform FindBone(Transform under, string name)
        {
            if (under.name == name)
            {
                return under;
            }

            foreach (Transform child in under)
            {
                Transform found = FindBone(child, name);
                if (found != null)
                {
                    return found;
                }
            }

            return null;
        }
    }
}
