using System.Collections;
using System.Collections.Generic;
using Coimbra.Services.Events;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.AssetDatabases;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Area;
using SS3D.Systems.Cargo.Loan;
using SS3D.Systems.Cargo.Mail;
using SS3D.Systems.Comms;
using SS3D.Systems.Electricity;
using SS3D.Systems.Evacuation;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Persistence;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;
using SS3D.Systems.Shuttles;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor.TileGroups;
using UnityEngine;

namespace SS3D.Systems.Cargo.Shuttle
{
    /// <summary>
    /// The cargo shuttle (cargo.md §2 and §7, /tg/ <c>docking_port/mobile/supply</c>). The ordering consoles call it and send it
    /// away. As it leaves CentCom it buys what is in the cart, and when it is back there everything loose aboard is sold. It is
    /// built at the first call and is the same hull all round, whatever happens to it.
    /// </summary>
    public sealed class CargoShuttleSubSystem : NetworkSubSystem
    {
        /// <summary>The official template (<see cref="TileGroupStore"/>) it is built from.</summary>
        public const string Template = TileGroupStore.CargoShuttle;

        /// <summary>What CentCom says until the first sale.</summary>
        public const string FirstMessage = "Remember to stamp and send back the supply manifests.";

        private const string ContrabandMessage = "Contraband found on Cargo Shuttle. This has been returned via drop pod.";
        private const string RoomName = "Cargo Shuttle";

        [SerializeField] private ShuttleGrid _shuttlePrefab;

        [SerializeField]
        [Tooltip("The crate orders come in.")]
        private ObjectAssetReference _crate;

        [SerializeField]
        [Tooltip("What Central buys off the shuttle.")]
        private ExportCatalog _exports;

        private readonly CargoShuttleClock _clock = new();
        private readonly CentComPaperwork _paperwork = new();

        private EvacShuttle _shuttle;
        private CargoShuttleFreight _freight;
        private CargoShuttleLoader _loader;
        private TileMap _hull;
        private TileEdge _dock;
        private TileGroup _template;
        private Coroutine _building;
        private PersistenceSubSystem _persistence;
        private bool _returnedContraband;

        /// <summary>Server: grows with whatever a console shows of the shuttle.</summary>
        public int ServerRevision { get; private set; }

        public CargoShuttlePlace ServerPlace => _clock.Place;

        /// <summary>Server: whole seconds until it is at the other end; 0 while it stands.</summary>
        public int ServerSecondsToArrival => Mathf.CeilToInt(_clock.SecondsToArrival);

        /// <summary>Server: whole seconds the flight it is on takes.</summary>
        public int ServerTripSeconds => Mathf.CeilToInt(_clock.TripSeconds);

        /// <summary>Server: it is docked with its hatch unbolted.</summary>
        public bool ServerAtDock => _clock.Place is CargoShuttlePlace.Station or CargoShuttlePlace.LeavingStation && _shuttle is { AtDock: true };

        /// <summary>Server: what CentCom made of the last shipment.</summary>
        public string ServerMessage { get; private set; } = FirstMessage;

        /// <summary>Server: the orders it has on its way to the station, or brought there this time.</summary>
        public IReadOnlyList<CargoOrder> ServerBrings { get; private set; } = System.Array.Empty<CargoOrder>();

        /// <summary>Server: the mail it brings next, and how much of it was opened.</summary>
        public MailRoom ServerMail { get; } = new();

        /// <summary>Server: what CentCom asks to borrow the shuttle for.</summary>
        public ShuttleLoan ServerLoan { get; } = new(new System.Random());

        /// <summary>Server: the shuttle's grid, once it was called.</summary>
        public ShuttleGrid ServerGrid => _shuttle?.Grid;

        public override void OnStartServer()
        {
            base.OnStartServer();
            TimeManager.OnTick += ServerTick;
            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
            AddHandle(RoundTickUpdated.AddListener(HandleRoundTick));
            AddHandle(RoundOutcomeBuilt.AddListener((ref EventContext _, in RoundOutcomeBuilt e) => e.Outcome.CrewNote = ServerMail.Summary));
            SubSystems.WhenRegistered<PersistenceSubSystem>(this, WatchMapLoads);
        }

        public override void OnStopServer()
        {
            TimeManager.OnTick -= ServerTick;
            if (_persistence != null)
            {
                _persistence.OnBeforeRestore -= HandleBeforeRestore;
            }

            _persistence = null;
            ServerReset();
            base.OnStopServer();
        }

