#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.StructuralDamage
{
    public enum ExplosiveKind { C4, X4, Minibomb }

    /// <summary>Server-owned explosive fuse; clients seek one countdown recording from the replicated deadline.</summary>
    public sealed class TimedCharge : InteractionTargetNetworkBehaviour, IInteractionSourceExtension, IThrowReleaseHandler
    {
        public const float FuseSeconds = 15f;
        public const float DefuseSeconds = 3f;
        private readonly SyncVar<bool> _armed = new();
        private readonly SyncVar<double> _deadline = new();
        private readonly SyncVar<bool> _attached = new();
        [SerializeField] private ExplosiveKind _kind;
        [SerializeField] private ChargeCountdownDisplay _display;
        [SerializeField] private string _countdownId;
        [SerializeField] private string _confirmId;
        [SerializeField] private Object _wirecuttersAsset;
        private bool _spent;
        private AudioSource _countdown;
        private double _playingDeadline;
        private TileCoord _targetTile;
        private Vector2 _coneDirection;

        private double Now
        {
            get
            {
                NetworkObject network = GetComponent<NetworkObject>();
                FishNet.Managing.Timing.TimeManager clock = network != null ? network.TimeManager : null;
                return clock != null ? clock.TicksToTime(clock.Tick) : 0d;
            }
        }
        public ExplosiveKind Kind => _kind;
        public float FuseDuration => _kind == ExplosiveKind.Minibomb ? 5f : FuseSeconds;
        public bool Armed => _armed.Value;
        public float Remaining => _armed.Value ? Mathf.Max(0f, (float)(_deadline.Value - Now)) : FuseDuration;
        public string Label => _kind == ExplosiveKind.Minibomb ? "minibomb" : _kind.ToString();

        public override IInteraction[] CreateTargetInteractions(InteractionEvent e) =>
            new IInteraction[] { new ArmInteraction(this), new DefuseInteraction(this) };

        public void GetSourceInteractions(IInteractionTarget[] targets, List<InteractionEntry> entries, InteractionEvent context)
        {
            // The minibomb is thrown like any held item (throw mode) and arms at release.
            if (HeldHand(context) == null || _kind == ExplosiveKind.Minibomb) return;
            if (_armed.Value || _spent) return;
            HashSet<PlacedTileObject> seen = new();
            foreach (IInteractionTarget target in targets)
            {
                InteractionEvent candidate = context.WithTarget(target);
                PlacedTileObject placed = AttachmentTarget(candidate);
                if (placed == null || !seen.Add(placed)) continue;
                entries.Add(new InteractionEntry(target, new AttachInteraction(this)));
            }
        }

        private void Update()
        {
            if (!GetComponent<NetworkObject>().IsSpawned) return;
            // Picked up, the charge is stored, which let go of its mount (Item.SetHolder).
            if (IsServerInitialized && _attached.Value && GetComponent<Item>().Container != null) _attached.Value = false;
            // The wall or door it was stuck to is gone (often blown by another charge in the same pile): fall
            // instead of hanging in the air.
            if (IsServerInitialized && _attached.Value && !AttachedSurfaceStands())
            {
                _attached.Value = false;
                GetComponent<Item>().ServerSetHold(ItemHolds.WallMount, false);
            }
            if (IsServerInitialized && _armed.Value && !_spent && Now >= _deadline.Value)
            {
                Detonate();
                return;
            }
            if (!IsClientInitialized) return;
            _display?.Show(Remaining, _armed.Value, Now);
            if (!_armed.Value) { StopCountdown(); return; }
            if (Remaining <= 0f || _playingDeadline == _deadline.Value) return;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                _countdown = audio.PlayAudioSourceLocal(AudioType.Sfx, _countdownId, transform.position,
                    GetComponent<NetworkObject>(), volume: 0.7f, minRange: 1f, maxRange: 12f,
                    startTime: Mathf.Max(0f, FuseDuration - Remaining));
                if (_countdown != null) _playingDeadline = _deadline.Value;
            }
        }

        public override void OnStopClient()
        {
            StopCountdown();
            base.OnStopClient();
        }

        private void StopCountdown()
        {
            if (_countdown != null && _countdown.transform.parent == transform)
            {
                _countdown.Stop();
                _countdown.transform.SetParent(null);
            }
            _countdown = null;
            _playingDeadline = 0d;
        }

        /// <summary>Explosives are lobbed, not thrown overhand.</summary>
        public bool UsesGrenadeThrow => true;

        /// <summary>A thrown minibomb arms as it leaves the hand; an interrupted throw keeps it unarmed.</summary>
        [Server]
        public void ServerOnThrown(string throwerCkey)
        {
            if (_kind == ExplosiveKind.Minibomb) Arm(throwerCkey);
        }

        [Server]
        private void Arm(string ckey)
        {
            if (_armed.Value || _spent) return;
            _deadline.Value = Now + FuseDuration;
            _armed.Value = true;
            GamemodeEventLog.Write(this, "{charge} armed by {ckey} at {location}, detonation in {seconds} s",
                Label, ckey ?? "?", GamemodeEventLog.Where(transform.position), FuseDuration);
        }

        [Server]
        private void Defuse(string ckey)
        {
            if (!_armed.Value || _spent || Now >= _deadline.Value || _kind == ExplosiveKind.Minibomb) return;
            _armed.Value = false;
            GamemodeEventLog.Write(this, "{charge} defused by {ckey} at {location}", Label, ckey ?? "?", GamemodeEventLog.Where(transform.position));
            RpcConfirm();
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcConfirm()
        {
            StopCountdown();
            if (SubSystems.TryGet(out AudioSubSystem audio))
                audio.PlayAudioSourceLocal(AudioType.Sfx, _confirmId, transform.position, null,
                    volume: 0.65f, pitch: 0.85f, minRange: 1f, maxRange: 12f);
        }

        [Server]
        private void Detonate()
        {
            _spent = true;
            _armed.Value = false;
            GamemodeEventLog.Write(this, "{charge} detonated at {location}", Label, GamemodeEventLog.Where(transform.position));
            if (SubSystems.TryGet(out TileSubSystem tiles) && tiles.CurrentMap != null
                && tiles.QueryService != null && SubSystems.TryGet(out StructuralDamageSubSystem damage))
            {
                TileCoord tile = _attached.Value ? _targetTile
                    : tiles.QueryService.WorldToTile(transform.position, tiles.CurrentMap.MapId);
                if (_kind == ExplosiveKind.X4 && _attached.Value)
                    damage.ResolveShapedCharge(tile, _coneDirection);
                else
                    damage.ResolveBlast(tile, _kind == ExplosiveKind.Minibomb ? 90f : _kind == ExplosiveKind.X4 ? 240f : 180f,
                        _kind == ExplosiveKind.X4 ? 60f : 45f, _kind == ExplosiveKind.Minibomb);
            }
            ItemLifecycle.ServerDelete(GetComponent<Item>());
        }

        private bool AttachedSurfaceStands()
        {
            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
                return true;
            return tiles.QueryService.TryGetOccupant(_targetTile, TileLayer.Turf, Direction.North, out ITileOccupant occupant)
                && occupant is PlacedTileObject placed
                && (placed.GenericType == TileObjectGenericType.Wall || placed.GenericType == TileObjectGenericType.Door);
        }

        private bool HasCutters(InteractionEvent e)
        {
            Item tool = e.Source.GetComponent<Item>();
            return tool != null && tool.Asset != null && tool.Asset == _wirecuttersAsset;
        }

        private Hand HeldHand(InteractionEvent e)
        {
            Hand hand = e?.Source?.GetRootSource() as Hand;
            return hand != null && hand.ItemInHand == GetComponent<Item>() ? hand : null;
        }

        /// <summary>Pose for a charge on a wall with horizontal outward <paramref name="normal"/>.</summary>
        /// <remarks>The broad back is -Y, so the readout (+Y) faces the person attaching it. Digit tops are +Z;
        /// pinning +Z to world up keeps the countdown level on every wall facing. FromToRotation left the roll
        /// to the shortest arc, so the digits read upright, sideways or upside down depending on the wall.</remarks>
        public static Quaternion WallMountRotation(Vector3 normal) => Quaternion.LookRotation(Vector3.up, normal);

        private static PlacedTileObject AttachmentTarget(InteractionEvent e) =>
            TryAttachmentSurface(e, out PlacedTileObject target, out _, out _) ? target : null;

        private static bool TryAttachmentSurface(InteractionEvent e, out PlacedTileObject target,
            out Vector3 point, out Vector3 normal)
        {
            target = null;
            point = default;
            normal = default;
            if (e?.Target is not IGameObjectProvider provider || !e.HasPoint) return false;
            target = provider.GameObject.GetComponentInParent<PlacedTileObject>();
            if (target == null || target.Layer != TileLayer.Turf
                || (target.GenericType != TileObjectGenericType.Wall && target.GenericType != TileObjectGenericType.Door))
                return false;
            // Interaction RPC sends a point, not the client normal. Recompute the contact on both peers.
            IInteractionSource root = e.Source.GetRootSource();
            Vector3 origin = root is IInteractionOriginProvider reach ? reach.InteractionOrigin : root.GameObject.transform.position;
            Vector3 delta = e.Point - origin;
            if (delta.sqrMagnitude < 0.001f) return false;
            Ray ray = new(origin, delta.normalized);
            float nearest = delta.magnitude + 0.25f;
            bool found = false;
            foreach (Collider collider in target.GetComponentsInChildren<Collider>())
            {
                if (collider.isTrigger || !collider.enabled || StationBounds.IsCeiling(collider)
                    || !collider.Raycast(ray, out RaycastHit hit, nearest)) continue;
                nearest = hit.distance;
                point = hit.point;
                normal = hit.normal;
                found = true;
            }
            return found && Vector3.Distance(point, e.Point) < 0.25f
                && new Vector2(normal.x, normal.z).sqrMagnitude > 0.5f;
        }

        private sealed class ArmInteraction : IInteraction
        {
            private readonly TimedCharge _charge;
            public ArmInteraction(TimedCharge charge) => _charge = charge;
            // A minibomb's arm outranks its other in-hand verbs for Use; it is never offered on the floor, so pickup wins there.
            public int Priority => _charge._kind == ExplosiveKind.Minibomb ? 40 : 15;
            public string GetName(InteractionEvent e) => $"Arm {_charge.Label} ({_charge.FuseDuration:0} seconds)";
            public string GetGenericName() => "ArmC4";
            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Power;
            public bool CanInteract(InteractionEvent e) => _charge != null && !_charge._armed.Value && !_charge._spent
                && (_charge._kind != ExplosiveKind.X4 || _charge._attached.Value)
                // A minibomb arms in hand (Use) or on a throw, never on the floor; C4 and X4 arm loose or attached.
                && (_charge._kind == ExplosiveKind.Minibomb
                    ? _charge.HeldHand(e) != null
                    : _charge.GetComponent<Item>().Container == null)
                && InteractionExtensions.RangeCheck(e);
            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (CanInteract(e)) _charge.Arm(GamemodeEventLog.CkeyOf(e));
                return false;
            }
        }

        private sealed class AttachInteraction : IInteraction, INarratedInteraction
        {
            private readonly TimedCharge _charge;
            private FishNet.Object.NetworkObject _actor;
            private FishNet.Object.NetworkObject _surface;
            public AttachInteraction(TimedCharge charge) => _charge = charge;

            // Close: those beside the operative notice it (action-messages.md §4, breaching charge).
            public bool TryGetNarration(InteractionEvent e, out InteractionNarration narration)
            {
                narration = default;
                if (_actor == null || !_charge._attached.Value || !_charge._armed.Value)
                {
                    return false;
                }

                narration = new InteractionNarration(SS3D.Systems.ActionMessages.ActionMessageKeys.PlantCharge,
                    (byte)SS3D.Systems.ActionMessages.ActionVisibility.Close, _actor, _surface, null);
                return true;
            }
            public int Priority => 40;
            public string GetName(InteractionEvent e) => $"Attach and arm {_charge.Label}";
            public string GetGenericName() => "AttachCharge";
            public Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Power;
            public bool CanInteract(InteractionEvent e) => _charge != null && !_charge._armed.Value && !_charge._spent
                && _charge.HeldHand(e) != null && AttachmentTarget(e) != null && InteractionExtensions.RangeCheck(e);
            public bool Start(InteractionEvent e, InteractionReference reference)
            {
                if (!CanInteract(e) || !SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null) return false;
                if (!TryAttachmentSurface(e, out PlacedTileObject target, out Vector3 contact, out Vector3 surfaceNormal)) return false;
                _actor = InteractionNarration.ActorOf(e);
                string ckey = GamemodeEventLog.CkeyOf(e); // before the charge leaves the hand
                _surface = target.GetComponentInParent<FishNet.Object.NetworkObject>();
                Vector3 normal = new Vector3(surfaceNormal.x, 0f, surfaceNormal.z).normalized;
                _charge._targetTile = tiles.QueryService.WorldToTile(target.transform.position, tiles.CurrentMap.MapId);
                _charge._coneDirection = new Vector2(-normal.x, -normal.z);
                Item item = _charge.GetComponent<Item>();
                Quaternion rotation = WallMountRotation(normal);
                float thickness = item.GetComponent<BoxCollider>().size.y;
                _charge.HeldHand(e).PlaceHeldItemOutOfHand(contact + normal * (thickness * 0.5f + 0.01f), rotation);
                // ItemUtility.Place lifts floor drops; a wall charge needs the exact contact pose.
                ItemUtility.SetWorldPose(item.transform, contact + normal * (thickness * 0.5f + 0.01f), rotation);
                item.ServerSetHold(ItemHolds.WallMount, true);
                _charge._attached.Value = true;
                _charge.Arm(ckey);
                return false;
            }
        }

        private sealed class DefuseInteraction : DelayedInteraction, IInteraction, IToolInteraction
        {
            private readonly TimedCharge _charge;
            public DefuseInteraction(TimedCharge charge) { _charge = charge; Delay = DefuseSeconds; CheckInterval = 0.1f; }
            public int Priority => 40;
            public override string GetName(InteractionEvent e) => $"Defuse {_charge.Label} (wirecutters)";
            public override string GetGenericName() => "DefuseC4";
            public override Sprite GetIcon(InteractionEvent e) => InteractionIconLookup.Power;
            public override bool CanInteract(InteractionEvent e) => _charge != null && _charge._kind != ExplosiveKind.Minibomb
                && _charge._armed.Value && !_charge._spent && _charge.Remaining > 0f && _charge.HasCutters(e)
                && InteractionExtensions.RangeCheck(e);
            protected override void StartDelayed(InteractionEvent e, InteractionReference reference) => _charge.Defuse(GamemodeEventLog.CkeyOf(e));
            public override void Cancel(InteractionEvent e, InteractionReference reference) { }
        }
    }
}
