using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Area;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Examine;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Furniture.FireSafety
{
    /// <summary>
    /// The emergency shutter around a doorway (design/atmospherics.md §5): sunk in the floor until the air on either side
    /// turns dangerous (<see cref="AirHazard"/>) or a fire alarm rings in an area beside it, then it rises and holds the air.
    /// It opens by itself once both sides are safe; the airlock inside it can't open until then. No access and no power: anyone with a crowbar can pry it, and it shuts
    /// again behind them.
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    [DefaultExecutionOrder(-10)] // RestingSkin adds a renderer, and others on the door list its renderers in Awake.
    public sealed class Firelock : NetworkBehaviour, IDynamicTileOccupant, IInteractionTarget, IExamineContentProvider, IUseTarget
    {
        /// <summary>Atmos ticks between checks of the air beside it (0.4 s).</summary>
        private const int PollTicks = 2;

        /// <summary>Seconds the air has to stay safe before it opens again.</summary>
        private const float ReopenSeconds = 3f;

        /// <summary>How far from the doorway's middle whoever pried it may stand before it shuts behind them (metres).</summary>
        private const float HoldRadius = 1.6f;

        /// <summary>
        /// Seconds it stays up after whoever pried it lets go, before it may shut: /tg/'s 2 s for a pry that isn't held. Past
        /// <see cref="HoldRadius"/> a runner is still in the doorway's draught, and it shut on their heels (owner, 2026-12-14).
        /// </summary>
        private const float ReleaseGraceSeconds = 2f;

        private const float KnockVolume = 0.7f;

        private static readonly int OpenState = Animator.StringToHash("Open");
        private static readonly int ShutState = Animator.StringToHash("Shut");

        private static readonly Vector2Int[] Sides = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };

        [SerializeField]
        private Animator _animator;

        /// <summary>The shutter's solid and sight block, active only while it is up. It also marks the doorway a body has to clear first.</summary>
        [SerializeField]
        private BoxCollider _blocker;

        private readonly SyncVar<bool> _shut = new();

        /// <summary>The server tick it last dropped on: a remote owner's step keeps the blocker until it saw it drop (<see cref="DoorwayHold"/>).</summary>
        private readonly SyncVar<uint> _openedTick = new();

        private readonly AirlockDoorway _doorway = new();

        private AirlockPanelMotion _motion;
        private RestingSkin _skin;
        private DoorwayHold _doorwayHold;
        private IInteraction[] _interactions;

        /// <summary>What this peer's model shows; unset until the first time it is shown, which snaps without playing the motion.</summary>
        private bool? _shownShut;

        /// <summary>Server: whoever pried it and is still holding it open, or null.</summary>
        private Entity _holder;

        private int _ticks;
        private float _lastDanger = float.NegativeInfinity;

        /// <summary>Server: when the last holder let go (<see cref="ReleaseGraceSeconds"/>); in the future while the station AI holds it up.</summary>
        private float _releasedAt = float.NegativeInfinity;

        /// <summary>Out of the way: the doorway is open as far as this shutter goes.</summary>
        public bool IsOpen => !_shut.Value;

        /// <summary>Server: someone with a crowbar is holding it open.</summary>
        public bool IsHeldOpen => _holder != null;

        /// <summary>Server: the air or an alarm beside it wanted it shut at the last check.</summary>
        public bool WantsShut { get; private set; }

        public TileCoord Tile => TileMaps.TileOf(transform);

        private void Awake()
        {
            _shut.OnChange += HandleShutChanged;
            _skin = RestingSkin.For(GetComponentInChildren<SkinnedMeshRenderer>(true));
        }

        private void OnEnable() => SceneRegistry<Firelock>.Register(this);

        private void OnDisable() => SceneRegistry<Firelock>.Unregister(this);

        public override void OnStartServer()
        {
            base.OnStartServer();
            // Spread the checks: a station's firelocks don't all read their air on the same tick.
            _ticks = (int)((uint)ObjectId % PollTicks);
            AtmosSubSystem.Channel.Subscribe(ServerTick);
            Show();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            Show();
        }

        public override void OnStopServer()
        {
            AtmosSubSystem.Channel.Unsubscribe(ServerTick);
            base.OnStopServer();
        }

        private void OnDestroy()
        {
            AtmosSubSystem.Channel.Unsubscribe(ServerTick);
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            if (IsOpen)
                return Array.Empty<IInteraction>();

            return _interactions ??= new IInteraction[] { new FirelockPryInteraction(this), new FirelockKnockInteraction(this) };
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (!IsOpen)
                sections.Add(new ExamineSection("It's shut. A crowbar would pry it open."));
        }

        /// <summary>Server: <paramref name="holder"/> pries it up and holds it while they stay in the doorway.</summary>
        public bool ServerPry(Entity holder)
        {
            if (!IsServerInitialized || IsOpen || holder == null)
                return false;

            _holder = holder;
            SetShut(false, forced: true);
            return true;
        }

        /// <summary>
        /// Server: the station AI lifts every shut firelock on <paramref name="airlock"/>'s doorway for
        /// <paramref name="seconds"/>. They drop again after it while the danger lasts, once the doorway is clear.
        /// </summary>
        public static void ServerLiftAround(AirLockOpener airlock, float seconds)
        {
            if (airlock == null || !airlock.TryGetComponent(out PlacedTileObject door) || door.tileObjectSO == null)
                return;

            TileCoord origin = TileMaps.TileOf(airlock.transform);
            List<Vector2Int> doorTiles = door.GridOffsetList;
            foreach (Firelock firelock in SceneRegistry<Firelock>.All)
            {
                TileCoord tile = firelock.Tile;
                if (!firelock.IsServerInitialized || firelock.IsOpen || tile.MapId != origin.MapId || !doorTiles.Contains(tile.Grid - origin.Grid))
                    continue;

                firelock._releasedAt = Time.time + seconds - ReleaseGraceSeconds;
                firelock.SetShut(false, forced: false);
            }
        }

        public void ServerKnock()
        {
            if (IsServerInitialized && !IsOpen && SubSystems.TryGet(out AudioSubSystem audio))
                audio.PlayAudioSource(AudioType.Sfx, FireSafetyAudioTrackIds.Knock, transform.position, null, false, KnockVolume, SoundPitch.Vary());
        }

        /// <summary>Whether a firelock's doorway borders <paramref name="area"/>: its own tile or one beside it is in it.</summary>
        public bool Borders(AreaId area)
        {
            if (!SubSystems.TryGet(out AreaSubSystem areas))
                return false;

            TileCoord tile = Tile;
            if (IsIn(areas, tile, area))
                return true;

            foreach (Vector2Int side in Sides)
            {
                if (IsIn(areas, new TileCoord(tile.MapId, tile.Grid + side), area))
                    return true;
            }

            return false;
        }

        /// <summary>Whether a shut firelock stands on any tile of <paramref name="airlock"/>. True on clients too.</summary>
        public static bool IsShutAround(AirLockOpener airlock)
        {
            if (airlock == null || !airlock.TryGetComponent(out PlacedTileObject door) || door.tileObjectSO == null)
                return false;

            TileCoord origin = TileMaps.TileOf(airlock.transform);
            // Built on every read, and this runs while hovering and reaching: only once, and only if any firelock is shut.
            List<Vector2Int> doorTiles = null;
            IReadOnlyList<Firelock> firelocks = SceneRegistry<Firelock>.All;
            for (int i = 0; i < firelocks.Count; i++)
            {
                if (firelocks[i].IsOpen)
                    continue;

                doorTiles ??= door.GridOffsetList;
                TileCoord tile = firelocks[i].Tile;
                if (tile.MapId == origin.MapId && doorTiles.Contains(tile.Grid - origin.Grid))
                    return true;
            }

            return false;
        }

        /// <summary>The shutter's next state given what the last check found. Pure, for tests.</summary>
        public static bool ShouldBeShut(bool isShut, bool wantsShut, float secondsSafe) =>
            wantsShut || (isShut && secondsSafe < ReopenSeconds);

        private void ServerTick()
        {
            if (!IsServerInitialized || ++_ticks < PollTicks)
                return;

            _ticks = 0;
            if (_holder != null)
            {
                if (IsHolding(_holder))
                    return;

                _holder = null;
                _releasedAt = Time.time;
            }

            if (Time.time - _releasedAt < ReleaseGraceSeconds)
                return;

            WantsShut = ServerFindsDanger();
            if (WantsShut)
                _lastDanger = Time.time;

            bool shut = ShouldBeShut(_shut.Value, WantsShut, Time.time - _lastDanger);
            // It waits for a body or a crate to clear the doorway, rather than close on it: the next check tries again.
            if (shut != _shut.Value && (!shut || _doorway.Scan(_blocker, safetiesOn: true) == DoorwayClose.Close))
                SetShut(shut, forced: false);
        }

        private bool ServerFindsDanger()
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
                return false;

            TileCoord tile = Tile;
            // Not its own tile: a shut firelock traps a little of the bad air in there, which would hold it shut for good.
            foreach (Vector2Int side in Sides)
            {
                if (AirHazard.TileIsDangerous(atmos.Simulation, new TileCoord(tile.MapId, tile.Grid + side), withMargin: _shut.Value))
                    return true;
            }

            IReadOnlyList<FireAlarmController> alarms = SceneRegistry<FireAlarmController>.All;
            for (int i = 0; i < alarms.Count; i++)
            {
                if (alarms[i].IsRinging && alarms[i].ServerTryGetArea(out AreaId area) && Borders(area))
                    return true;
            }

            return false;
        }

        private bool IsHolding(Entity holder)
        {
            if (holder == null || !holder.isActiveAndEnabled)
                return false;

            Ragdoll ragdoll = holder.GetComponentInChildren<Ragdoll>();
            if (ragdoll != null && ragdoll.Presentation != BodyPresentationState.Locomotion)
                return false;

            Vector3 offset = holder.transform.position - transform.position;
            offset.y = 0f;
            return offset.sqrMagnitude <= HoldRadius * HoldRadius;
        }

        private void SetShut(bool shut, bool forced)
        {
            if (!shut && _shut.Value)
                _openedTick.Value = TimeManager.Tick;

            _shut.Value = shut;
            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                string clip = forced ? AirlockAudioTrackIds.AirlockForced : shut ? Sounds.AirlockClose : Sounds.AirlockOpen;
                audio.PlayAudioSource(AudioType.Sfx, clip, transform.position, null, pitch: SoundPitch.Vary());
            }
        }

        private void HandleShutChanged(bool previous, bool next, bool asServer)
        {
            // Before the first Show (a late joiner's spawn copy) the start callback shows it instead, without the motion.
            if (_shownShut.HasValue)
                Show();

            DoorwayHold.Note(ref _doorwayHold, this, !next, () => _openedTick.Value, 0f, BuildHoldBox);
        }

        /// <summary>A copy of the blocker's box beside it: the blocker's own object is off while the shutter is down.</summary>
        private BoxCollider BuildHoldBox() => _blocker == null ? null
            : DoorwayHold.BuildBox(_blocker.transform.parent, _blocker.center, _blocker.size, _blocker.gameObject.layer, _blocker.transform);

        private void Show()
        {
            bool shut = _shut.Value;
            if (_shownShut == shut)
                return;

            bool snap = !_shownShut.HasValue;
            _shownShut = shut;
            if (_blocker != null)
                _blocker.gameObject.SetActive(shut);

            if (_animator != null)
            {
                _skin?.Move();
                _motion ??= new AirlockPanelMotion(this, _animator, () => _skin?.Rest(_shownShut == true ? 1 : 0));
                _motion.Begin(moves: !snap);
                _animator.Play(shut ? ShutState : OpenState, 0, snap ? 1f : 0f);
            }

            TileMaps.NotifyTileStateChanged(Tile);
        }

        private static bool IsIn(AreaSubSystem areas, TileCoord tile, AreaId area) =>
            areas.TryGetAreaForTile(tile, out AreaRecord record) && record.Id == area;
    }
}