        /// <summary>Server: whether <paramref name="thing"/> is on the shuttle's deck, or in something that is.</summary>
        public bool ServerIsAboard(Component thing)
        {
            if (this.RefuseOnClient()) return false;
            return _shuttle != null && _shuttle.IsAboard(thing);
        }

        /// <summary>
        /// Server: calls the shuttle to the dock near <paramref name="console"/>, or sends it to CentCom when it is there. The
        /// caller has checked who asks.
        /// </summary>
        public CargoRefusal ServerSend(Vector3 console)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoShuttle;
            if (!_clock.IsStanding || (_clock.Place == CargoShuttlePlace.Station && !ServerAtDock))
            {
                return CargoRefusal.ShuttleOnItsWay;
            }

            if (_clock.Place == CargoShuttlePlace.Station)
            {
                _freight.Look();
                if (_freight.HasContraband)
                {
                    return CargoRefusal.UnsafeCargo;
                }
            }
            else
            {
                CargoRefusal refusal = _shuttle == null ? ServerBuild(console) : CargoRefusal.None;
                if (refusal != CargoRefusal.None)
                {
                    return refusal;
                }
            }

            _clock.Send();
            ServerRevision++;
            return CargoRefusal.None;
        }

        /// <summary>
        /// Server: lends the shuttle to CentCom, which pays at once and sends it to the dock near <paramref name="console"/> with
        /// what it was lent for. Nothing in the cart comes along (/tg/ <c>orderconsole.dm</c> <c>loan</c>).
        /// </summary>
        public CargoRefusal ServerLend(Vector3 console)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoShuttle;
            SupplyCatalog catalog = CargoLedger.Shared.Rules;
            if (!ServerLoan.IsOpen || catalog == null)
            {
                return CargoRefusal.NoLoan;
            }

            if (_clock.Place != CargoShuttlePlace.CentCom)
            {
                return CargoRefusal.ShuttleOnItsWay;
            }

            CargoRefusal refusal = _shuttle == null ? ServerBuild(console) : CargoRefusal.None;
            if (refusal != CargoRefusal.None)
            {
                return refusal;
            }

            ShuttleLoanOffer offer = ServerLoan.Offer;
            ServerLoan.Lend();
            _clock.Lend(ShuttleLoan.TripSeconds);
            _shuttle.ComeAbout();
            _loader.Add(ShuttleLoanCargo.Of(offer.Kind, _hull, _crate, catalog, _paperwork));
            if (offer.Bonus > 0)
            {
                CargoLedger.Shared.PostCentCom(RoundSeconds, "Shuttle lent to " + offer.Sender, offer.Bonus);
            }

