using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Systems.Assembly;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Economy;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using SS3D.Systems.Vending;
using System.Collections;
using System.Collections.Generic;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Utils;
using UnityEngine;
using UnityEngine.Serialization;
using AudioType = SS3D.Systems.Audio.AudioType;
using Random = UnityEngine.Random;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// A vending machine. Each viewer has their ID read before they can vend, and the ID needs this machine's access; both are
    /// checked again on every purchase, against the ID presented then. Choosing an item charges the account behind that ID
    /// (economy.md §5). What was bought is paid for, so anyone may take it from the tray.
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    [RequireComponent(typeof(MachinePowerConsumer))]
    public sealed class VendingMachineController : MachineInterfaceBehaviour, IAmbientLoopState, IWiredVendor, IVendorStock
    {
        private const float IdScanDelaySeconds = 0.9f;

        private const float VendDelaySeconds = 0.85f;

        /// <summary>The fastest goods fall out of a broken window, and how far they stray to the side, metres per second.</summary>
        private const float SpillSpeed = 1.3f;

        private const float SpillAside = 0.5f;

        private const float SpillTumble = 6f;

        /// <summary>How fast what is bought is thrown out of the tray, outward and up, metres per second.</summary>
        private const float ThrowSpeed = 2f;

        private const float ThrowLift = 1.7f;

        /// <summary>The middle of the tray's opening, metres over the floor.</summary>
        private const float ThrowHeight = 0.32f;

        private readonly List<string> _actionLog = new();

        /// <summary>Server: each viewer's ID read since they opened the screen; absent means not read.</summary>
        private readonly Dictionary<NetworkConnection, VendingIdState> _idStates = new();

        private readonly Dictionary<NetworkConnection, Coroutine> _idScans = new();

        private readonly List<NetworkConnection> _viewerScratch = new();

        private int _vendingProductIndex = -1;

        private Coroutine _vendCoroutine;

        [SerializeField]
        private MachinePowerConsumer _powerConsumer;

        [SerializeField]
        private VendingMachineProductStock[] _productsToDispense;

        [SerializeField]
        [Tooltip("AccessLevel bits the ID needs to buy here. None (0): any crew member's ID.")]
        private ulong _requiredAccessBits;

        [SerializeField]
        [Tooltip("The department whose budget this vendor earns for, and whose staff buy cheaply here (economy.md §5).")]
        private Department _department;

        [SerializeField]
        [Min(0)]
        [Tooltip("What a standard item costs here unless it has a price of its own. 0: free.")]
        private int _price;

        [SerializeField]
        [Min(0)]
        [Tooltip("What premium and contraband goods cost here, before an item's own price.")]
        private int _premiumPrice;

        [SerializeField]
        private Transform _dispensingTransform;

        [SerializeField]
        [Tooltip("What is bought is thrown out of the tray onto the floor, but for goods too big for it. Leave it off for open drinks, which would spill.")]
        private bool _throwsOut;

        [SerializeField]
        private string _title = "VENDOMAT";

        [SerializeField]
        [Tooltip("Device kind shown after the room name, e.g. \"Medbay — Tool Dispenser\".")]
        [FormerlySerializedAs("_subtitle")]
        private string _deviceKind = "Vending Machine";

        [SerializeField]
        private string _modelLabel = "VND-7 · ration & sundries dispenser";

        private int _logSequence;

        private VendingTray _tray;

        /// <summary>The wires behind the maintenance panel (ID check, shock, feed); null on a vendor without them.</summary>
        private MachineWiring _wiring;

        public override string InterfaceId => MachineInterfaceIds.Vending;

        public AccessMask RequiredAccess => new(_requiredAccessBits);

        /// <inheritdoc />
        public event System.Action<int> ServerStockChanged;

        public int ProductCount => _productsToDispense.Length;

        /// <inheritdoc />
        public ItemObjectSo ProductAt(int productIndex) => _productsToDispense[productIndex].Product;

        /// <inheritdoc />
        public int StockOf(int productIndex) => _productsToDispense[productIndex].Stock;

        /// <summary>Server: items vended and waiting to be taken.</summary>
        public int TrayCount => Tray.Count;

        /// <summary>Server: the id that takes what is <paramref name="index"/>th on the list now.</summary>
        public int TrayIdAt(int index) => Tray.IdAt(index);

        bool IWiredMachine.WiringPowered => IsPowered();

        /// <summary>Looked up on first use: the map spawns placed machines before their Awake has run.</summary>
        private MachineWiring Wiring => _wiring != null ? _wiring : _wiring = GetComponent<MachineWiring>();

        private VendingTray Tray => _tray ??= new VendingTray(this, _dispensingTransform);

        /// <summary>The ID-check wire cut (or pulsed off) lets anyone buy (/tg/ WIRE_IDSCAN).</summary>
        private bool ChecksId => Wiring == null || Wiring.IdScanEnabled;

        /// <summary>Contraband is on the menu only once the Stock wire is pulsed (/tg/ WIRE_CONTRABAND).</summary>
        private bool IsOnSale(VendingMachineProductStock stock) =>
            stock.Tier != VendorTier.Contraband || (Wiring != null && Wiring.ExtraStockShown);

        /// <summary>Server: what <paramref name="viewer"/> may do here right now, as their screen shows it.</summary>
        public VendingIdState ServerIdStateFor(NetworkConnection viewer)
        {
            if (!ChecksId)
            {
                return VendingIdState.CheckOff;
            }

            // An admin ghost with Admin Interact on vends what the lock would keep back (observer.md §3).
            if (ViewerBypassesLocks(viewer))
            {
                return VendingIdState.Granted;
            }

            return viewer != null && _idStates.TryGetValue(viewer, out VendingIdState state) ? state : VendingIdState.Locked;
        }

        /// <summary>An electrified vendor shocks whoever reaches for its buttons (/tg/ vending shock on interact).</summary>
        protected override bool ServerAllowOpen(InteractionEvent interactionEvent)
        {
            if (Wiring == null || !Wiring.IsLive)
            {
                return true;
            }

            Entity entity = interactionEvent.Source?.GetActorComponent<Entity>();
            return Electrocution.ServerShock(entity, Electrocution.SelectedSide(entity), NetworkObject) != ShockOutcome.Shocked;
        }

        /// <summary>The feed wire cut or pulsed: throws one item of stock at <paramref name="target"/> (/tg/ throw_item).</summary>
        public bool ServerFlingAt(Vector3 target)
        {
            if (this.RefuseOnClient()) return false;
            List<int> stocked = new();
            for (int i = 0; i < _productsToDispense.Length; i++)
            {
                VendingMachineProductStock candidate = _productsToDispense[i];
                if (candidate.Product != null && candidate.Stock > 0 && candidate.Tier == VendorTier.Standard)
                {
                    stocked.Add(i);
                }
            }

            if (stocked.Count == 0 || _dispensingTransform == null)
            {
                return false;
            }

            int flung = stocked[Random.Range(0, stocked.Count)];
            Item item = SpawnFromStock(flung, _dispensingTransform.position);
            if (item != null && item.TryGetComponent(out Rigidbody body))
            {
                Vector3 gravity = body.useGravity ? Physics.gravity : Vector3.zero;
                float flight = Mathf.Max(0.25f, ThrowRules.FlightSeconds(item.transform.position, target));
                item.ServerLaunch(ThrowRules.LaunchVelocity(item.transform.position, target, gravity, flight),
                    Random.insideUnitSphere * 8f);

                ReleaseAsThrown(item);
            }

            PushLog($"{DisplayName(_productsToDispense[flung])} flung from the slot");
            RefreshAllViewers();
            return true;
        }

        /// <inheritdoc />
        public bool ServerSpill(int productIndex, Vector3 from)
        {
            if (this.RefuseOnClient()) return false;
            VendingMachineProductStock stock = _productsToDispense[productIndex];
            int paidFor = _vendingProductIndex == productIndex ? 1 : 0;
            if (stock.Product == null || stock.Stock <= paidFor)
            {
                return false;
            }

            Item item = SpawnFromStock(productIndex, from);
            if (item != null)
            {
                Launch(item, Random.Range(SpillSpeed * 0.4f, SpillSpeed), 0f);
                ReleaseAsThrown(item);
            }

            RefreshAllViewers();
            return true;
        }

        public override void OnStopServer()
        {
            ForgetAllIds();
            base.OnStopServer();
        }

        protected override void OnDestroyed()
        {
            ForgetAllIds();

            if (_vendCoroutine != null)
            {
                StopCoroutine(_vendCoroutine);
                _vendCoroutine = null;
            }

            base.OnDestroyed();
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            // Each opening starts locked: an ID read never outlives the screen it was read at.
            ForgetId(conn);
            Tray.DropTaken();
            TargetOpenInterface(conn, BuildSnapshot(conn));
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot(conn));
        }

        /// <summary>A read ends with the screen it was made at, a scan still running included.</summary>
        protected override void OnViewerRemoved(NetworkConnection conn) => ForgetId(conn);

        /// <summary>Closes the screen for anyone who walked off or lost their body.</summary>
        protected override void OnInterfaceTick()
        {
            if (this.RefuseOnClient()) return;
            Tray.DropTaken();
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            foreach (NetworkConnection conn in _viewerScratch)
            {
                // A ghost never reaches; it keeps the screen while in view (GhostMachineViewer closes it).
                if (!IsGhostViewer(conn) && !InReach(conn))
                {
                    ServerCloseForViewer(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override bool ApplyControl(byte controlId, bool value)
        {
            return false;
        }

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Vending.SelectProduct:
                {
                    return TryVendToTray(value, LastControlConnection);
                }

                case MachineInterfaceControlIds.Vending.TakeTrayItem:
                {
                    return TryTakeFromTray(value, LastControlConnection);
                }

                case MachineInterfaceControlIds.Vending.ReadId:
                {
                    return TryReadId(LastControlConnection);
                }

                default:
                {
                    return false;
                }
            }
        }

        private static void SetTrayItem(ref VendingInterfaceSnapshot snapshot, int index, VendingTrayItemSnapshot trayItem)
        {
            switch (index)
            {
                case 0:
                {
                    snapshot.Tray0 = trayItem;
                    break;
                }

                case 1:
                {
                    snapshot.Tray1 = trayItem;
                    break;
                }

                case 2:
                {
                    snapshot.Tray2 = trayItem;
                    break;
                }

                case 3:
                {
                    snapshot.Tray3 = trayItem;
                    break;
                }
            }
        }

        private static void SetLogEntry(ref VendingInterfaceSnapshot snapshot, int index, string value)
        {
            switch (index)
            {
                case 0:
                {
                    snapshot.Log0 = value;
                    break;
                }

                case 1:
                {
                    snapshot.Log1 = value;
                    break;
                }

                case 2:
                {
                    snapshot.Log2 = value;
                    break;
                }

                case 3:
                {
                    snapshot.Log3 = value;
                    break;
                }
            }
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, VendingInterfaceSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, VendingInterfaceSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private bool TryReadId(NetworkConnection conn)
        {
            if (conn == null || !ChecksId)
            {
                return false;
            }

            VendingIdState state = ServerIdStateFor(conn);
            if (state == VendingIdState.Scanning)
            {
                return true;
            }

            if (state == VendingIdState.Granted)
            {
                _idStates.Remove(conn);
                PushLog("Terminal locked");
                RefreshAllViewers();
                return true;
            }

            _idStates[conn] = VendingIdState.Scanning;
            RefreshAllViewers();
            _idScans[conn] = StartCoroutine(CompleteIdScan(conn));
            return true;
        }

        private IEnumerator CompleteIdScan(NetworkConnection conn)
        {
            yield return new WaitForSeconds(IdScanDelaySeconds);

            _idScans.Remove(conn);
            VendingIdState result = CheckPresentedId(conn);
            _idStates[conn] = result;
            if (result == VendingIdState.Granted)
            {
                PushLog("ID read — access granted");
            }
            else
            {
                Refuse(result);
            }

            RefreshAllViewers();
        }

        /// <summary>
        /// The one access check (id-access.md §6) on the ID <paramref name="conn"/>'s body presents now. A machine open
        /// to everyone still wants an ID bound to a crew record.
        /// </summary>
        private VendingIdState CheckPresentedId(NetworkConnection conn)
        {
            if (!MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory)
                || !SubSystems.TryGet(out IdAccessSubSystem idAccess)
                || !AccessCredentialResolver.TryResolveBoundRecord(inventory, out CrewRecordId recordId, out _)
                || !idAccess.TryGetRecordView(recordId, out _))
            {
                return VendingIdState.NoCard;
            }

            return idAccess.CheckAccess(inventory, RequiredAccess, null).Passed ? VendingIdState.Granted : VendingIdState.Denied;
        }

        /// <summary>
        /// Gate on every vend: the viewer has had an ID read, and the ID they present now still passes. A card
        /// put away or revoked since the read locks their screen again.
        /// </summary>
        private bool Authorize(NetworkConnection conn)
        {
            if (!ChecksId || ViewerBypassesLocks(conn))
            {
                return true;
            }

            if (ServerIdStateFor(conn) != VendingIdState.Granted)
            {
                return false;
            }

            VendingIdState now = CheckPresentedId(conn);
            if (now == VendingIdState.Granted)
            {
                return true;
            }

            _idStates[conn] = now;
            Refuse(now);
            RefreshAllViewers();
            return false;
        }

        private void Refuse(VendingIdState reason)
        {
            PushLog(reason == VendingIdState.NoCard ? "No ID card presented" : "Access denied");
            ConsoleAudio.ServerPlay(ConsoleAudio.DeniedBeep, Position);
        }

        private void ForgetId(NetworkConnection conn)
        {
            if (_idScans.Remove(conn, out Coroutine scan) && scan != null)
            {
                StopCoroutine(scan);
            }

            _idStates.Remove(conn);
        }

        private void ForgetAllIds()
        {
            foreach (Coroutine scan in _idScans.Values)
            {
                if (scan != null)
                {
                    StopCoroutine(scan);
                }
            }

            _idScans.Clear();
            _idStates.Clear();
        }

        /// <summary>The viewer's body can still reach the machine with its selected hand.</summary>
        private bool InReach(NetworkConnection conn)
        {
            return MachineInterfaceOperatorResolver.TryResolveInventory(conn, out HumanInventory inventory)
                && inventory.Hands != null
                && inventory.Hands.SelectedHand != null
                && inventory.Hands.SelectedHand.CanInteract(gameObject);
        }

        /// <summary>The way the slot faces, and all goods leave.</summary>
        private Vector3 Outward => DispenseSpot.Outward(transform, _dispensingTransform.position);

        /// <summary>Server: sends goods tumbling out of the machine's front, straying a little to the side.</summary>
        private void Launch(Item item, float speed, float lift)
        {
            Vector3 outward = Outward;
            Vector3 aside = Vector3.Cross(Vector3.up, outward) * Random.Range(-SpillAside, SpillAside);
            item.ServerLaunch((outward * speed) + aside + (Vector3.up * lift), Random.insideUnitSphere * SpillTumble);
        }

        /// <summary>Server: it left as if thrown from a hand, so a bottle keeps its drink until it lands.</summary>
        private static void ReleaseAsThrown(Item item)
        {
            foreach (IThrowReleaseHandler handler in item.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(null);
            }
        }

        /// <summary>Whether a purchase of this product is thrown out of the tray, and not kept in it until someone takes it.</summary>
        private bool ThrowsOut(int productIndex) =>
            _throwsOut && CommandResolver.TryResolveItemAsset(ItemId(_productsToDispense[productIndex]), out Item prefab, out _)
            && DispenseSpot.CanFling(prefab);

        /// <summary>Server: one unit of a product leaves the stock. Everything that takes one goes through here.</summary>
        private void TakeFromStock(int productIndex)
        {
            _productsToDispense[productIndex].Stock--;
            ServerStockChanged?.Invoke(productIndex);
        }

        /// <summary>Server: takes one unit out of stock and spawns it loose before the machine (<see cref="StartOutside"/>).</summary>
        private Item SpawnFromStock(int productIndex, Vector3 from, float height = DispenseSpot.FlingHeight)
        {
            TakeFromStock(productIndex);
            Pose start = StartOutside(productIndex, from, height);
            return SubSystems.Get<ItemSubSystem>().SpawnItem(ItemId(_productsToDispense[productIndex]), start.position, start.rotation);
        }

        /// <summary>
        /// Where a product that leaves from <paramref name="from"/>, the slot or its shelf, starts, and how it is turned: clear of
        /// the machine's front and at least <paramref name="height"/> over the floor.
        /// </summary>
        public Pose StartOutside(int productIndex, Vector3 from, float height = DispenseSpot.FlingHeight) =>
            CommandResolver.TryResolveItemAsset(ItemId(_productsToDispense[productIndex]), out Item prefab, out _)
                ? new Pose(DispenseSpot.Flung(prefab, transform, from, Outward, height), DispenseSpot.FlungTurn(prefab))
                : new Pose(from, Random.rotation);

        private bool TryVendToTray(int productIndex, NetworkConnection buyer)
        {
            if (!IsPowered() || productIndex < 0 || productIndex >= _productsToDispense.Length || !Authorize(buyer))
            {
                return false;
            }

            if (_vendingProductIndex >= 0)
            {
                return false;
            }

            if (Tray.IsFull && !ThrowsOut(productIndex))
            {
                PushLog("No room for it: take something first");
                RefreshAllViewers();
                return false;
            }

            VendingMachineProductStock productStock = _productsToDispense[productIndex];
            if (!IsOnSale(productStock))
            {
                return false;
            }

            if (productStock.Product == null || productStock.Stock <= 0)
            {
                PlayOutOfStockSound();
                return false;
            }

            if (!TryCharge(buyer, productStock))
            {
                return false;
            }

            _vendingProductIndex = productIndex;
            RefreshAllViewers();

            if (_vendCoroutine != null)
            {
                StopCoroutine(_vendCoroutine);
            }

            _vendCoroutine = StartCoroutine(CompleteVend(productIndex));
            return true;
        }

        /// <summary>
        /// The price is taken as the item is chosen, so what waits in the tray is paid for. An admin vending past the
        /// lock isn't buying.
        /// </summary>
        private bool TryCharge(NetworkConnection conn, VendingMachineProductStock stock)
        {
            int listPrice = ListPrice(stock);
            if (listPrice <= 0 || ViewerBypassesLocks(conn))
            {
                return true;
            }

            if (!VendingBuyer.TryResolve(conn, out VendingBuyer buyer))
            {
                Decline("No bank account on the presented ID");
                return false;
            }

            int price = buyer.PriceFor(listPrice, stock.Tier, _department);
            if (!buyer.Economy.ServerTryCharge(buyer.Account.Holder, price, _department, DisplayName(stock)))
            {
                Decline($"Not enough money: {price} cr needed");
                return false;
            }

            return true;
        }

        private void Decline(string reason)
        {
            PushLog(reason);
            ConsoleAudio.ServerPlay(ConsoleAudio.DeniedBeep, Position);
            RefreshAllViewers();
        }

        private int ListPrice(VendingMachineProductStock stock) =>
            VendorPricing.ListPrice(stock.Tier, stock.Price, stock.PremiumPrice, _price, _premiumPrice);

        private IEnumerator CompleteVend(int productIndex)
        {
            yield return new WaitForSeconds(VendDelaySeconds);

            _vendCoroutine = null;
            _vendingProductIndex = -1;

            VendingMachineProductStock productStock = _productsToDispense[productIndex];
            _powerConsumer.UseMachineOnce();
            string productName = DisplayName(productStock);
            bool isThrown = ThrowsOut(productIndex);
            if (isThrown)
            {
                Item item = SpawnFromStock(productIndex, _dispensingTransform.position, ThrowHeight);
                if (item != null)
                {
                    Launch(item, ThrowSpeed, ThrowLift);
                    Tray.AddThrown(productIndex, productName, item);
                }
            }
            else
            {
                TakeFromStock(productIndex);
                Tray.Add(productIndex, productName);
            }

            PlayVendSound();
            PushLog(isThrown ? $"{productName} on the floor" : $"{productName} ready to take");
            RefreshAllViewers();
        }

        private bool TryTakeFromTray(int id, NetworkConnection taker)
        {
            if (!IsPowered() || !Tray.TryFind(id, out int trayIndex))
            {
                return false;
            }

            string productName = Tray.NameAt(trayIndex);
            TrayTake result = Tray.Take(trayIndex, taker);
            PushLog(result switch
            {
                TrayTake.Taken => $"{productName} taken",
                TrayTake.Gone => $"{productName} is no longer there",
                _ => $"No free hand in reach of {productName}",
            });
            RefreshAllViewers();
            return result == TrayTake.Taken;
        }

        /// <summary>The item's own name, spaced out where only the prefab's is set ("SodaCanCola" → "Soda Can Cola").</summary>
        private static string DisplayName(VendingMachineProductStock stock)
        {
            if (stock.Product == null)
            {
                return "Unknown";
            }

            return stock.Product.PrefabAsset != null
                && CommandResolver.TryResolveItemAsset(stock.Product.PrefabAsset.Id, out Item prefab, out _)
                ? prefab.Name.SpaceWords()
                : stock.Product.NameString.SpaceWords();
        }

        private static string ItemId(VendingMachineProductStock stock)
        {
            return stock.Product != null && stock.Product.PrefabAsset != null ? stock.Product.PrefabAsset.Id : string.Empty;
        }

        private VendingInterfaceSnapshot BuildSnapshot(NetworkConnection viewer)
        {
            // Prices and the balance are this viewer's own once their ID has been read; the shelf prices until then.
            VendingIdState idState = ServerIdStateFor(viewer);
            VendingBuyer buyer = default;
            bool hasAccount = idState is VendingIdState.Granted or VendingIdState.CheckOff
                && VendingBuyer.TryResolve(viewer, out buyer);

            int inStockCount = 0;
            List<VendingProductSnapshot> products = new(_productsToDispense.Length);
            for (int i = 0; i < _productsToDispense.Length && products.Count < VendingInterfaceSnapshot.MaxProducts; i++)
            {
                VendingMachineProductStock stock = _productsToDispense[i];
                if (!IsOnSale(stock))
                {
                    continue;
                }

                if (stock.Stock > 0)
                {
                    inStockCount++;
                }

                int listPrice = ListPrice(stock);
                products.Add(new VendingProductSnapshot
                {
                    Index = (byte)i,
                    Name = DisplayName(stock),
                    ItemId = ItemId(stock),
                    Stock = stock.Stock,
                    Price = hasAccount ? buyer.PriceFor(listPrice, stock.Tier, _department) : listPrice,
                    Tier = stock.Tier,
                });
            }

            VendingInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                Title = _title,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                ModelLabel = _modelLabel,
                ConnectionStatus = MachineStatusLine.Power(IsPowered()),
                StockedReadout = $"{inStockCount}/{products.Count}",
                PowerOk = IsPowered(),
                IdState = idState,
                Balance = hasAccount ? buyer.Account.Balance : VendingInterfaceSnapshot.NoBalance,
                RequiredAccess = _requiredAccessBits,
                VendingProductIndex = _vendingProductIndex < 0
                    ? VendingInterfaceSnapshot.NoVendingProduct
                    : (byte)_vendingProductIndex,
                Products = products.ToArray(),
                TrayItemCount = (byte)Mathf.Min(Tray.Count, VendingInterfaceSnapshot.MaxTrayItems),
                LogEntryCount = (byte)Mathf.Min(_actionLog.Count, VendingInterfaceSnapshot.MaxLogEntries),
            };

            for (int i = 0; i < snapshot.TrayItemCount; i++)
            {
                SetTrayItem(ref snapshot, i, new VendingTrayItemSnapshot
                {
                    Id = Tray.IdAt(i),
                    Name = Tray.NameAt(i),
                    ItemId = ItemId(_productsToDispense[Tray.ProductAt(i)]),
                });
            }

            for (int i = 0; i < snapshot.LogEntryCount; i++)
            {
                SetLogEntry(ref snapshot, i, _actionLog[i]);
            }

            return snapshot;
        }

        public bool IsLoopRunning => IsPowered();

        private bool IsPowered()
        {
            return PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Deny);
        }

        private void PlayOutOfStockSound()
        {
            // /tg/ vendors only say they're sold out; the owner's Sound Bible pick adds its buzz or denied beep.
            SubSystems.Get<AudioSubSystem>().PlayAudioSource(
                AudioType.Sfx,
                UnityEngine.Random.value < 0.5f ? ConsoleAudio.BuzzSigh : ConsoleAudio.DeniedBeep,
                Position,
                NetworkObject,
                false,
                0.7f,
                1,
                1,
                3);
        }

        private void PlayVendSound()
        {
            if (Wiring != null && Wiring.SpeakerMuted)
            {
                return;
            }

            SubSystems.Get<AudioSubSystem>().PlayAudioSource(
                AudioType.Sfx,
                VendorAudioTrackIds.VendingMachine,
                Position,
                NetworkObject,
                false,
                0.7f,
                1,
                1,
                3);
        }

        private void PushLog(string message)
        {
            _logSequence++;
            int totalSeconds = (_logSequence * 19) + 30;
            int minutes = totalSeconds / 60;
            int seconds = totalSeconds % 60;
            string entry = $"[{minutes:00}:{seconds:00}] {message}";
            _actionLog.Insert(0, entry);

            if (_actionLog.Count > VendingInterfaceSnapshot.MaxLogEntries)
            {
                _actionLog.RemoveAt(_actionLog.Count - 1);
            }
        }
    }
}
