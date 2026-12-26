using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Dragging;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using SS3D.Utils;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Firefighting
{
    /// <summary>
    /// A handheld fire extinguisher (design/atmospherics.md §5, /tg/ <c>/obj/item/extinguisher</c>). Use (E) takes its safety
    /// off, which takes the other hand for the horn, and puts it back on; with it off, a click in Help sprays toward the cursor and a click on a water tank refills it.
    /// The right button aims it (<see cref="ICarriedAimTool"/>): the body and the horn follow the cursor, and a click only sprays.
    /// In Harm it's a club. The server owns the water, the safety and the pace.
    /// </summary>
    public sealed class FireExtinguisher : InteractionTargetNetworkBehaviour, IToggleable, IInteractionSourceExtension,
        IOpenSpaceSource, IExamineContentProvider, IOccupiesBothHands, ICarriedAimTool
    {
        /// <summary>The reagent a tank must hold to refill it.</summary>
        public const string WaterId = "water";

        /// <summary>Under the pickup's, as the flashlight's switch is: a click on one lying about picks it up.</summary>
        private const int SafetyPriority = 20;

        /// <summary>How high the spray flies over the feet (m).</summary>
        private const float SprayHeight = 1f;

        /// <summary>An object this close to a tile's centre (m) stands on that tile, so it doesn't shield it.</summary>
        private const float OnTile = 0.6f;

        /// <summary>How long the body keeps facing where it sprayed (s).</summary>
        private const float FaceSeconds = 0.8f;

        private const string ExamineSafetyOn = "examine.extinguisher.safety_on";
        private const string ExamineSafetyOff = "examine.extinguisher.safety_off";
        private const string ExamineEmpty = "examine.extinguisher.empty";

        [SerializeField]
        private ExtinguisherHose _hose;

        private readonly SyncVar<bool> _safetyOff = new();

        private readonly SyncVar<int> _water = new(ExtinguisherSpray.MaxWater);

        private readonly List<Vector2Int> _tiles = new();

        private Item _item;
        private IInteraction[] _interactions;
        private ExtinguisherSprayInteraction _spray;
        private ExtinguisherSprayInteraction _sprayLast;
        private float _nextSprayAt;
        private ExtinguisherLeak _leak;

        public bool SafetyOff => _safetyOff.Value;

        /// <summary>Owner: the right button holds it aimed.</summary>
        public bool Aimed { get; private set; }

        bool ICarriedAimTool.CanAim => _safetyOff.Value;

        /// <summary>The other hand holds the horn.</summary>
        public bool OccupiesBothHands => _safetyOff.Value;

        public int Water => _water.Value;

        public bool GetState() => _safetyOff.Value;

        protected override void OnAwake()
        {
            base.OnAwake();
            _item = GetComponent<Item>();
            _leak = GetComponent<ExtinguisherLeak>();
            _safetyOff.OnChange += (_, next, _) =>
            {
                TwoHandedWeaponRules.NotifyReservationChanged();
                // It hangs itself up and turns off once the safety is on.
                if (next && _hose != null)
                    _hose.enabled = true;
            };
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new ToggleInteraction
                {
                    OnName = "Put the safety on",
                    OffName = "Take the safety off",
                    Priority = SafetyPriority,
                    RangeCheck = false,
                    CanInteractCallback = InteractionFacing.ActsOnHeldItem,
                },
            };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> interactions, InteractionEvent context)
        {
            _spray ??= new ExtinguisherSprayInteraction(this);
            foreach (IInteractionTarget target in targets)
            {
                if (Aimed)
                    break;

                // Source-only: a tank's reagents can sit on a child the server's target isn't, and no id would match.
                if (PlacedTank.TryFindHolding(target, CoreReagents.Water, out SubstanceContainer tank) && InteractionExtensions.RangeCheck(context.WithTarget(tank)))
                {
                    interactions.Add(InteractionEntry.SourceOnly(new ExtinguisherRefillInteraction(this, tank)));
                    AddSpray(_sprayLast ??= new ExtinguisherSprayInteraction(this, last: true));
                    return;
                }

                // The cabinet's own interactions put it away.
                if (target is ExtinguisherCabinet && InteractionExtensions.RangeCheck(context.WithTarget(target)))
                {
                    AddSpray(_sprayLast ??= new ExtinguisherSprayInteraction(this, last: true));
                    return;
                }
            }

            AddSpray(_spray);

            // The server doesn't know the owner's aim, so it takes a spray at a tank or the cabinet too; there an unaimed click
            // still does the other thing first.
            void AddSpray(ExtinguisherSprayInteraction spray)
            {
                if (_safetyOff.Value)
                    interactions.Add(InteractionEntry.SourceOnly(spray));
            }
        }

        void IAimedTool.SetAimed(bool aimed) => Aimed = aimed;

        // One horn, nothing to turn.
        void IAimedTool.ServerTurn(bool flip)
        {
        }

        public void Toggle()
        {
            if (this.RefuseOnClient()) return;
            if (!_safetyOff.Value && !ServerTakeBothHands())
                return;

            _safetyOff.Value = !_safetyOff.Value;
            ServerPlay(FirefightingAudioTrackIds.Click, 0.4f, 8f);
        }

        /// <summary>Server: fills it from <paramref name="tank"/>. False when there was nothing to take or no room.</summary>
        public bool ServerRefill(SubstanceContainer tank)
        {
            if (this.RefuseOnClient()) return false;
            if (_leak != null && _leak.IsBurst)
                return false;

            float wanted = ExtinguisherSpray.MaxWater - _water.Value;
            int taken = wanted > 0f && tank != null ? Mathf.FloorToInt(Mathf.Min(wanted, tank.GetVolume(CoreReagents.Water))) : 0;
            if (taken <= 0)
                return false;

            // Its charge is a count, not a reservoir: the water goes to the fire account as it's taken, and it gains what the
            // tank gave, which a frozen or locked tank may not.
            int gained = Mathf.FloorToInt(tank.Remove(MatterAccount.Fire, CoreReagents.Water, taken) + 0.001f);
            if (gained <= 0)
                return false;

            _water.Value += gained;
            ServerPlay(FirefightingAudioTrackIds.Refill, 0.6f, 12f);
            return true;
        }

        /// <summary>Server: <paramref name="amount"/> of its water, or what is left, goes out of a hole (<see cref="ExtinguisherLeak"/>).</summary>
        internal void ServerLoseWater(int amount) => _water.Value = Mathf.Max(0, _water.Value - amount);

        /// <summary>Server: sprays from <paramref name="user"/> toward <paramref name="point"/>. False while it isn't ready.</summary>
        public bool ServerSpray(Entity user, Vector3 point)
        {
            if (this.RefuseOnClient()) return false;
            if (user == null || !_safetyOff.Value || Time.time < _nextSprayAt)
                return false;

            _nextSprayAt = Time.time + ExtinguisherSpray.CooldownSeconds;
            if (_water.Value < ExtinguisherSpray.WaterPerSpray)
            {
                ServerPlay(FirefightingAudioTrackIds.Click, 0.4f, 8f);
                return false;
            }

            _water.Value -= ExtinguisherSpray.WaterPerSpray;
            Vector3 origin = user.transform.position + (Vector3.up * SprayHeight);
            Vector3 direction = point - origin;
            direction.y = 0f;
            direction = direction.sqrMagnitude > 0.01f ? direction.normalized : user.transform.forward;

            ServerDouse(origin, direction);
            ServerPushBack(user, direction);
            ServerPlay(FirefightingAudioTrackIds.Spray, 0.75f, 20f);
            ObserversShowSpray(user.NetworkObject, direction);
            return true;
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            string line = _safetyOff.Value
                ? ExamineText.Get(ExamineSafetyOff, "The safety is off.")
                : ExamineText.Get(ExamineSafetyOn, "The safety is on.");

            // Says when it has run dry, not how many sprays are left (owner, 2026-12-25).
            if (_water.Value < ExtinguisherSpray.WaterPerSpray)
            {
                line += " " + ExamineText.Get(ExamineEmpty, "It's <k=warn>empty</k>.");
            }

            sections.Add(new ExamineSection(line, ExamineBand.Close));
        }

        private bool TryFindHolder(out Hands hands, out Hand hand)
        {
            AttachedContainer container = _item.Container;
            hands = container != null ? container.GetComponentInParent<Hands>() : null;
            hand = TwoHandedWeaponRules.FindHandForContainer(hands, container);
            return hand != null;
        }

        /// <summary>The holder's other hand must be free for the horn; they're told if it isn't.</summary>
        private bool ServerTakeBothHands()
        {
            if (!TryFindHolder(out Hands hands, out Hand holding))
                return false;

            Hand other = TwoHandedWeaponRules.FindOtherHand(hands, holding);
            if (other == null || !other.IsEmpty() || CarryHands.IsTaken(other))
            {
                Entity user = hands.GetComponentInParent<Entity>();
                if (user != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
                    messages.Narrate(ActionMessageKeys.OtherHandBusy, null, user.NetworkObject, NetworkObject, ActionVisibility.TargetOnly);

                return false;
            }

            // The hand on the horn can't be the active one.
            hands.ServerSelectHand(holding);
            return true;
        }

        /// <summary>Server: out of the hand, the safety goes back on, so whoever picks it up has their other hand.</summary>
        private void Update()
        {
            if (IsServerInitialized && _safetyOff.Value && !TryFindHolder(out _, out _))
                _safetyOff.Value = false;
        }

        private static bool IsSheltered(Vector3 origin, Vector3 point, LayerMask cover) =>
            !LineOfSight.HasLineOfSight(origin, point, cover, out RaycastHit hit, QueryTriggerInteraction.Ignore)
            && hit.distance < Vector3.Distance(origin, point) - OnTile;

        /// <summary>Cools every tile the spray reaches, and puts out the burning fuel and people in it.</summary>
        private void ServerDouse(Vector3 origin, Vector3 direction)
        {
            LayerMask cover = LayerMask.GetMask("Default", "Walls");
            if (SubSystems.TryGet(out AtmosSubSystem atmos) && atmos.Simulation != null)
            {
                foreach (TileMap map in SubSystems.Get<TileSubSystem>().Maps.All)
                {
                    if (map != null)
                        ServerCool(atmos, map, origin, direction, cover);
                }
            }

            if (SubSystems.TryGet(out NapalmSubSystem napalm))
            {
                napalm.ServerDouse(point =>
                {
                    point.y = origin.y;
                    return ExtinguisherSpray.Reaches(origin, direction, point) && !IsSheltered(origin, point, cover);
                });
            }
        }

        /// <summary>One map's tiles in the spray: a shuttle's lie across the station's grid at any angle.</summary>
        private void ServerCool(AtmosSubSystem atmos, TileMap map, Vector3 origin, Vector3 direction, LayerMask cover)
        {
            ExtinguisherSpray.CollectTiles(map.Frame.ToMap(origin), map.Frame.DirectionToMap(direction), _tiles);
            foreach (Vector2Int cell in _tiles)
            {
                var tile = new TileCoord(map.MapId, cell);
                Vector3 at = TileMaps.CentreOf(tile, origin.y);
                if (TileMaps.TileUnder(at).Equals(tile) && !IsSheltered(origin, at, cover))
                    ExtinguisherSpray.Cool(atmos.LedgerSite, tile);
            }
        }

        /// <summary>
        /// Newton's third law, for a body with nothing to stand on or sitting in a seat on wheels (/tg/ <c>newtonian_move</c>,
        /// which rolls an office chair): the float coasts, the seat glides back and the sitter flops.
        /// </summary>
        private static void ServerPushBack(Entity user, Vector3 direction)
        {
            if (!user.TryGetComponent(out HumanoidLivingController controller))
            {
                return;
            }

            if (user.TryGetComponent(out HumanoidBodyStateMachine body) && body.Snapshot.IsFloating)
            {
                controller.ServerAddCoastImpulse(-direction * ZeroGravityRules.MinThrowDeltaV);
            }
            else if (SeatRegistry.IsRolling(user.gameObject))
            {
                controller.ServerAddSeatPush(-direction * SeatRules.SprayPush, SeatRules.MaxGlide,
                    SeatRules.SpraySpin * SeatRules.SpinFromPush(user.transform.forward, -direction));
            }
        }

        private void ServerPlay(string trackId, float volume, float range)
        {
            if (SubSystems.TryGet(out AudioSubSystem audio))
                audio.PlayAudioSource(AudioType.Sfx, trackId, transform.position, NetworkObject, false, volume, SoundPitch.Vary(), 1f, range);
        }

        [ObserversRpc]
        private void ObserversShowSpray(NetworkObject user, Vector3 direction)
        {
            // It faces what it sprays even on the move, or a body walking away would spray back through itself.
            if (user != null && user.IsOwner && user.TryGetComponent(out HumanoidController controller))
                controller.FaceThrow(Quaternion.LookRotation(direction).eulerAngles.y, FaceSeconds);

            _hose.Spray(direction);
        }
    }
}
