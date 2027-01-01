using System;
using FishNet;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Audio;
using SS3D.Core;
using SS3D.Systems.Area;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.StructuralDamage;
using UnityEngine;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// Area Power Controller with machine interface, circuit channel gating, and a slot for its power cell. The APC holds no
    /// charge of its own: it delegates to the <see cref="PowerCellItem"/> in <see cref="CellSlot"/>, and with no cell it powers
    /// nothing (/tg/ <c>update_area_power_usage</c>; electricity.md §4).
    /// </summary>
    [RequireComponent(typeof(ElectricDeviceAdjacencyConnector))]
    [RequireComponent(typeof(AuthLogDeviceBehaviour))]
    public sealed class ApcController : AccessGatedMachineInterfaceBehaviour, IApcChannelSource, IApcLoadShedder, IPowerStorage, IAreaApcOrigin, IAmbientLoopState,
        IWiredApc, IApcWirePanel, IMaintenancePanelBlocker
    {
        private const float ChargePerSecond = 0.01f;

        // /tg/ start_charge: a placed APC's cell starts at 90%.
        private const float StartingCharge = 0.9f;

        [SerializeField]
        [Tooltip("Title prefix; the panel shows \"APC · {ROOM NAME}\" once the APC has a room.")]
        private string _title = "APC";

        [SerializeField]
        [Tooltip("The 1x1 slot behind the cover that holds the power cell.")]
        private AttachedContainer _cellSlot;

        [SerializeField]
        [Tooltip("The power cell prefab the APC is packed with when it spawns with an empty slot (a placed APC always has one).")]
        private GameObject _startingCell;

        private readonly SyncVar<ApcBreakers> _breakers = new(ApcBreakers.AllAuto);

        // Cut for a low cell (ApcLoadShedding); the switches above keep what the player set.
        private readonly SyncVar<ApcControlFlags> _shed = new(ApcControlFlags.None);

        private readonly SyncVar<bool> _mainBreaker = new(true);

        private readonly SyncVar<bool> _chargeMode = new(true);

        // For the screen on the wall, on every peer: only the server knows what the grid gives. Missing while the panel is dead.
        private readonly SyncVar<ApcBatteryState> _cellState = new(ApcBatteryState.NotCharging);

        // IsShorted, for the lights on the wall.
        private readonly SyncVar<bool> _shorted = new();

        private bool _cellTookCharge;

        private bool _multipleApcsInArea;

        private BreakableDevice _breakable;

        private PowerCellItem _cell;

        private MachineWiring _wiring;

        private ApcCover _cover;

        // Set once the APC is going away: a late container event must not refresh a room this APC no longer feeds.
        private bool _tornDown;

        public override string InterfaceId => MachineInterfaceIds.Apc;

        protected override byte ReadIdControlId => MachineInterfaceControlIds.Apc.ReadId;

        protected override bool LockingNeedsAccess => true;

        /// <summary>The room's main switch: off, it feeds nothing and its cell stops charging (/tg/ <c>operating</c>).</summary>
        public bool MainBreakerOn => _mainBreaker.Value;

        /// <summary>Whether the cell may charge from the grid (/tg/ <c>chargemode</c>).</summary>
        public bool ChargeModeOn => _chargeMode.Value;

        /// <summary>Every peer: something the screen and lights on the wall show has changed. They read synced values only.</summary>
        public event Action OnPanelChanged;

        /// <summary>
        /// What the cell was doing at the last tick: full, filling, neither (<see cref="ApcBatteryState.NotCharging"/>), or
        /// <see cref="ApcBatteryState.Missing"/> when the panel is dead: broken, no cell, or a flat one with no grid.
        /// </summary>
        public ApcBatteryState CellState => _cellState.Value;

        /// <summary>The panel on the wall is alive, read on every peer: <see cref="ScreenPowered"/> needs the server's grid.</summary>
        public bool PanelLit => CellState != ApcBatteryState.Missing;

        /// <summary>Its channels can be fed: the main breaker is closed and the wiring is whole. Read on every peer.</summary>
        public bool FeedsChannels => MainBreakerOn && !_shorted.Value;

        /// <summary>Switched off, or cut by a low cell. Unlike <see cref="Channels"/> it doesn't look at the cell, which a client may not have yet.</summary>
        public bool IsCut(ApcControlFlags channel) => (_breakers.Value.Feeding(_shed.Value) & channel) == 0;

        /// <summary>What the APC feeds now. Nothing when broken, shorted, without a cell or with the main breaker off.</summary>
        public ApcControlFlags Channels => IsBroken || IsShorted || !CellPresent || !MainBreakerOn
            ? ApcControlFlags.None
            : _breakers.Value.Feeding(_shed.Value);

        public ApcChannelSetting SettingOf(ApcControlFlags channel) => _breakers.Value.SettingOf(channel);

        public void ServerSetChannel(ApcControlFlags channel, ApcChannelSetting setting) =>
            _breakers.Value = _breakers.Value.With(channel, setting);

        bool IWiredApc.IsSwitchedOn(ApcControlFlags channel) => SettingOf(channel) != ApcChannelSetting.Off;

        bool IWiredApc.FeedsLights => (Channels & ApcControlFlags.Lighting) != 0;

        void IWiredApc.ServerSwitchChannel(ApcControlFlags channel, bool on) =>
            ServerSetChannel(channel, on ? ApcChannelSetting.Auto : ApcChannelSetting.Off);

        void IWiredApc.ServerOnWiringChanged()
        {
            if (!ReaderWorks)
            {
                ServerLockControls();
            }

            ServerNoteHeldLock();
            _shorted.Value = IsShorted;
            RefreshAfterChannelsChange();
        }

        public void ServerShedForCellCharge()
        {
            PowerCellItem cell = Cell;
            bool hasCell = cell != null && cell.MaxCapacityKwh > 0f;
            float charge = hasCell ? cell.StoredEnergyKwh / cell.MaxCapacityKwh : 0f;
            if (charge <= 0f && _breakers.Value.Forced != ApcControlFlags.None)
            {
                _breakers.Value = _breakers.Value.WithForcedOff();
            }

            ApcControlFlags shed = hasCell ? ApcLoadShedding.Shed(charge, _shed.Value) : ApcControlFlags.None;
            if (_shed.Value != shed)
            {
                _shed.Value = shed;
            }

            // Once a tick, after the last one's refill (ApcCellRefill): a cell that took charge then is filling.
            ServerNoteCellState();
            _cellTookCharge = false;
        }

        private void ServerNoteCellState()
        {
            // The grid only matters to a flat cell, and asking for it adds up the room's machines.
            bool lit = StoredEnergyKwh > 0f ? !IsBroken : ScreenPowered;
            float charge = MaxCapacityKwh > 0f ? StoredEnergyKwh / MaxCapacityKwh : 0f;
            ApcBatteryState state = ApcStatusDeriver.DeriveCellState(lit, charge, MainBreakerOn && ChargeModeOn && !IsShorted, _cellTookCharge);
            if (_cellState.Value != state)
            {
                _cellState.Value = state;
            }
        }

        public override bool ScreenPowered
        {
            get
            {
                CircuitStats stats = default;
                if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
                {
                    electricitySystem.TryGetApcCircuitStats(this, this, out stats);
                }

                return ApcStatusDeriver.PanelPowered(IsBroken, CellPresent, StoredEnergyKwh, stats.GridAvailableKw);
            }
        }

        /// <summary>A power wire is cut or was pulsed: it feeds nothing and its cell stops charging (/tg/ <c>shorted</c>).</summary>
        public bool IsShorted => Wiring != null && !Wiring.HasWirePower;

        /// <summary>The wires behind it carry current while its panel would light up.</summary>
        bool IWiredMachine.WiringPowered => ScreenPowered;

        bool IApcWirePanel.WirePanelOpen => Wiring != null && Wiring.Panel != null && Wiring.Panel.IsOpen;

        // The cover and the wire panel are never open together (electricity.md §4, /tg/ apc_tool_act.dm).
        bool IMaintenancePanelBlocker.BlocksPanel => Cover != null && Cover.IsOpen;

        protected override bool ReaderWorks => Wiring == null || Wiring.IdScanEnabled;

        protected override bool LockHeldOpen => Wiring != null && Wiring.LockHeldOpen;

        protected override void ServerReleaseHeldLock() => Wiring.ServerEndUnlock();

        // Looked up on first use: the map spawns placed machines before their Awake has run.
        private MachineWiring Wiring => _wiring != null ? _wiring : _wiring = GetComponent<MachineWiring>();

        private ApcCover Cover => _cover != null ? _cover : _cover = GetComponent<ApcCover>();

        public AttachedContainer CellSlot => _cellSlot;

        /// <summary>The cell in the slot, or null. Kept by the slot's change event; a cell that arrived unseen is found by a scan.</summary>
        public PowerCellItem Cell
        {
            get
            {
                if (_cell == null && _cellSlot != null && _cellSlot.ItemCount > 0)
                {
                    _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot);
                }

                return _cell;
            }
        }

        public bool CellPresent => Cell != null;

        /// <summary>Smashed by rounds, swings or a blast (<see cref="BreakableDevice"/>); it stays on the wall, dead.</summary>
        public bool IsBroken => Breakable != null && Breakable.IsBroken;

        // Looked up lazily as well as in OnAwake: EditMode instances never run Awake.
        private BreakableDevice Breakable => _breakable != null ? _breakable : _breakable = GetComponent<BreakableDevice>();

        public PlacedTileObject TileObject => this ? GetComponent<PlacedTileObject>() : null;

        public TileCoord OriginTile
        {
            get
            {
                PlacedTileObject tileObject = TileObject;
                Vector2Int origin = tileObject != null ? tileObject.WorldOrigin : Vector2Int.zero;
                int mapId = tileObject != null ? tileObject.MapId : 0;
                return new TileCoord(mapId, origin);
            }
        }

        public Direction FacingDirection => TileObject != null ? TileObject.Direction : Direction.North;

        public string DisplayName => _title;

        // The cell's numbers, zero with no cell: a facade, so the circuit and the panel read an APC as they always did.
        public float StoredEnergyKwh => Cell != null ? Cell.StoredEnergyKwh : 0f;

        public float MaxCapacityKwh => Cell != null ? Cell.MaxCapacityKwh : 0f;

        public float RemainingCapacityKwh => Cell != null ? Cell.RemainingCapacityKwh : 0f;

        public float MaxDischargeRateKw => Cell != null ? Cell.MaxDischargeRateKw : 0f;

        // /tg/ CHARGELEVEL: an APC fills its cell by at most 1% of capacity a second, whatever the cell could take.
        public float MaxChargeRateKw => Cell != null ? Mathf.Min(Cell.MaxChargeRateKw, Cell.MaxCapacityKwh * ChargePerSecond * 3600f) : 0f;

        public bool IsOn => true;

        /// <summary>The ambient hum: an unbroken APC with a cell that holds charge. Read on every peer, so it reads the percent.</summary>
        public bool IsLoopRunning => !IsBroken && Cell != null && Cell.Percent > 0;

        public float MaxDeliverableKw(float tickSeconds) => IsBroken || Cell == null ? 0f : Cell.MaxDeliverableKw(tickSeconds);

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            // Nothing to open on a dead panel.
            return IsBroken
                ? System.Array.Empty<IInteraction>()
                : new IInteraction[]
                {
                    new OpenMachineInterfaceInteraction(),
                    new SwipeApcLockInteraction(this, withCard: true),
                    new SwipeApcLockInteraction(this, withCard: false),
                };
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _breakers.OnChange += OnBreakersChanged;
            _shed.OnChange += OnShedChanged;
            _mainBreaker.OnChange += OnMainBreakerChanged;
            _cellState.OnChange += (_, _, _) => OnPanelChanged?.Invoke();
            _shorted.OnChange += (_, _, _) => OnPanelChanged?.Invoke();
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged += HandleCellSlotChanged;
            }

            if (TryGetComponent(out _breakable))
            {
                _breakable.OnBrokenChanged += HandleBrokenChanged;
            }
        }

        protected override void OnLockChanged() => OnPanelChanged?.Invoke();

        public void SetMultipleApcsInArea(bool value)
        {
            _multipleApcsInArea = value;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();

            // Packed before it registers, so a placed APC never reads as cell-less for a tick and writes its room Inactive.
            PackStartingCell();

            ElectricitySubSystem electricitySystem = SubSystems.Get<ElectricitySubSystem>();
            if (electricitySystem.IsReady)
            {
                RegisterWithElectricity(electricitySystem);
            }
            else
            {
                electricitySystem.WhenReady += OnElectricitySystemSetup;
            }

            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                if (areaSubSystem.IsReady)
                {
                    areaSubSystem.RegisterApc(this);
                }
                else
                {
                    areaSubSystem.WhenReady += OnAreaSystemSetup;
                }
            }
        }

        public float AddPowerKw(float requestedKw, float tickSeconds)
        {
            if (IsBroken || IsShorted || !MainBreakerOn || !ChargeModeOn)
                return 0f;

            float takenKw = Cell != null ? Cell.AddPowerKw(Mathf.Min(requestedKw, MaxChargeRateKw), tickSeconds) : 0f;
            _cellTookCharge |= takenKw > 0f;
            return takenKw;
        }

        public float RemovePowerKw(float requestedKw, float tickSeconds)
        {
            if (IsBroken)
                return 0f;

            return Cell != null ? Cell.RemovePowerKw(requestedKw, tickSeconds) : 0f;
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            TargetOpenInterface(conn, BuildSnapshot());
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot());
        }

        protected override bool ApplyControl(byte controlId, bool value)
        {
            if (!CanOperate)
            {
                return false;
            }

            switch (controlId)
            {
                case MachineInterfaceControlIds.Apc.MainBreaker:
                {
                    _mainBreaker.Value = value;
                    break;
                }

                case MachineInterfaceControlIds.Apc.ChargeMode:
                {
                    _chargeMode.Value = value;
                    break;
                }

                default:
                {
                    return false;
                }
            }

            ConfirmControl();
            return true;
        }

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            ApcControlFlags channel = ChannelFor(controlId);
            if (channel == ApcControlFlags.None)
            {
                return base.ApplyActionControl(controlId, value);
            }

            if (!CanOperate || value < (int)ApcChannelSetting.Off || value > (int)ApcChannelSetting.Auto)
            {
                return false;
            }

            // The switch is dead while its wire is cut; the refresh puts it back.
            if (Wiring != null && Wiring.IsJobCut(WireFor(channel)))
            {
                RefreshAllViewers();
                return false;
            }

            ServerSetChannel(channel, (ApcChannelSetting)value);
            ConfirmControl();
            return true;
        }

        private bool CanOperate => AccessGranted && !IsBroken && CellPresent;

        private static ApcControlFlags ChannelFor(byte controlId) => controlId switch
        {
            MachineInterfaceControlIds.Apc.Lighting => ApcControlFlags.Lighting,
            MachineInterfaceControlIds.Apc.Environment => ApcControlFlags.Environment,
            MachineInterfaceControlIds.Apc.Equipment => ApcControlFlags.Equipment,
            _ => ApcControlFlags.None,
        };

        private static WireJob WireFor(ApcControlFlags channel) => channel switch
        {
            ApcControlFlags.Lighting => WireJob.Lighting,
            ApcControlFlags.Environment => WireJob.Environment,
            _ => WireJob.Equipment,
        };

        private void ConfirmControl()
        {
            ConsoleAudio.ServerPlay(ConsoleAudio.Click, transform.position);
            RefreshAllViewers();
        }

        // Unregister here, not in OnDestroyed: FishNet clears IsServer during despawn, before Unity's
        // OnDestroy, so an IsServer-gated unregister there never ran and a deleted APC kept powering
        // its room (and blocked a replacement APC with "A room can have only one APC").
        public override void OnStopServer()
        {
            _tornDown = true;

            // An APC that leaves its wall takes its cell (/tg/ APC Destroy: QDEL_NULL(cell)). Despawned here, with the APC
            // still spawned, so the cell leaves the network cleanly instead of as a destroyed child.
            if (InstanceFinder.IsServerStarted)
            {
                ItemLifecycle.ServerDeleteContents(gameObject);
            }

            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                areaSubSystem.WhenReady -= OnAreaSystemSetup;
                areaSubSystem.UnregisterApc(this);
            }

            if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
            {
                electricitySystem.WhenReady -= OnElectricitySystemSetup;
                electricitySystem.RemoveElectricalElement(this);
            }

            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged -= HandleCellSlotChanged;
            }

            if (_breakable != null)
                _breakable.OnBrokenChanged -= HandleBrokenChanged;

            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
                areaSubSystem.WhenReady -= OnAreaSystemSetup;

            if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
                electricitySystem.WhenReady -= OnElectricitySystemSetup;

            base.OnDestroyed();
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, ApcInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, ApcInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private ApcInterfaceSnapshot BuildSnapshot()
        {
            CircuitStats stats = default;
            if (SubSystems.TryGet(out ElectricitySubSystem electricitySubSystem))
            {
                electricitySubSystem.TryGetApcCircuitStats(this, this, out stats);
            }

            string areaName = MachineAreaLabel.GetAreaNameOrNull(this);
            return new ApcInterfaceSnapshot
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                Title = ComposeTitle(areaName),
                AreaName = areaName ?? string.Empty,
                Breakers = _breakers.Value,
                Powered = Channels,
                Shed = _shed.Value,
                Shorted = IsShorted,
                MainBreakerOn = MainBreakerOn,
                ChargeModeOn = ChargeModeOn,
                PowerState = (byte)ApcStatusDeriver.DerivePowerState(stats),
                GridInputKw = stats.TotalSupplyKw,
                GridAvailableKw = stats.GridAvailableKw,
                LoadOutputKw = stats.TotalDemandKw,
                BatteryCharge = stats.ApcBatteryCharge,
                BatteryState = (byte)ApcStatusDeriver.DeriveBatteryState(stats, CellState),
                LightingLoadKw = stats.LightingLoadKw,
                EquipmentLoadKw = stats.EquipmentLoadKw,
                EnvironmentLoadKw = stats.EnvironmentLoadKw,
                MultipleApcsInArea = _multipleApcsInArea,
                AccessGranted = AccessGranted,
                AccessScanning = AccessScanning,
                AccessDenied = AccessDenied,
            };
        }

        private string ComposeTitle(string areaName) =>
            string.IsNullOrEmpty(areaName) ? _title : $"{_title} · {areaName.ToUpperInvariant()}";

        private void OnAreaSystemSetup()
        {
            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                areaSubSystem.WhenReady -= OnAreaSystemSetup;
                areaSubSystem.RegisterApc(this);
            }
        }

        private void OnElectricitySystemSetup()
        {
            if (SubSystems.TryGet(out ElectricitySubSystem electricitySystem))
            {
                electricitySystem.WhenReady -= OnElectricitySystemSetup;
                RegisterWithElectricity(electricitySystem);
            }
        }

        private void RegisterWithElectricity(ElectricitySubSystem electricitySystem)
        {
            electricitySystem.AddElectricalElement(this);
        }

        private void HandleBrokenChanged(bool broken)
        {
            if (IsServerInitialized)
            {
                // The smash knocks the cover off, and the two are never open together.
                if (broken && Wiring != null && Wiring.Panel != null)
                {
                    Wiring.Panel.ServerSetOpen(false);
                }

                RefreshAfterChannelsChange();
            }
        }

        private void OnBreakersChanged(ApcBreakers oldValue, ApcBreakers newValue, bool asServer) => RefreshOnServer(asServer);

        private void OnShedChanged(ApcControlFlags oldValue, ApcControlFlags newValue, bool asServer) => RefreshOnServer(asServer);

        private void OnMainBreakerChanged(bool oldValue, bool newValue, bool asServer) => RefreshOnServer(asServer);

        private void RefreshOnServer(bool asServer)
        {
            OnPanelChanged?.Invoke();
            if (asServer)
            {
                RefreshAfterChannelsChange();
            }
        }

        /// <summary>Server: spawns the starting cell into an empty slot (a placed APC is never authored cell-less).</summary>
        private void PackStartingCell()
        {
            if (_cellSlot == null || !_cellSlot.Empty || _startingCell == null || !SubSystems.TryGet(out ItemSubSystem items))
            {
                return;
            }

            items.SpawnItemInContainer(_startingCell, _cellSlot);
            _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot);
            if (_cell != null)
            {
                _cell.ServerSetStoredEnergyKwh(_cell.MaxCapacityKwh * StartingCharge);
            }
        }

        private void HandleCellSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            _cell = SingleSlotOps.ItemIn<PowerCellItem>(_cellSlot, type == ContainerChangeType.Remove ? oldItem : null);

            // A swap re-lights or darkens the room: the server recomputes it, clients only keep the cell for the hum and examine.
            if (_tornDown || !IsServerInitialized)
            {
                return;
            }

            RefreshAfterChannelsChange();
        }

        private void RefreshAfterChannelsChange()
        {
            ServerNoteCellState();
            PowerStateVersion.Bump();
            if (SubSystems.TryGet(out AreaSubSystem areaSubSystem))
            {
                areaSubSystem.RefreshAreaLightingStates();
            }

            RefreshAllViewers();
            // Server recomputes fixture visuals and SyncVars them to clients.
            LightPower.RefreshAllFixtures();
        }
    }
}
