#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Furniture;
using SS3D.Systems.IdAccess;
using SS3D.Systems.IngameConsoleSystem;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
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
    /// A vending machine. Each viewer has their ID read before they can vend or take from the tray, and the ID needs
    /// this machine's access; both are checked again on every purchase, against the ID presented then.
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    [RequireComponent(typeof(MachinePowerConsumer))]
    public sealed class VendingMachineController : MachineInterfaceBehaviour, IAmbientLoopState, IWiredVendor
    {
        private readonly struct TrayEntry
        {
            public TrayEntry(int productIndex, string name)
            {
                ProductIndex = productIndex;
                Name = name;
            }

            public int ProductIndex { get; }

            public string Name { get; }
        }

        private const int MaxTrayItems = VendingInterfaceSnapshot.MaxTrayItems;

        private const float IdScanDelaySeconds = 0.9f;

        private const float VendDelaySeconds = 0.85f;

        private readonly List<TrayEntry> _trayItems = new();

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
        private Transform _dispensingTransform;

        [SerializeField]
        private string _title = "VENDOMAT";

        [SerializeField]
        [Tooltip("Device kind shown after the room name, e.g. \"Medbay — Tool Dispenser\".")]
        [FormerlySerializedAs("_subtitle")]
        private string _deviceKind = "Vending Machine";

        [SerializeField]
        private string _modelLabel = "VND-7 · ration & sundries dispenser";

        private int _logSequence;

        /// <summary>The wires behind the maintenance panel (ID check, shock, feed); null on a vendor without them.</summary>
        private MachineWiring _wiring;

        public override string InterfaceId => MachineInterfaceIds.Vending;

        public AccessMask RequiredAccess => new(_requiredAccessBits);

        /// <summary>Server: units of one product still in the machine (not counting the tray).</summary>
        public int StockOf(int productIndex) => _productsToDispense[productIndex].Stock;

        /// <summary>Server: items vended and waiting to be taken.</summary>
        public int TrayCount => _trayItems.Count;

        bool IWiredMachine.WiringPowered => IsPowered();

        /// <summary>Looked up on first use: the map spawns placed machines before their Awake has run.</summary>
        private MachineWiring Wiring => _wiring != null ? _wiring : _wiring = GetComponent<MachineWiring>();

        /// <summary>The ID-check wire cut (or pulsed off) lets anyone buy (/tg/ WIRE_IDSCAN).</summary>
        private bool ChecksId => Wiring == null || Wiring.IdScanEnabled;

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
        [Server]
        public bool ServerFlingAt(Vector3 target)
        {
            List<int> stocked = new();
            for (int i = 0; i < _productsToDispense.Length; i++)
            {
                if (_productsToDispense[i].Product != null && _productsToDispense[i].Stock > 0)
                {
                    stocked.Add(i);
                }
            }

            if (stocked.Count == 0 || _dispensingTransform == null)
            {
                return false;
            }

            VendingMachineProductStock stock = _productsToDispense[stocked[Random.Range(0, stocked.Count)]];
            stock.Stock--;
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(stock.Product.PrefabAsset.Id, _dispensingTransform.position, Random.rotation);
            if (item != null && item.TryGetComponent(out Rigidbody body))
            {
                Vector3 gravity = body.useGravity ? Physics.gravity : Vector3.zero;
                float flight = Mathf.Max(0.25f, ThrowRules.FlightSeconds(item.transform.position, target));
                item.ServerLaunch(ThrowRules.LaunchVelocity(item.transform.position, target, gravity, flight),
                    Random.insideUnitSphere * 8f);
            }

            PushLog($"{DisplayName(stock)} flung from the slot");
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
            TargetOpenInterface(conn, BuildSnapshot(conn));
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot(conn));
        }

        /// <summary>A read ends with the screen it was made at, a scan still running included.</summary>
        protected override void OnViewerRemoved(NetworkConnection conn) => ForgetId(conn);

        /// <summary>Closes the screen for anyone who walked off or lost their body.</summary>
        [Server]
        protected override void OnInterfaceTick()
        {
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

        private static void SetProduct(ref VendingInterfaceSnapshot snapshot, int index, VendingProductSnapshot product)
        {
            switch (index)
            {
                case 0:
                {
                    snapshot.Product0 = product;
                    break;
                }

                case 1:
                {
                    snapshot.Product1 = product;
                    break;
                }

                case 2:
                {
                    snapshot.Product2 = product;
                    break;
                }

                case 3:
                {
                    snapshot.Product3 = product;
                    break;
                }

                case 4:
                {
                    snapshot.Product4 = product;
                    break;
                }

                case 5:
                {
                    snapshot.Product5 = product;
                    break;
                }

                case 6:
                {
                    snapshot.Product6 = product;
                    break;
                }

                case 7:
                {
                    snapshot.Product7 = product;
                    break;
                }

                case 8:
                {
                    snapshot.Product8 = product;
                    break;
                }

                case 9:
                {
                    snapshot.Product9 = product;
                    break;
                }

                case 10:
                {
                    snapshot.Product10 = product;
                    break;
                }

                case 11:
                {
                    snapshot.Product11 = product;
                    break;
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
        /// Gate on every vend and take: the viewer has had an ID read, and the ID they present now still passes. A card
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

            if (_trayItems.Count >= MaxTrayItems)
            {
                PushLog("Dispense tray full — take items before vending more");
                RefreshAllViewers();
                return false;
            }

            VendingMachineProductStock productStock = _productsToDispense[productIndex];
            if (productStock.Product == null || productStock.Stock <= 0)
            {
                PlayOutOfStockSound();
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

        private IEnumerator CompleteVend(int productIndex)
        {
            yield return new WaitForSeconds(VendDelaySeconds);

            _vendCoroutine = null;
            _vendingProductIndex = -1;

            VendingMachineProductStock productStock = _productsToDispense[productIndex];
            _powerConsumer.UseMachineOnce();
            productStock.Stock--;
            string productName = DisplayName(productStock);
            _trayItems.Add(new TrayEntry(productIndex, productName));
            PlayVendSound();
            PushLog($"{productName} dispensed to tray");
            RefreshAllViewers();
        }

        private bool TryTakeFromTray(int trayIndex, NetworkConnection taker)
        {
            if (!IsPowered() || trayIndex < 0 || trayIndex >= _trayItems.Count || !Authorize(taker))
            {
                return false;
            }

            TrayEntry trayEntry = _trayItems[trayIndex];
            if (trayEntry.ProductIndex < 0 || trayEntry.ProductIndex >= _productsToDispense.Length)
            {
                return false;
            }

            VendingMachineProductStock productStock = _productsToDispense[trayEntry.ProductIndex];
            if (productStock.Product == null)
            {
                return false;
            }

            ItemSubSystem itemSystem = SubSystems.Get<ItemSubSystem>();
            string assetId = productStock.Product.PrefabAsset.Id;
            if (!TryPutInTakersHand(itemSystem, taker, assetId))
            {
                // Hands full or out of reach: it drops into the slot.
                Quaternion quaternion = Quaternion.Euler(
                    Random.Range(0, 360),
                    Random.Range(0, 360),
                    Random.Range(0, 360));
                itemSystem.SpawnItem(assetId, _dispensingTransform.position, quaternion);
            }

            _trayItems.RemoveAt(trayIndex);
            PushLog($"{trayEntry.Name} taken from tray");
            RefreshAllViewers();
            return true;
        }

        /// <summary>Puts the item in the taker's selected hand if it is empty and can reach the slot.</summary>
        private bool TryPutInTakersHand(ItemSubSystem items, NetworkConnection taker, string assetId)
        {
            if (!MachineInterfaceOperatorResolver.TryResolveInventory(taker, out HumanInventory inventory)
                || inventory.Hands == null
                || !CommandResolver.TryResolveItemAsset(assetId, out Item prefab, out _))
            {
                return false;
            }

            Hand hand = inventory.Hands.SelectedHand;
            return hand != null
                && hand.IsEmpty()
                && InteractionExtensions.RangeCheck(new InteractionEvent(hand, this, _dispensingTransform.position, Vector3.up))
                && TwoHandedWeaponRules.TryResolveHandForItem(inventory.Hands, prefab, hand, out Hand target)
                && items.SpawnItemInContainer(prefab.GameObject, target.Container) != null;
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
            int inStockCount = 0;
            for (int i = 0; i < _productsToDispense.Length; i++)
            {
                if (_productsToDispense[i].Stock > 0)
                {
                    inStockCount++;
                }
            }

            VendingInterfaceSnapshot snapshot = new()
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                Title = _title,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                ModelLabel = _modelLabel,
                ConnectionStatus = MachineStatusLine.Power(IsPowered()),
                StockedReadout = $"{inStockCount}/{_productsToDispense.Length}",
                PowerOk = IsPowered(),
                IdState = ServerIdStateFor(viewer),
                RequiredAccess = _requiredAccessBits,
                VendingProductIndex = _vendingProductIndex < 0
                    ? VendingInterfaceSnapshot.NoVendingProduct
                    : (byte)_vendingProductIndex,
                ProductCount = (byte)Mathf.Min(_productsToDispense.Length, VendingInterfaceSnapshot.MaxProducts),
                TrayItemCount = (byte)Mathf.Min(_trayItems.Count, MaxTrayItems),
                LogEntryCount = (byte)Mathf.Min(_actionLog.Count, VendingInterfaceSnapshot.MaxLogEntries),
            };

            for (int i = 0; i < snapshot.ProductCount; i++)
            {
                VendingMachineProductStock stock = _productsToDispense[i];
                SetProduct(ref snapshot, i, new VendingProductSnapshot
                {
                    Name = DisplayName(stock),
                    ItemId = ItemId(stock),
                    Stock = stock.Stock,
                });
            }

            for (int i = 0; i < snapshot.TrayItemCount; i++)
            {
                TrayEntry trayEntry = _trayItems[i];
                SetTrayItem(ref snapshot, i, new VendingTrayItemSnapshot
                {
                    Name = trayEntry.Name,
                    ItemId = ItemId(_productsToDispense[trayEntry.ProductIndex]),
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