            Log.Information(this, "Cargo shuttle lent to CentCom: {kind}", Logs.ServerOnly, offer.Kind);
            Announce("Cargo shuttle commandeered by CentCom. " + offer.Thanks, offer.Sender);
            ServerRevision++;
            return CargoRefusal.None;
        }

        /// <summary>Server, for a test or an admin: what it is doing takes no longer than <paramref name="seconds"/> more.</summary>
        public void ServerHurry(float seconds)
        {
            if (this.RefuseOnClient()) return;
            float skip = _clock.SecondsLeft - seconds;
            if (skip > 0f)
            {
                _clock.Tick(skip);
            }
        }

        private static int RoundSeconds => SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.CurrentTimerSeconds : 0;

        private static void Announce(string words, string sender)
        {
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.SendAnnouncement(words, sender: sender);
            }
        }

        private void ServerTick()
        {
            if (_shuttle is not { Built: true } || _shuttle.Grid == null || (SubSystems.TryGet(out RoundSubSystem rounds) && rounds.Holds.ClockHeld))
            {
                return;
            }

            float seconds = (float)TimeManager.TickDelta;
            if (_clock.Tick(seconds))
            {
                HandlePlaceReached();
                ServerRevision++;
            }

            ShuttleDriveState before = _shuttle.Drive.State;
            bool wasAtDock = ServerAtDock;
            Fly(seconds);
            SoundEngines(EvacEngineAudio.Due(before, _shuttle.Drive.State));
            _loader.ServerStep(CargoLedger.Shared.Rules);
            if (ServerAtDock)
            {
                _loader.ServerDeliver(CargoLedger.Shared, RoundSeconds);
                ServerRevision += wasAtDock ? 0 : 1;
            }
        }

        private void Fly(float seconds)
        {
            switch (_clock.Place)
            {
                case CargoShuttlePlace.ToStation:
                    _shuttle.FlyIn(_clock.SecondsLeft, seconds);
                    break;
                case CargoShuttlePlace.Station:
                case CargoShuttlePlace.LeavingStation:
                    _shuttle.Hold(seconds);
                    break;
                case CargoShuttlePlace.ToCentCom:
                    _shuttle.Leave(_clock.SecondsLeft, seconds);
                    break;
                default:
                    _shuttle.Drive.ServerSet(ShuttleDriveState.Off);
                    break;
            }
        }

        private void HandlePlaceReached()
        {
            switch (_clock.Place)
            {
                case CargoShuttlePlace.ToStation:
                    _shuttle.ComeAbout();
                    ServerBuy();
                    break;
                case CargoShuttlePlace.Station:
                    ServerLoan.Return();
                    break;
                case CargoShuttlePlace.ToCentCom:
                    // It was clear when it was sent, and its hatch stood open since. Whoever got on rides along.
                    ServerBrings = System.Array.Empty<CargoOrder>();
                    _shuttle.ShutHatch();
                    _freight.Look();
                    _returnedContraband = _freight.HasContraband;
                    _freight.ServerReturnContraband(SubSystems.Get<TileSubSystem>(), _dock, creaturesOnly: true);
                    break;
                case CargoShuttlePlace.CentCom:
                    ServerSell();
                    break;
            }

            KeepRoom();
        }

        private void ServerBuy()
        {
            if (this.RefuseOnClient()) return;
            CargoLedger ledger = CargoLedger.Shared;
            CargoDispatch dispatch = ledger.Ship(RoundSeconds, Mathf.CeilToInt(_clock.SecondsLeft), _loader.Room,
                ExportMarket.Shared.Materials);
            CargoCustomer.TellOf(dispatch);
            ServerBrings = dispatch.Shipped;
            _loader.Add(dispatch.Shipped, ledger.Rules);
            _loader.AddMail(ServerMail);
        }

        private void ServerSell()
        {
            if (this.RefuseOnClient()) return;
            _freight.Look();
            _returnedContraband |= _freight.HasContraband;
            _freight.ServerReturnContraband(SubSystems.Get<TileSubSystem>(), _dock, creaturesOnly: false);
            int now = RoundSeconds;
            ExportMarket.Shared.Sync(SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.RoundId : 0, now, _exports.Rows);
            List<string> lines = new();
            if (_returnedContraband)
            {
                lines.Add(ContrabandMessage);
            }

            _paperwork.ServerSettle(_freight.Goods, CargoLedger.Shared, now, lines);
            ExportSale.Sell(_freight.Goods, _exports, CargoLedger.Shared, now, lines);
            _returnedContraband = false;
            ServerMessage = string.Join("\n", lines);
        }

        private CargoRefusal ServerBuild(Vector3 console)
        {
            if (this.RefuseOnClient()) return CargoRefusal.NoShuttle;
            _template ??= TileGroupStore.Load(Template);
            if (_template == null || _shuttlePrefab == null || _crate == null || _exports == null)
            {
                Log.Error(this, "No cargo shuttle: the template {template} or one of its assets is missing", Logs.ServerOnly, Template);
                return CargoRefusal.NoShuttle;
            }

            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            if (!CargoDockFinder.TryFind(tiles, _template, console, out _dock))
            {
                return CargoRefusal.NoDock;
            }

            // The pose doesn't depend on which map the hatch is on, which the grid only has once it is spawned.
            GridFrame place = DockFit.Pose(new TileEdge(new TileCoord(TileMapRegistry.StationId, _template.dock.cell), _template.dock.outward), _dock);
            Vector2Int outward = TileHelper.CoordinateDifferenceInFrontFacingDirection(_dock.Outward);
            Vector3 far = place.Position + (new Vector3(outward.x, 0f, outward.y) * EvacShuttleRoute.FarDistance);
            ShuttleGrid grid = Instantiate(_shuttlePrefab, far, Quaternion.Euler(0f, place.Yaw, 0f));
            ServerManager.Spawn(grid.gameObject);
            if (!tiles.TryGetMap(grid.Id, out _hull))
            {
                Log.Error(this, "The cargo shuttle has no map to be built on", Logs.ServerOnly);
                grid.ServerDespawn();
                return CargoRefusal.NoShuttle;
            }

            TileEdge hatch = new(new TileCoord(grid.Id, _template.dock.cell), _template.dock.outward);

            // /tg/'s throws nobody: its movement_force is nil.
            _shuttle = new EvacShuttle(new EvacShuttleParts(tiles, grid, _hull, hatch, _dock)) { ThrowsPeople = false };
            _shuttle.Drive.ServerSetNose(EvacEngineAudio.NoseOf(_template));
            _freight = new CargoShuttleFreight(grid);
            _loader = new CargoShuttleLoader(_hull, _template, _crate);
            _building = StartCoroutine(Build(tiles, _shuttle));
            return CargoRefusal.None;
        }

        private IEnumerator Build(TileSubSystem tiles, EvacShuttle shuttle)
        {
            yield return EvacShuttleBuilder.Build(tiles, _hull, _template);
            KeepRoom();
            shuttle.Built = true;
            _building = null;
        }

        /// <summary>
        /// The room its APC makes is Cargo's and needs no power, as a shuttle's in /tg/: it flies all round and nothing charges it.
        /// Done again now and then, since a new APC starts a new room.
        /// </summary>
        private void KeepRoom()
        {
            if (this.RefuseOnClient()) return;
            if (!SubSystems.TryGet(out AreaSubSystem areas))
            {
                return;
            }

            TileCoord inside = new TileCoord(_hull.MapId, _template.dock.cell).Offset(-TileHelper.CoordinateDifferenceInFrontFacingDirection(_template.dock.outward));
            if (areas.TryGetAreaForTile(inside, out AreaRecord room) && !room.NeedsNoPower)
            {
                room.ParentTag = Department.Cargo.ToString();
                areas.RenameArea(room.Id, RoomName);
                UnmeteredRooms.Set(room, true);
            }

            if (_hull.TryGetTileLocation(TileLayer.Turf, new TileCoord(_hull.MapId, _template.dock.cell).Centre, out ITileLocation turf)
                && turf.TryGetPlacedObject(out PlacedTileObject placed) && placed != null && placed.TryGetComponent(out AirLockAccessGate gate)
                && !gate.HasAccessOverride)
            {
                gate.ServerSetRequiredAccess(new AccessMask(AccessLevel.Cargo), needsAll: true);
            }
        }

        private void SoundEngines(EvacEngineCue cue)
        {
            if (this.RefuseOnClient()) return;
            if (cue == EvacEngineCue.None)
            {
                return;
            }

            // The grid is still drawn where it was before this tick.
            Vector3 engines = EvacEngineAudio.EnginesOf(_template);
            RpcSoundEngines(cue, _shuttle.Grid, engines, _shuttle.Grid.Shown.PointToWorld(engines));
        }

        [ObserversRpc]
        private void RpcSoundEngines(EvacEngineCue cue, ShuttleGrid grid, Vector3 engines, Vector3 from) =>
            EvacEngineAudio.Play(cue, grid, engines, from);

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            if (e.RoundState is RoundState.Stopped or RoundState.Preparing)
            {
                ServerReset();
                ServerMail.Reset();
                ServerLoan.Reset();
                _paperwork.Reset();
            }
        }

        private void HandleRoundTick(ref EventContext context, in RoundTickUpdated e)
        {
            if (SubSystems.TryGet(out RoundSubSystem rounds) && rounds.CurrentRoundState == RoundState.Ongoing)
            {
                ServerMail.Tick(e.Seconds, System.DateTime.Now.DayOfWeek, () => MailAddressee.Living().Count);
                if (ServerLoan.Tick(e.Seconds))
                {
                    ServerRevision++;
                    if (ServerLoan.Offer is { } offer)
                    {
                        Announce("Cargo: " + offer.Words, offer.Sender);
                    }
                }

                if (_exports != null)
                {
                    ExportMarket.Shared.Sync(rounds.RoundId, e.Seconds, _exports.Rows);
                    ExportMarket.Shared.Materials.Tick(e.Seconds);
                }
            }
        }

        private void WatchMapLoads(PersistenceSubSystem persistence)
        {
            if (!IsServerStarted || _persistence == persistence)
            {
                return;
            }

            _persistence = persistence;
            _persistence.OnBeforeRestore += HandleBeforeRestore;
        }

        /// <summary>Another station has another dock.</summary>
        private void HandleBeforeRestore(PersistenceLayer layer)
        {
            if (layer == PersistenceLayer.StationTemplate)
            {
                ServerReset();
            }
        }

        private void ServerReset()
        {
            if (this.RefuseOnClient()) return;
            if (_building != null)
            {
                StopCoroutine(_building);
                _building = null;
            }

            _shuttle?.Remove();
            _shuttle = null;
            _freight = null;
            _loader = null;
            _hull = null;
            _template = null;
            _returnedContraband = false;
            _clock.Reset();
            ServerLoan.Return();
            ServerMessage = FirstMessage;
            ServerBrings = System.Array.Empty<CargoOrder>();
            ServerRevision++;
        }
    }
}
