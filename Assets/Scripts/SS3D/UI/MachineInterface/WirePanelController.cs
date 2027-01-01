using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Roles;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// The wire panel behind a machine's maintenance hatch (UI bible card "wire-panel"). With the hatch open, wirecutters
    /// or a multitool on the machine (or a hand, from the menu) open it; it closes when the hatch is screwed shut or the
    /// viewer walks off. The wires themselves live in <see cref="MachineWiring"/>; this shows them to each viewer, with
    /// the tool in their hand, their gloves, and the wire names if they know this wiring (an Engineer, for airlocks and APCs).
    /// </summary>
    [RequireComponent(typeof(MachineWiring))]
    public sealed class WirePanelController : MachineInterfaceBehaviour
    {
        /// <summary>
        /// A shock that gets through throws you off the panel: it closes this long after, so the arc and the red flash
        /// still play on the panel first.
        /// </summary>
        public const float ShockCloseSeconds = 0.45f;

        /// <summary>The role that knows airlock and APC wiring by sight (/tg/ TRAIT_KNOW_ENGI_WIRES).</summary>
        public const string EngineerRole = "Engineer";

        private struct ViewerNote
        {
            public int SaySequence;
            public string Say;
            public int ZapSequence;
            public bool ZapHurt;
            public sbyte ZapWire;
            public byte ZapAt;
        }

        [SerializeField]
        private string _title = "Airlock";

        [SerializeField]
        [Tooltip("Device kind shown after the room name, e.g. \"Engineering Bay 3 — Airlock\".")]
        private string _deviceKind = "Airlock";

        private readonly Dictionary<NetworkConnection, ViewerNote> _notes = new();
        private readonly List<NetworkConnection> _viewerScratch = new();
        private readonly Dictionary<NetworkConnection, float> _shockCloseAt = new();
        private MachineWiring _wiring;
        private WorkWiresInteraction _work;
        private IInteraction[] _interactions;

        public override string InterfaceId => MachineInterfaceIds.WirePanel;

        /// <summary>Wires are worked by a hand on them through an open hatch; a ghost watching gets the machine's own screen instead.</summary>
        public override bool GhostsMayView => false;

        /// <summary>
        /// Looked up on first use, not in Awake: the map spawns placed machines before their Awake has run, so
        /// OnStartServer can come first.
        /// </summary>
        public MachineWiring Wiring => _wiring != null ? _wiring : _wiring = GetComponent<MachineWiring>();

        public override void OnStartServer()
        {
            base.OnStartServer();
            Wiring.ServerChanged += HandleWiringChanged;
        }

        public override void OnStopServer()
        {
            Wiring.ServerChanged -= HandleWiringChanged;
            _notes.Clear();
            _shockCloseAt.Clear();
            base.OnStopServer();
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            _work ??= new WorkWiresInteraction(this);
            _interactions ??= new IInteraction[] { _work };
            return _interactions;
        }

        // The wires are worked by hand: cutting a machine's power must not lock its own wire panel.
        public override bool ScreenPowered => true;

        protected override bool ApplyControl(byte controlId, bool value) => false;

        /// <summary>A live panel shocks the hand reaching into it (/tg/ wires interact on an electrified machine).</summary>
        protected override bool ServerAllowOpen(InteractionEvent interactionEvent)
        {
            if (Wiring.Panel == null || !Wiring.Panel.IsOpen)
            {
                return false;
            }

            if (!Wiring.IsLive)
            {
                return true;
            }

            Entity entity = interactionEvent.Source?.GetActorComponent<Entity>();
            return Electrocution.ServerShock(entity, Electrocution.SelectedSide(entity), NetworkObject) != ShockOutcome.Shocked;
        }

        /// <summary>
        /// Cut, mend, pulse or pluck. The value packs the wire index (low byte) and where along it the click landed
        /// (next byte, 0 top to 255 bottom).
        /// </summary>
        protected override bool ApplyActionControl(byte controlId, int value)
        {
            NetworkConnection conn = LastControlConnection;
            if (!TryGetViewerEntity(conn, out Entity entity) || !InReach(entity) || Wiring.Panel == null || !Wiring.Panel.IsOpen)
            {
                return false;
            }

            WireVerb verb = controlId switch
            {
                MachineInterfaceControlIds.WirePanel.Cut => WireVerb.Cut,
                MachineInterfaceControlIds.WirePanel.Mend => WireVerb.Mend,
                MachineInterfaceControlIds.WirePanel.Pulse => WireVerb.Pulse,
                _ => WireVerb.Pluck,
            };
            int wire = value & 0xFF;
            byte at = (byte)((value >> 8) & 0xFF);

            WirePanelTool tool = HeldTool(entity);
            if (verb == WireVerb.Cut && tool != WirePanelTool.Wirecutters)
            {
                Say(conn, "You need wirecutters to cut a wire.");
                RefreshAllViewers();
                return false;
            }

            if (verb == WireVerb.Pulse && tool != WirePanelTool.Multitool)
            {
                Say(conn, "You need a multitool to pulse a wire.");
                RefreshAllViewers();
                return false;
            }

            WireActResult result = Wiring.ServerAct(entity, verb, wire);
            if (!string.IsNullOrEmpty(result.Message))
            {
                Say(conn, result.Message);
            }

            if (result.Shock != ShockOutcome.None)
            {
                ViewerNote note = NoteFor(conn);
                note.ZapSequence++;
                note.ZapHurt = result.Shock == ShockOutcome.Shocked;
                note.ZapWire = (sbyte)wire;
                note.ZapAt = at;
                _notes[conn] = note;
                if (note.ZapHurt)
                {
                    _shockCloseAt[conn] = Time.time + ShockCloseSeconds;
                }
            }

            if (result.Done)
            {
                PlayToolSound(verb);
            }

            RefreshAllViewers();
            return result.Done;
        }

        /// <summary>Closes the panel for anyone who walked off, lost their body, was shocked, or whose hatch was screwed shut.</summary>
        protected override void OnInterfaceTick()
        {
            _viewerScratch.Clear();
            _viewerScratch.AddRange(Viewers);
            bool open = Wiring.Panel != null && Wiring.Panel.IsOpen;
            foreach (NetworkConnection conn in _viewerScratch)
            {
                bool shocked = _shockCloseAt.TryGetValue(conn, out float closeAt) && Time.time >= closeAt;
                if (shocked || !open || !TryGetViewerEntity(conn, out Entity entity) || !InReach(entity))
                {
                    CloseFor(conn);
                }
            }

            base.OnInterfaceTick();
        }

        protected override void SendOpenToViewer(NetworkConnection conn)
        {
            TargetOpenInterface(conn, BuildSnapshot(conn));
        }

        protected override void SendRefreshToViewer(NetworkConnection conn)
        {
            TargetRefreshInterface(conn, BuildSnapshot(conn));
        }

        [TargetRpc(RunLocally = true)]
        private void TargetOpenInterface(NetworkConnection conn, WirePanelSnapshot snapshot)
        {
            DispatchClientOpen(conn, snapshot);
        }

        [TargetRpc(RunLocally = true)]
        private void TargetRefreshInterface(NetworkConnection conn, WirePanelSnapshot snapshot)
        {
            DispatchClientRefresh(conn, snapshot);
        }

        private WirePanelSnapshot BuildSnapshot(NetworkConnection conn)
        {
            TryGetViewerEntity(conn, out Entity entity);
            bool known = KnowsWiring(conn);
            IReadOnlyList<WireSpec> specs = WireSets.For(Wiring.Kind);
            WireScheme scheme = Wiring.Scheme;

            WirePanelWireSnapshot[] wires = new WirePanelWireSnapshot[specs.Count];
            for (int i = 0; i < specs.Count; i++)
            {
                wires[i] = new WirePanelWireSnapshot
                {
                    Colour = scheme.Colours[i],
                    Top = scheme.Top[i],
                    Bottom = scheme.Bottom[i],
                    Cut = Wiring.IsCut(i),
                    Name = known ? specs[i].Name : string.Empty,
                };
            }

            IReadOnlyList<string> labels = WireSets.LampLabels(Wiring.Kind);
            WireLampTone[] tones = Wiring.Lamps();
            string[] lampLabels = new string[labels.Count];
            byte[] lampTones = new byte[labels.Count];
            for (int i = 0; i < labels.Count; i++)
            {
                lampLabels[i] = labels[i];
                lampTones[i] = i < tones.Length ? (byte)tones[i] : (byte)0;
            }

            ViewerNote note = NoteFor(conn);
            return new WirePanelSnapshot
            {
                MachineObjectId = NetworkObject.ObjectId,
                InterfaceId = InterfaceId,
                Kind = (byte)Wiring.Kind,
                Title = _title,
                Subtitle = MachineAreaLabel.ComposeForDevice(this, _deviceKind),
                StateLine = Wiring.StateLine(),
                HeldTool = (byte)HeldTool(entity),
                Insulated = Electrocution.IsInsulated(entity),
                KnownReason = known ? "You know this wiring" : string.Empty,
                Live = Wiring.IsLive,
                Wires = wires,
                LampLabels = lampLabels,
                LampTones = lampTones,
                SaySequence = note.SaySequence,
                SayText = note.Say ?? string.Empty,
                ZapSequence = note.ZapSequence,
                ZapHurt = note.ZapHurt,
                ZapWire = note.ZapWire,
                ZapAt = note.ZapAt,
            };
        }

        private void HandleWiringChanged()
        {
            if (Wiring.Panel == null || !Wiring.Panel.IsOpen)
            {
                _viewerScratch.Clear();
                _viewerScratch.AddRange(Viewers);
                foreach (NetworkConnection conn in _viewerScratch)
                {
                    CloseFor(conn);
                }

                return;
            }

            RefreshAllViewers();
        }

        private void CloseFor(NetworkConnection conn)
        {
            _notes.Remove(conn);
            _shockCloseAt.Remove(conn);
            ServerCloseForViewer(conn);
        }

        private ViewerNote NoteFor(NetworkConnection conn)
        {
            return conn != null && _notes.TryGetValue(conn, out ViewerNote note) ? note : new ViewerNote { ZapWire = -1 };
        }

        private void Say(NetworkConnection conn, string text)
        {
            if (conn == null)
            {
                return;
            }

            ViewerNote note = NoteFor(conn);
            note.SaySequence++;
            note.Say = text;
            _notes[conn] = note;
        }

        /// <summary>
        /// The viewer can still reach the machine: their selected hand, from the shoulder, to its nearest edge, within the
        /// hand's reach: the same reach that opened the panel and that keeps a container open
        /// (<see cref="Hand.CanInteract(GameObject)"/>).
        /// </summary>
        private bool InReach(Entity entity)
        {
            return entity != null && entity.TryGetHumanInventory(out HumanInventory inventory) && inventory.Hands != null
                && inventory.Hands.SelectedHand != null && inventory.Hands.SelectedHand.CanInteract(gameObject);
        }

        /// <summary>/tg/: engineers know airlock and APC wiring by sight. Nobody knows a vending machine's by trade.</summary>
        private bool KnowsWiring(NetworkConnection conn)
        {
            if (Wiring.Kind is not (WireKind.Airlock or WireKind.Apc) || conn == null
                || !SubSystems.TryGet(out PlayerSubSystem players) || !SubSystems.TryGet(out RoleSubSystem roles))
            {
                return false;
            }

            Player player = players.GetPlayer(conn);
            return player != null && roles.TryGetRole(player, out RoleData role) && role != null && role.Name == EngineerRole;
        }

        private void PlayToolSound(WireVerb verb)
        {
            string sound = verb switch
            {
                WireVerb.Cut or WireVerb.Mend => WirePanelAudioTrackIds.Cut,
                WireVerb.Pulse => WirePanelAudioTrackIds.Pulse,
                _ => null,
            };

            if (sound != null && SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, sound, transform.position, NetworkObject, false, verb == WireVerb.Pulse ? 0.35f : 0.7f, SoundPitch.Vary(), 1f, 6f);
            }
        }

        private static bool TryGetViewerEntity(NetworkConnection conn, out Entity entity)
        {
            entity = null;
            return conn != null && conn.IsValid && SubSystems.TryGet(out EntitySubSystem entities)
                && entities.TryGetSpawnedEntity(conn, out entity) && entity != null;
        }

        private static WirePanelTool HeldTool(Entity entity)
        {
            if (entity == null || !entity.TryGetHumanInventory(out HumanInventory inventory) || inventory.Hands == null
                || inventory.Hands.SelectedHand == null)
            {
                return WirePanelTool.Hand;
            }

            Item item = inventory.Hands.SelectedHand.ItemInHand;
            if (item == null)
            {
                return WirePanelTool.Hand;
            }

            string id = item.Asset != null ? item.Asset.Id : null;
            return id == Items.Wirecutters ? WirePanelTool.Wirecutters
                : id == Items.Multitool ? WirePanelTool.Multitool
                : WirePanelTool.Other;
        }

        /// <summary>
        /// "Work the wires": first choice with wirecutters or a multitool in hand while the hatch is open, and in the
        /// menu (below opening or closing the door) with an empty hand. A door with no power has no open or close to
        /// offer, so there the wires come first even by hand.
        /// </summary>
        private sealed class WorkWiresInteraction : IUseInteraction
        {
            private readonly WirePanelController _controller;

            public WorkWiresInteraction(WirePanelController controller)
            {
                _controller = controller;
            }

            public int Priority { get; private set; } = 20;

            public string GetName(InteractionEvent interactionEvent) => "Work the wires";

            public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.MachineInterface;

            public bool CanInteract(InteractionEvent interactionEvent)
            {
                MaintenancePanel panel = _controller.Wiring != null ? _controller.Wiring.Panel : null;
                if (panel == null || !panel.IsOpen || !InteractionExtensions.RangeCheck(interactionEvent))
                {
                    return false;
                }

                bool tool = MaintenancePanel.IsHolding(interactionEvent, Items.Wirecutters) || MaintenancePanel.IsHolding(interactionEvent, Items.Multitool);
                // With a hand it's only in the menu: opening or closing the door (15 / 30) stays the default.
                Priority = tool ? 70 : 5;
                return tool || interactionEvent.Source is Hand;
            }

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                _controller.ServerHandleOpenRequest(interactionEvent);
                return false;
            }
        }
    }
}
