using System;
using System.Collections.Generic;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Electricity;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// What makes an item or a machine a computer (pda.md §2–3; /tg/ <c>/obj/item/modular_computer</c>): its apps, what it
    /// runs on, its theme, light and mute. The server holds all of it, open app included, so a device handed over is as it was
    /// left. It knows no app and no window: apps are <see cref="ComputerApp"/>s it finds by id, and a window listens to
    /// <see cref="Changed"/>.
    /// </summary>
    [RequireComponent(typeof(DeviceSlots))]
    public sealed class ComputerDevice : NetworkActor
    {
        /// <summary>Server: anything the screen shows has changed.</summary>
        public event Action Changed;

        /// <summary>Server: it was shut down, so whoever has it open is done with it.</summary>
        public event Action ShutDown;

        /// <summary>The cell is billed this often, so an idle device costs next to nothing.</summary>
        private const float BillingSeconds = 1f;

        [SerializeField]
        private ComputerKinds _kind = ComputerKinds.Pda;

        [SerializeField, Min(0)]
        [Tooltip("Room for apps: 64 on a PDA, 128 on a head's PDA or a computer.")]
        private int _capacity = ComputerStorage.PdaCapacity;

        [SerializeField]
        [Tooltip("Apps it has from the start besides those every device of its kind comes with: its job's.")]
        private ComputerAppDefinition[] _jobApps = Array.Empty<ComputerAppDefinition>();

        [SerializeField]
        [Tooltip("The built-in light, or none.")]
        private ComputerLight _light;

        [SerializeField]
        [Tooltip("Whoever's card is in it isn't among the people others can message: the operatives' PDA.")]
        private bool _unlisted;

        /// <summary>0: dark. Otherwise the light's colour, counted from one.</summary>
        private readonly SyncVar<byte> _shine = new();

        // One half for each installed app, in the server's memory only.
        private readonly Dictionary<string, ComputerApp> _apps = new(StringComparer.Ordinal);

        // Running an app may install or remove one, so they are run from a copy.
        private readonly List<ComputerApp> _running = new();

        private ComputerStorage _storage;
        private ComputerAppDefinition _openApp;
        private DeviceSlots _slots;
        private ElectricitySubSystem _clock;
        private IPowerConsumer _mains;
        private float _unbilledSeconds;

        // Who works a station computer now, and the card they have on them.
        private HumanInventory _user;
        private IDCard _worn;

        public ComputerKinds Kind => _kind;

        /// <summary>Its owner is kept off the lists other devices show (/tg/ <c>messenger.invisible</c>).</summary>
        public bool Unlisted => _unlisted;

        /// <summary>The apps its job adds.</summary>
        public IReadOnlyList<ComputerAppDefinition> JobApps => _jobApps;

        public DeviceSlots Slots => _slots != null ? _slots : _slots = GetComponent<DeviceSlots>();

        /// <summary>Server: the installed apps and the room left.</summary>
        public ComputerStorage Storage => _storage ??= new ComputerStorage(_kind, _capacity);

        /// <summary>Server: whether it runs. Off until someone first uses it; off again when shut down or flat.</summary>
        public bool IsOn { get; private set; }

        /// <summary>Server: what is on the screen; null on the home page.</summary>
        public ComputerApp OpenApp => _openApp != null && _apps.TryGetValue(_openApp.Id, out ComputerApp app) ? app : null;

        public string OpenAppId => _openApp != null ? _openApp.Id : string.Empty;

        /// <summary>Server: the app that is up when it is turned on, if it is still installed; null for the home page.</summary>
        public string StartApp { get; set; }

        /// <summary>Server: goes up each time an app or the home page comes up, so a screen can tell the same app opened anew from more of the same.</summary>
        public int Opening { get; private set; }

        /// <summary>Server: an index into <see cref="ComputerThemes"/>.</summary>
        public int Theme { get; private set; }

        /// <summary>Server: its alerts make no sound.</summary>
        public bool Muted { get; private set; }

        /// <summary>Server: the light is switched on. It shines only while the device runs.</summary>
        public bool LightOn { get; private set; }

        /// <summary>Server: an index into <see cref="ComputerLightColours"/>.</summary>
        public int LightColour { get; private set; }

        /// <summary>
        /// The card it goes by: the one in it, which is who the device belongs to; at a station computer without one, that of
        /// whoever works it (/tg/ <c>computer.stored_id || user.get_idcard()</c>). Null for neither.
        /// </summary>
        public IDCard Card
        {
            get
            {
                IDCard inserted = Slots.ItemIn(DeviceSlotKind.Card) as IDCard;
                return inserted != null ? inserted : _worn;
            }
        }

        /// <summary>Server: <see cref="Card"/> isn't in the device: its holder has it on them.</summary>
        public bool CardIsWorn => _worn != null && Slots.ItemIn(DeviceSlotKind.Card) == null;

        /// <summary>Server: what its <see cref="Card"/> opens.</summary>
        public AccessMask Access =>
            Card != null && SubSystems.TryGet(out IdAccessSubSystem ids) && ids.TryGetRecord(Card.BoundRecordId, out CrewRecord record)
                ? record.Access
                : AccessMask.None;

        /// <summary>0–100, or null without a cell.</summary>
        public int? Charge => Slots.Cell != null ? Slots.Cell.Percent : null;

        /// <summary>Part of the station: it runs on the room's power and is always on the network.</summary>
        public bool IsWired => _kind == ComputerKinds.Computer;

        public bool HasSignal => IsWired || StationNetwork.HasSignalAt(transform.position);

        private bool HasPower => IsWired
            ? PowerGate.IsPowered(_mains ??= GetComponent<IPowerConsumer>(), NullConsumerPolicy.Allow)
            : Slots.Cell != null && Slots.Cell.StoredEnergyKwh >= ComputerPower.Kwh(ComputerPower.BaseWatts, BillingSeconds);

        public override void OnStartServer()
        {
            base.OnStartServer();
            foreach (ComputerAppDefinition app in ComputerAppCatalog.ComingWith(_kind))
            {
                ServerInstall(app);
            }

            foreach (ComputerAppDefinition app in _jobApps)
            {
                ServerInstall(app);
            }

            Watch(DeviceSlotKind.Card, true);
            Watch(DeviceSlotKind.Cell, true);
            Watch(DeviceSlotKind.Disk, true);
        }

        public override void OnStopServer()
        {
            Watch(DeviceSlotKind.Card, false);
            Watch(DeviceSlotKind.Cell, false);
            Watch(DeviceSlotKind.Disk, false);
            StopClock();
            foreach (ComputerApp app in _apps.Values)
            {
                app.Detach();
            }

            _apps.Clear();
            _user = null;
            _worn = null;
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _shine.OnChange += HandleShineChanged;
            ShowLight();
        }

        public override void OnStopClient()
        {
            _shine.OnChange -= HandleShineChanged;
            base.OnStopClient();
        }

        /// <summary>Server: whether an installed app has something new in it.</summary>
        public bool HasNews(string id) => _apps.TryGetValue(id, out ComputerApp app) && app.HasNews;

        /// <summary>Server: the installed app of this type, for a system that has to reach one; false when it isn't on this device.</summary>
        public bool TryGetApp<TApp>(out TApp found)
            where TApp : ComputerApp
        {
            foreach (ComputerApp app in _apps.Values)
            {
                if (app is TApp match)
                {
                    found = match;
                    return true;
                }
            }

            found = null;
            return false;
        }

        /// <summary>Server: puts an app on the device. It doesn't ask for access or a signal: that is the way of getting it, not the device.</summary>
        public ComputerInstallRefusal ServerInstall(ComputerAppDefinition definition)
        {
            if (this.RefuseOnClient()) return ComputerInstallRefusal.NotForThisDevice;
            ComputerApp app = ComputerAppHalves<ComputerApp>.Create(definition.Id);
            if (app == null)
            {
                Debug.LogError($"The app '{definition.Id}' has no server half.", this);
                return ComputerInstallRefusal.NotForThisDevice;
            }

            ComputerInstallRefusal refusal = Storage.Install(definition);
            if (refusal == ComputerInstallRefusal.None)
            {
                _apps[definition.Id] = app;
                app.Attach(this);
                ServerChanged();
            }

            return refusal;
        }

        /// <summary>Server: takes an app off, with everything it kept. False when it isn't there or is part of the system.</summary>
        public bool ServerRemove(string id)
        {
            if (this.RefuseOnClient()) return false;
            if (OpenAppId == id && Storage.Find(id) is { IsSystem: false })
            {
                ServerGoHome();
            }

            if (!Storage.Remove(id))
            {
                return false;
            }

            if (_apps.Remove(id, out ComputerApp app))
            {
                app.Detach();
            }

            ServerChanged();
            return true;
        }

        /// <summary>Server: puts an app on the screen. False when it isn't installed, the card may not run it, or the device is off.</summary>
        public bool ServerOpenApp(string id)
        {
            if (this.RefuseOnClient()) return false;
            ComputerAppDefinition definition = Storage.Find(id);
            if (!IsOn || definition == null || !ComputerAppAccess.MayRun(definition, Access))
            {
                return false;
            }

            if (_openApp == definition)
            {
                return true;
            }

            BringUp(definition);
            return true;
        }

        /// <summary>Server: back to the home page.</summary>
        public void ServerGoHome()
        {
            if (this.RefuseOnClient()) return;
            if (_openApp == null)
            {
                return;
            }

            BringUp(null);
        }

        /// <summary>Server: something done in <paramref name="appId"/>. Dropped unless that is the open app and it takes text that long.</summary>
        public void ServerInput(string appId, in ComputerInput input)
        {
            if (this.RefuseOnClient()) return;
            ReadWornCard();
            ComputerApp app = OpenApp;
            if (IsOn && app != null && OpenAppId == appId && CanWork(_openApp) && input.Text.Length <= app.MaxTextLength)
            {
                app.Input(input);
            }
        }

        /// <summary>Server: who works a station computer now, so it can go by the card they have on them; null when they are done.</summary>
        public void ServerSetUser(HumanInventory user)
        {
            if (this.RefuseOnClient()) return;
            _user = user;
            ReadWornCard();
        }

        /// <summary>Server: someone uses it. False when it has no power: its cell is flat or missing, or the room's is off.</summary>
        public bool ServerTurnOn()
        {
            if (this.RefuseOnClient()) return false;
            if (IsOn || !HasPower)
            {
                return IsOn;
            }

            IsOn = true;
            StartClock();
            ShowShine();
            if (!ServerOpenApp(StartApp))
            {
                ServerChanged();
            }

            return true;
        }

        /// <summary>Server: off, to save its charge, and whoever has it open is sent away. Using it turns it on.</summary>
        public void ServerShutDown()
        {
            if (this.RefuseOnClient()) return;
            GoDark();
            ShutDown?.Invoke();
        }

        public void ServerSetTheme(int theme)
        {
            if (this.RefuseOnClient()) return;
            if (ComputerThemes.TryGet(theme, out _))
            {
                Theme = theme;
                ServerChanged();
            }
        }

        public void ServerSetMuted(bool muted)
        {
            if (this.RefuseOnClient()) return;
            Muted = muted;
            ServerChanged();
        }

        public void ServerSetLight(bool on, int colour)
        {
            if (this.RefuseOnClient()) return;
            if (!ComputerLightColours.Has(colour))
            {
                return;
            }

            LightOn = on;
            LightColour = colour;
            ShowShine();
            ServerChanged();
        }

        /// <summary>Server: whether the app has all it needs to work here: a signal, if it needs one.</summary>
        public bool CanWork(ComputerAppDefinition app) => !app.NeedsNetwork || HasSignal;

        /// <summary>Server: whoever has it in a hand, a pocket or the ID slot; not when it is in a bag.</summary>
        public bool TryGetHolder(out HumanInventory holder)
        {
            AttachedContainer place = TryGetComponent(out Item item) ? item.Container : null;
            holder = place != null && place.GetComponentInParent<Item>() == null ? place.GetComponentInParent<HumanInventory>() : null;
            return holder != null;
        }

        /// <summary>Server: an app has something to tell whoever is near it, also when the device is switched off. Silent when muted or flat.</summary>
        public void ServerAlert()
        {
            if (this.RefuseOnClient()) return;
            if (HasPower && !Muted)
            {
                DeviceAudio.ServerPlayAlert(this);
            }
        }

        /// <summary>Server: the screen has something new to show.</summary>
        public void ServerChanged() => Changed?.Invoke();

        /// <summary>Server: the device runs for <paramref name="seconds"/>, and goes dark when its cell can't pay for them or the room's power is off.</summary>
        public void ServerRun(float seconds)
        {
            if (this.RefuseOnClient()) return;
            if (!IsOn)
            {
                return;
            }

            if (!(IsWired ? HasPower : Bill(seconds)))
            {
                GoDark();
                return;
            }

            ReadWornCard();
            _running.Clear();
            _running.AddRange(_apps.Values);
            foreach (ComputerApp app in _running)
            {
                app.Run(seconds);
            }
        }

        /// <summary>Takes what <paramref name="seconds"/> cost from the cell; false when it can't pay, which empties it.</summary>
        private bool Bill(float seconds)
        {
            PowerCellItem cell = Slots.Cell;
            if (cell == null)
            {
                return false;
            }

            int before = cell.Percent;
            if (!cell.ServerTryUse(ComputerPower.Kwh(ComputerPower.Watts(LightOn, _openApp), seconds)))
            {
                cell.ServerSetStoredEnergyKwh(0f);
                return false;
            }

            if (cell.Percent != before)
            {
                ServerChanged();
            }

            return true;
        }

        /// <summary>Puts an app on the screen, from its first page; the home page for null.</summary>
        private void BringUp(ComputerAppDefinition app)
        {
            OpenApp?.OnClosed();
            _openApp = app;
            Opening++;
            OpenApp?.OnOpened();
            ServerChanged();
        }

        private void GoDark()
        {
            if (!IsOn)
            {
                return;
            }

            ServerGoHome();
            IsOn = false;
            StopClock();
            foreach (ComputerApp app in _apps.Values)
            {
                app.OnWentDark();
            }

            ShowShine();
            ServerChanged();
        }

        private void HandleSlotChanged(AttachedContainer container, Item oldItem, Item newItem, ContainerChangeType type)
        {
            if (IsOn && !IsWired && Slots.Cell == null)
            {
                GoDark();
                return;
            }

            _worn = FindWornCard();
            ShowCard(container == Slots.Slot(DeviceSlotKind.Card));
        }

        /// <summary>The one working it may have put their card away, or taken another.</summary>
        private void ReadWornCard()
        {
            IDCard now = FindWornCard();
            if (now != _worn)
            {
                _worn = now;
                ShowCard(true);
            }
        }

        private IDCard FindWornCard() =>
            IsWired && _user != null && Slots.ItemIn(DeviceSlotKind.Card) == null
                && AccessCredentialResolver.TryResolveBoundRecord(_user, out _, out IDCard card)
                ? card
                : null;

        private void ShowCard(bool changed)
        {
            // Another card may not run what is open.
            if (_openApp != null && !ComputerAppAccess.MayRun(_openApp, Access))
            {
                ServerGoHome();
            }
            else if (changed && OpenApp is { IsTheCards: true })
            {
                // Somebody else is at it now, and a swap never leaves the slot empty for the screen to see.
                BringUp(_openApp);
            }

            ServerChanged();
        }

        private void Watch(DeviceSlotKind kind, bool on)
        {
            AttachedContainer slot = Slots.Slot(kind);
            if (slot == null)
            {
                return;
            }

            slot.OnContentsChanged -= HandleSlotChanged;
            if (on)
            {
                slot.OnContentsChanged += HandleSlotChanged;
            }
        }

        private void StartClock()
        {
            if (_clock == null && SubSystems.TryGet(out _clock))
            {
                _unbilledSeconds = 0f;
                _clock.OnTick += HandleTick;
            }
        }

        private void StopClock()
        {
            if (_clock != null)
            {
                _clock.OnTick -= HandleTick;
                _clock = null;
            }
        }

        private void HandleTick()
        {
            _unbilledSeconds += _clock.TickSeconds;
            if (_unbilledSeconds >= BillingSeconds)
            {
                float seconds = _unbilledSeconds;
                _unbilledSeconds = 0f;
                ServerRun(seconds);
            }
        }

        private void ShowShine() => _shine.Value = IsOn && LightOn ? (byte)(LightColour + 1) : (byte)0;

        private void HandleShineChanged(byte before, byte now, bool asServer)
        {
            if (!asServer)
            {
                ShowLight();
            }
        }

        private void ShowLight()
        {
            if (_light != null)
            {
                _light.Show(_shine.Value > 0, ComputerLightColours.At(_shine.Value - 1));
            }
        }
    }
}
