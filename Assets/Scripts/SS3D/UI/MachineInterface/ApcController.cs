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
using System.Collections.Generic;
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

        private bool _multipleApcsInArea;

        private BreakableDevice _breakable;

        private PowerCellItem _cell;

        private MachineWiring _wiring;

        private ApcCover _cover;

        // Set once the APC is going away: a late container event must not refresh a room this APC no longer feeds.
        private bool _tornDown;

        public override string InterfaceId => MachineInterfaceIds.Apc;

        protected override byte ReadIdControlId => MachineInterfaceControlIds.Apc.ReadId;

        /// <summary>The room's main switch: off, it feeds nothing and its cell stops charging (/tg/ <c>operating</c>).</summary>
        public bool MainBreakerOn => _mainBreaker.Value;

        /// <summary>Whether the cell may charge from the grid (/tg/ <c>chargemode</c>).</summary>
        public bool ChargeModeOn => _chargeMode.Value;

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
            return IsBroken ? System.Array.Empty<IInteraction>() : base.CreateTargetInteractions(interactionEvent);
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            _breakers.OnChange += OnBreakersChanged;
            _shed.OnChange += OnShedChanged;
            _mainBreaker.OnChange += OnMainBreakerChanged;
            if (_cellSlot != null)
            {
                _cellSlot.OnContentsChanged += HandleCellSlotChanged;
            }

            if (TryGetComponent(out _breakable))
            {
                _breakable.OnBrokenChanged += HandleBrokenChanged;
            }
        }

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

            return Cell != null ? Cell.AddPowerKw(Mathf.Min(requestedKw, MaxChargeRateKw), tickSeconds) : 0f;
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

        private static ApcPowerState DerivePowerState(CircuitStats stats) =>
            ApcStatusDeriver.DerivePowerState(stats);

        private static ApcBatteryState DeriveBatteryState(CircuitStats stats) =>
            ApcStatusDeriver.DeriveBatteryState(stats);

        private static void ApplyDiagnostics(
            ref ApcInterfaceSnapshot snapshot,
            CircuitStats stats,
            ApcPowerState powerState,
            ApcBatteryState batteryState,
            ApcControlFlags cut,
            bool shorted)
        {
            List<ApcDiagnosticSnapshot> diagnostics = new();

            if (batteryState == ApcBatteryState.Missing)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "X",
                    Text = "No power cell installed.",
                    Tone = (byte)StatusTone.Danger,
                });
            }

            if (shorted)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "X",
                    Text = "Power wiring shorted: nothing is fed.",
                    Tone = (byte)StatusTone.Danger,
                });
            }

            if (!snapshot.MainBreakerOn)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "!",
                    Text = "Main breaker off.",
                    Tone = (byte)StatusTone.Warning,
                });
            }
            else if (!snapshot.ChargeModeOn)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = ">",
                    Text = "Cell charging switched off.",
                    Tone = (byte)StatusTone.Info,
                });
            }

            if (cut != ApcControlFlags.None)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "!",
                    Text = DescribeCut(cut, snapshot.BatteryCharge),
                    Tone = (byte)StatusTone.Warning,
                });
            }

            if (stats.GridAvailableKw <= 0f && stats.TotalDemandKw > 0f)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "X",
                    Text = "No external power detected.",
                    Tone = (byte)StatusTone.Danger,
                });
            }
            else if (stats.TotalDemandKw > 0f && !stats.GridMeetsLoad)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "!",
                    Text = "Grid supply below connected load.",
                    Tone = (byte)StatusTone.Warning,
                });
            }
            else if (stats.TotalDemandKw > 0f || stats.GridAvailableKw > 0f)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = ">",
                    Text = "External power available.",
                    Tone = (byte)StatusTone.Success,
                });
            }

            if (batteryState == ApcBatteryState.Critical)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "!",
                    Text = "Cell charge critical.",
                    Tone = (byte)StatusTone.Danger,
                });
            }
            else if (batteryState == ApcBatteryState.Discharging)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = ">",
                    Text = "Cell compensating deficit.",
                    Tone = (byte)StatusTone.Warning,
                });
            }

            if (powerState == ApcPowerState.Critical)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = ">",
                    Text = "Consider shedding non-critical channels.",
                    Tone = (byte)StatusTone.Info,
                });
            }

            if (snapshot.MultipleApcsInArea)
            {
                diagnostics.Add(new ApcDiagnosticSnapshot
                {
                    Glyph = "!",
                    Text = "Multiple APCs share this flood-filled region.",
                    Tone = (byte)StatusTone.Warning,
                });
            }

            snapshot.DiagnosticCount = Mathf.Min(diagnostics.Count, ApcInterfaceSnapshot.MaxDiagnostics);
            for (int i = 0; i < snapshot.DiagnosticCount; i++)
            {
                SetDiagnostic(ref snapshot, i, diagnostics[i]);
            }
        }

        private static string DescribeCut(ApcControlFlags cut, float charge)
        {
            if (charge <= 0f)
            {
                return "Cell empty: everything cut.";
            }

            bool lights = (cut & ApcControlFlags.Lighting) != 0;
            if ((cut & ApcControlFlags.Equipment) != 0)
            {
                return lights ? "Cell low: lights and equipment cut." : "Cell low: equipment cut.";
            }

            return lights ? "Cell low: lights cut." : "Cell low: air cut.";
        }

        private static void SetDiagnostic(ref ApcInterfaceSnapshot snapshot, int index, ApcDiagnosticSnapshot diagnostic)
        {
            switch (index)
            {
                case 0:
                {
                    snapshot.Diagnostic0 = diagnostic;
                    break;
                }

                case 1:
                {
                    snapshot.Diagnostic1 = diagnostic;
                    break;
                }

                case 2:
                {
                    snapshot.Diagnostic2 = diagnostic;
                    break;
                }

                case 3:
                {
                    snapshot.Diagnostic3 = diagnostic;
                    break;
                }

                case 4:
                {
                    snapshot.Diagnostic4 = diagnostic;
                    break;
                }

                case 5:
                {
                    snapshot.Diagnostic5 = diagnostic;
                    break;
                }
            }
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

            ApcPowerState powerState = DerivePowerState(stats);
            ApcBatteryState batteryState = DeriveBatteryState(stats);
            if (batteryState == ApcBatteryState.Charging && (IsShorted || !MainBreakerOn || !ChargeModeOn))
            {
                batteryState = ApcBatteryState.NotCharging;
            }

            string areaName = MachineAreaLabel.GetAreaNameOrNull(this);
            ApcInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                Title = ComposeTitle(areaName),
                AreaName = areaName ?? string.Empty,
                Breakers = _breakers.Value,
                Powered = Channels,
                MainBreakerOn = MainBreakerOn,
                ChargeModeOn = ChargeModeOn,
                PowerState = (byte)powerState,
                GridInputKw = stats.TotalSupplyKw,
                LoadOutputKw = stats.TotalDemandKw,
                BatteryCharge = stats.ApcBatteryCharge,
                BatteryState = (byte)batteryState,
                LightingLoadKw = stats.LightingLoadKw,
                EquipmentLoadKw = stats.EquipmentLoadKw,
                EnvironmentLoadKw = stats.EnvironmentLoadKw,
                MultipleApcsInArea = _multipleApcsInArea,
                AccessGranted = AccessGranted,
                AccessScanning = AccessScanning,
                AccessDenied = AccessDenied,
            };

            // Switched on but not fed, with the main breaker closed and the wiring whole: that is what a low cell has cut.
            ApcControlFlags cut = MainBreakerOn && CellPresent && !IsBroken && !IsShorted
                ? _breakers.Value.Enabled & ~Channels
                : ApcControlFlags.None;
            ApplyDiagnostics(ref snapshot, stats, powerState, batteryState, cut, IsShorted);
            return snapshot;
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
