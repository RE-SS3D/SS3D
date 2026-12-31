using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Area;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using UnityEngine;

namespace SS3D.Systems.Furniture.FireSafety
{
    /// <summary>
    /// The wall fire alarm (design/atmospherics.md §5): anyone can pull or reset it, and it trips by itself when its area is
    /// burning. All of an area's alarms ring and reset together; while they ring, the area's firelocks shut and its
    /// emergency beacons turn. An alarm with no power can't be worked and doesn't ring.
    /// </summary>
    [RequireComponent(typeof(PlacedTileObject))]
    [RequireComponent(typeof(BasicPowerConsumer))]
    [RequireComponent(typeof(ElectricDeviceAdjacencyConnector))]
    public sealed class FireAlarmController : InteractionTargetNetworkBehaviour, IToggleable, IUseTarget, IAmbientLoopState, IAmbientLoopArea
    {
        /// <summary>Atmos ticks between fire checks (1 s).</summary>
        private const int PollTicks = 5;

        /// <summary>Fire checks between rebuilds of the list of tiles watched, so a repainted area is picked up.</summary>
        private const int ChecksPerTileList = 15;

        /// <summary>Seconds a reset alarm ignores a fire that's still burning, or it couldn't be silenced at all.</summary>
        private const float ResetGraceSeconds = 10f;

        private const float FlashSeconds = 0.3f;

        private static readonly Color IdleEmission = new(0.5f, 0.05f, 0.03f, 1f);
        private static readonly Color RingingEmission = new(4f, 0.35f, 0.2f, 1f);

        [SerializeField]
        private BasicPowerConsumer _powerConsumer;

        [SerializeField]
        private Renderer[] _emissiveRenderers;

        private readonly SyncVar<bool> _ringing = new();

        private readonly List<TileCoord> _areaTiles = new();

        private PlacedTileObject _tileObject;
        private EmissiveMaterialSlots _emissiveSlots;
        private SleepingUpdate _flashing;
        private int _ticks;
        private int _checks;
        private float _quietUntil;

        /// <summary>
        /// Set off and powered. Without power it falls silent, or nobody could reset it and its firelocks would stay shut;
        /// it rings again when the power comes back.
        /// </summary>
        public bool IsRinging => _ringing.Value && IsPowered();

        /// <summary>It has power, so its silence means no fire.</summary>
        public bool IsReporting => IsPowered();

        public bool IsLoopRunning => IsRinging;

        public bool GetState() => _ringing.Value;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            return new IInteraction[]
            {
                new ToggleInteraction
                {
                    OnName = "Reset fire alarm",
                    OffName = "Pull fire alarm",
                    CanInteractCallback = _ => IsPowered(),
                    NarrationKey = _ringing.Value ? ActionMessageKeys.ResetFireAlarm : ActionMessageKeys.PullFireAlarm,
                },
            };
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            TryGetComponent(out _tileObject);
            _ringing.OnChange += (_, _, _) => WakeLamp();
            if (_powerConsumer != null)
                _powerConsumer.OnPowerStatusUpdated += (_, _) => WakeLamp();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            WakeLamp();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            SceneRegistry<FireAlarmController>.Register(this);
            uint id = (uint)ObjectId;
            _ticks = (int)(id % PollTicks);
            _checks = (int)(id % ChecksPerTileList);
            AtmosSubSystem.Channel.Subscribe(ServerTick);
        }

        public override void OnStopServer()
        {
            AtmosSubSystem.Channel.Unsubscribe(ServerTick);
            SceneRegistry<FireAlarmController>.Unregister(this);
            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            AtmosSubSystem.Channel.Unsubscribe(ServerTick);
            SceneRegistry<FireAlarmController>.Unregister(this);
            base.OnDestroyed();
        }

        /// <summary>Server: pulls the alarm, or resets it if it's ringing. The whole area's alarms follow.</summary>
        public void Toggle()
        {
            if (IsServerInitialized && IsPowered())
                ServerSetAreaRinging(!_ringing.Value);
        }

        /// <summary>Server: rings or silences every alarm in this one's area.</summary>
        public void ServerSetAreaRinging(bool ringing)
        {
            if (!IsServerInitialized)
                return;

            ServerSet(ringing);
            if (!ServerTryGetArea(out AreaId area))
                return;

            IReadOnlyList<FireAlarmController> alarms = SceneRegistry<FireAlarmController>.All;
            for (int i = 0; i < alarms.Count; i++)
            {
                if (alarms[i].ServerTryGetArea(out AreaId other) && other == area)
                    alarms[i].ServerSet(ringing);
            }
        }

