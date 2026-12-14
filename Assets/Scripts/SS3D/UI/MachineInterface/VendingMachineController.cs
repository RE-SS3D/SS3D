using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Furniture;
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
using UnityEngine;
using UnityEngine.Serialization;
using AudioType = SS3D.Systems.Audio.AudioType;
using Random = UnityEngine.Random;

namespace SS3D.UI.MachineInterface
{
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

        private bool _idScanned;

        private bool _scanning;

        private int _vendingProductIndex = -1;

        private Coroutine _scanCoroutine;

        private Coroutine _vendCoroutine;

        [SerializeField]
        private MachinePowerConsumer _powerConsumer;

        [SerializeField]
        private VendingMachineProductStock[] _productsToDispense;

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

        bool IWiredMachine.WiringPowered => IsPowered();

        /// <summary>Looked up on first use: the map spawns placed machines before their Awake has run.</summary>
        private MachineWiring Wiring => _wiring != null ? _wiring : _wiring = GetComponent<MachineWiring>();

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
                body.isKinematic = false;
                Vector3 gravity = body.useGravity ? Physics.gravity : Vector3.zero;
                float flight = Mathf.Max(0.25f, ThrowRules.FlightSeconds(item.transform.position, target));
                body.linearVelocity = ThrowRules.LaunchVelocity(item.transform.position, target, gravity, flight);
                body.angularVelocity = Random.insideUnitSphere * 8f;
            }

            PushLog($"{stock.Product.NameString} flung from the slot");
            RefreshAllViewers();
            return true;
        }

        protected override void OnDestroyed()
        {
            if (_scanCoroutine != null)
            {
                StopCoroutine(_scanCoroutine);
                _scanCoroutine = null;
            }

            if (_vendCoroutine != null)
            {
                StopCoroutine(_vendCoroutine);
                _vendCoroutine = null;
            }

            base.OnDestroyed();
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
            return false;
        }

        protected override bool ApplyActionControl(byte controlId, int value)
        {
            switch (controlId)
            {
                case MachineInterfaceControlIds.Vending.SelectProduct:
                {
                    return TryVendToTray(value);
                }

                case MachineInterfaceControlIds.Vending.TakeTrayItem:
                {
                    return TryTakeFromTray(value, LastControlConnection);
                }

                case MachineInterfaceControlIds.Vending.ReadId:
                {
                    return TryReadId();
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

        private bool TryReadId()
        {
            if (_scanning)
            {
                return true;
            }

            if (_idScanned)
            {
                _idScanned = false;
                PushLog("Terminal locked — Medical access revoked");
                RefreshAllViewers();
                return true;
            }

            _scanning = true;
            RefreshAllViewers();

            if (_scanCoroutine != null)
            {
                StopCoroutine(_scanCoroutine);
            }

            _scanCoroutine = StartCoroutine(CompleteIdScan());
            return true;
        }

        private IEnumerator CompleteIdScan()
        {
            yield return new WaitForSeconds(IdScanDelaySeconds);

            _scanCoroutine = null;
            _scanning = false;
            _idScanned = true;
            PushLog("ID card read — Medical access confirmed");
            RefreshAllViewers();
        }

        private bool TryVendToTray(int productIndex)
        {
            if (!IsPowered() || productIndex < 0 || productIndex >= _productsToDispense.Length)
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

            // The ID-check wire cut (or pulsed off): restricted stock vends to anyone (/tg/ WIRE_IDSCAN).
            bool idChecked = Wiring == null || Wiring.IdScanEnabled;
            if (productStock.RequiresId && !_idScanned && idChecked)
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

        private IEnumerator CompleteVend(int productIndex)
        {
            yield return new WaitForSeconds(VendDelaySeconds);

            _vendCoroutine = null;
            _vendingProductIndex = -1;

            VendingMachineProductStock productStock = _productsToDispense[productIndex];
            _powerConsumer.UseMachineOnce();
            productStock.Stock--;
            string productName = productStock.Product.NameString;
            _trayItems.Add(new TrayEntry(productIndex, productName));
            PlayVendSound();
            PushLog($"{productName} dispensed to tray");
            RefreshAllViewers();
        }

        private bool TryTakeFromTray(int trayIndex, NetworkConnection taker)
        {
            if (!IsPowered() || trayIndex < 0 || trayIndex >= _trayItems.Count)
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

        private VendingInterfaceSnapshot BuildSnapshot()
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
                StockedReadout = $"{inStockCount} of {_productsToDispense.Length} items stocked",
                PowerOk = IsPowered(),
                IdScanned = _idScanned,
                Scanning = _scanning,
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
                    Name = stock.Product != null ? stock.Product.NameString : "Unknown",
                    Stock = stock.Stock,
                    RequiresId = stock.RequiresId,
                });
            }

            for (int i = 0; i < snapshot.TrayItemCount; i++)
            {
                TrayEntry trayEntry = _trayItems[i];
                SetTrayItem(ref snapshot, i, new VendingTrayItemSnapshot
                {
                    Name = trayEntry.Name,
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
