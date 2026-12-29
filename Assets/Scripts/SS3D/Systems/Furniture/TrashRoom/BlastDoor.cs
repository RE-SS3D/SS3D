using System;
using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Electricity;
using SS3D.Systems.Furniture.Disposal;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// The blast door (/tg/ <c>machinery/door/poddoor</c>, design disposal.md "The trash room"): two heavy leaves that part for
    /// a button or a launch console with their link number and for nothing else. It holds the air while shut, waits for nobody
    /// and crushes whoever is under it. Without power a crowbar opens it.
    /// </summary>
    [RequireComponent(typeof(MachineLink))]
    public sealed class BlastDoor : InteractionTargetNetworkBehaviour, IDynamicTileOccupant, IEditableSetup
    {
        /// <summary>/tg/ lets things through half a second into its opening.</summary>
        private const float ClearSeconds = 0.5f;

        /// <summary>/tg/ <c>animation_length(DOOR_OPENING_ANIMATION)</c>.</summary>
        internal const float MoveSeconds = 1.1f;

        /// <summary>How far each leaf slides, metres.</summary>
        private const float Travel = 0.42f;

        [SerializeField] private BasicPowerConsumer _power;
        [SerializeField] private BoxCollider _blocker;
        [SerializeField] private Transform _leftLeaf;
        [SerializeField] private Transform _rightLeaf;

        private readonly SyncVar<bool> _open = new();
        private readonly SyncVar<uint> _openedTick = new();
        private readonly AirlockDoorway _doorway = new();

        // Where the leaves are drawn, 0 shut to 1 open; negative until first shown.
        private float _shown = -1f;
        private DoorwayHold _hold;
        private IInteraction[] _interactions;
        private bool _setUpOpen;
        private int _sealsFor;

        string IPersistentSetup.SetupKey => "blastdoor";

        string IEditableSetup.SetupTitle => "Blast door";

        public bool IsOpen => _open.Value;

        /// <summary>Server: the link number whose launches shut this door while they last (<see cref="LaunchSequence"/>); 0 is none.</summary>
        public int SealsFor => _sealsFor;

        protected override void OnAwake()
        {
            base.OnAwake();
            _open.OnChange += HandleOpenChanged;
        }

        protected override void OnEnabled()
        {
            base.OnEnabled();
            SceneRegistry<BlastDoor>.Register(this);
        }

        protected override void OnDisabled()
        {
            SceneRegistry<BlastDoor>.Unregister(this);
            base.OnDisabled();
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _shown = IsOpen ? 1f : 0f;
            Pose();
            Settle();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _open.Value = _setUpOpen;
        }

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new MachineToolVerb("pry", 35, InteractionIconLookup.Open, () => "Pry open", ServerPry,
                    held => !IsOpen && _power.PowerStatus != PowerStatus.Powered
                        && ConstructionTool.Is(held.Source as Item, ConstructionToolKind.Crowbar)),
            };

        /// <summary>Server: opens or shuts it.</summary>
        public void ServerSetOpen(bool open)
        {
            if (this.RefuseOnClient()) return;
            if (open == _open.Value)
            {
                return;
            }

            if (open)
            {
                _openedTick.Value = TimeManager.Tick;
            }
            else if (_doorway.Scan(_blocker, safetiesOn: false) == DoorwayClose.Crush)
            {
                _doorway.ServerCrush(NetworkObject, transform.position, new HashSet<HumanInventory>());
            }

            _open.Value = open;
            DisposalEffects.Play(TrashRoomAudioTrackIds.BlastDoor, transform.position);
        }

        string IPersistentSetup.CaptureSetup()
        {
            DoorSetup setup = Describe();
            return setup.open || setup.sealsFor != 0 ? JsonUtility.ToJson(setup) : null;
        }

        void IPersistentSetup.RestoreSetup(string json) =>
            Set(string.IsNullOrEmpty(json) ? new DoorSetup() : JsonUtility.FromJson<DoorSetup>(json));

        object IEditableSetup.DescribeSetup() => Describe();

        bool IEditableSetup.ShowsSetupField(string field) => true;

        void IEditableSetup.ApplyEditedSetup(object setup) => Set((DoorSetup)setup);

        /// <summary>As it was set up, not as a launch or a crowbar has it now: a map saved then would start open to space.</summary>
        private DoorSetup Describe() => new() { open = _setUpOpen, sealsFor = _sealsFor };

        private void Set(DoorSetup setup)
        {
            bool moves = setup.open != _setUpOpen;
            _setUpOpen = setup.open;
            _sealsFor = Mathf.Clamp(setup.sealsFor, 0, MachineLink.Highest);
            if (moves && IsSpawned && IsServerInitialized)
            {
                ServerSetOpen(setup.open);
            }
        }

        private void ServerPry(InteractionEvent interactionEvent)
        {
            ConstructionToolAudio.ServerPlayCrowbar(transform.position);
            ServerSetOpen(true);
        }

        private void HandleOpenChanged(bool previous, bool next, bool asServer)
        {
            // The spawn's copy comes before the start callback, which shows it without the motion.
            if (_shown >= 0f)
            {
                Settle();
            }

            DoorwayHold.Note(ref _hold, this, next, () => _openedTick.Value, ClearSeconds,
                () => DoorwayHold.BuildBox(transform, _blocker.center, _blocker.size, _blocker.gameObject.layer, _blocker.transform));
        }

        /// <summary>Solid or not at once; a remote owner's step keeps it solid until the leaves have parted for them.</summary>
        private void Settle()
        {
            _blocker.gameObject.SetActive(!IsOpen);
            TileMaps.NotifyTileStateChanged(TileMaps.TileOf(transform));
        }

        private void Update()
        {
            float target = IsOpen ? 1f : 0f;
            if (_shown >= 0f && _shown != target)
            {
                _shown = Mathf.MoveTowards(_shown, target, Time.deltaTime / MoveSeconds);
                Pose();
            }
        }

        private void Pose()
        {
            float eased = Mathf.SmoothStep(0f, 1f, _shown);
            _leftLeaf.localPosition = new Vector3(-Travel * eased, 0f, 0f);
            _rightLeaf.localPosition = new Vector3(Travel * eased, 0f, 0f);
        }

        [Serializable]
        private sealed class DoorSetup
        {
            [SetupField("Starts open")]
            public bool open;

            [SetupField("Shuts for launches of link", Min = 0, Max = MachineLink.Highest)]
            public int sealsFor;
        }
    }
}