        /// <summary>The area this alarm watches.</summary>
        public bool ServerTryGetArea(out AreaId area)
        {
            area = default;
            if (_tileObject == null || !SubSystems.TryGet(out AreaSubSystem areas) || !areas.TryGetAreaForDevice(_tileObject, out AreaRecord record))
                return false;

            area = record.Id;
            return true;
        }

        public bool TryGetLoopArea(out AreaId areaId)
        {
            areaId = default;
            return _tileObject != null && SubSystems.TryGet(out AreaSubSystem areas) && areas.TryResolveAreaIdForDevice(_tileObject, out areaId);
        }

        /// <summary>Whether the air in a tile is on fire or as hot as one. Pure, for tests.</summary>
        public static bool IsFire(float burnIntensity, float kelvin) =>
            burnIntensity > 0f || kelvin > AirAlarmConstants.HighTemperatureKelvin;

        private void WakeLamp()
        {
            if (!IsClientInitialized)
                return;

            if (_flashing == null)
                _flashing = SleepingUpdate.On(gameObject, ShowLamp);

            _flashing.Wake();
        }

        /// <summary>The lamp behind the glass: only a ringing alarm's changes from one frame to the next.</summary>
        private bool ShowLamp()
        {
            if (!IsClientInitialized)
                return false;

            _emissiveSlots ??= new EmissiveMaterialSlots();
            if (_emissiveSlots.Count == 0)
                _emissiveSlots.Cache(_emissiveRenderers, AirAlarmController.GlowsWhenPowered);

            Color emission = !IsPowered() ? Color.black
                : _ringing.Value && Mathf.Repeat(Time.time, FlashSeconds * 2f) < FlashSeconds ? RingingEmission
                : IdleEmission;
            _emissiveSlots.ApplyEmissionOverride(IsPowered() ? 1f : 0f, emission);
            return IsRinging;
        }

        private void ServerSet(bool ringing)
        {
            if (_ringing.Value && !ringing)
                _quietUntil = Time.time + ResetGraceSeconds;

            _ringing.Value = ringing;
        }

        private void ServerTick()
        {
            if (!IsServerInitialized || ++_ticks < PollTicks)
                return;

            _ticks = 0;
            if (_areaTiles.Count == 0 || ++_checks >= ChecksPerTileList)
            {
                _checks = 0;
                ListAreaTiles();
            }

            if (!_ringing.Value && Time.time >= _quietUntil && IsPowered() && AreaBurns())
                ServerSetAreaRinging(true);
        }

        private bool AreaBurns()
        {
            if (!SubSystems.TryGet(out AtmosSubSystem atmos) || atmos.Simulation == null)
                return false;

            AtmosSimulation air = atmos.Simulation;
            foreach (TileCoord tile in _areaTiles)
            {
                // The air first: what stands on a tile is slow to look up, and only matters where something burns.
                if (air.TryGetCellIndex(tile, out int cell)
                    && IsFire(air.BurnIntensity[cell], air.GetCellPressure(cell) > 1f ? air.CellMeta[cell].Temperature : 0f)
                    && air.TryGetCellDebugInfo(tile, out AtmosCellDebugInfo info) && AirHazard.HasRoomAir(info.Occupancy))
                    return true;
            }

            return false;
        }

        private void ListAreaTiles()
        {
            _areaTiles.Clear();
            if (!ServerTryGetArea(out AreaId area))
                return;

            // Its own grid's tiles: a room never reaches over to another.
            TileMap map = TileMaps.MapWithId(TileMaps.TileOf(transform).MapId);
            if (map == null)
                return;

            foreach (TileChunk chunk in map.GetAllChunks())
            {
                if (!chunk.HasAnyAreaIds())
                    continue;

                for (int y = 0; y < TileChunk.ChunkSize; y++)
                {
                    for (int x = 0; x < TileChunk.ChunkSize; x++)
                    {
                        if (chunk.GetAreaId(x, y) == area.Value)
                            _areaTiles.Add(TileCoord.At(chunk.GetWorldPosition(x, y), map.MapId));
                    }
                }
            }
        }

        private bool IsPowered() => PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow);
    }
}
