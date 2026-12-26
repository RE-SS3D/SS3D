using System.Linq;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Systems.Firefighting
{
    /// <summary>
    /// The wall cabinet a fire extinguisher hangs in (/tg/ <c>/obj/structure/extinguisher_cabinet</c>). A click opens and
    /// shuts its door, as a locker's; with it open, a click on the extinguisher takes it, and a held one goes back in through
    /// the open front. A click on the swung-out door always shuts it, whatever is held. A broken cabinet's door hangs open for good.
    /// </summary>
    public sealed class ExtinguisherCabinet : InteractionTargetNetworkBehaviour
    {
        private const float DoorDegreesPerSecond = 360f;

        /// <summary>How far off the door leaf a click still counts as on it (m): the peers' doors may be mid-swing.</summary>
        private const float DoorTolerance = 0.03f;

        [SerializeField]
        private AttachedContainer _container;

        [SerializeField]
        private Transform _door;

        [SerializeField]
        private float _openAngle = 110f;

        /// <summary>The door leaf as a trigger, only so a click lands on it: it swings clear of the cabinet's own collider.</summary>
        [SerializeField]
        private Collider _doorLeaf;

        private readonly SyncVar<bool> _open = new();

        private IInteraction[] _interactions;
        private IBreakable _casing;
        private Quaternion _shutPose;
        private bool _posed;
        private SleepingUpdate _swinging;

        public bool IsOpen => _open.Value;

        /// <summary>What hangs in it, or null.</summary>
        public Item Stored => _container.Items.FirstOrDefault();

        private bool IsBroken => _casing != null && _casing.IsBroken;

        /// <summary>A broken cabinet's door can't be shut.</summary>
        public bool CanWorkDoor => !IsBroken || !_open.Value;

        public override IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent) =>
            _interactions ??= new IInteraction[]
            {
                new CabinetStoreInteraction(this), new CabinetDoorInteraction(this),
            };

        public void ServerSetOpen(bool open)
        {
            if (this.RefuseOnClient()) return;
            if (_open.Value == open || (IsBroken && !open))
                return;

            _open.Value = open;
            if (SubSystems.TryGet(out AudioSubSystem audio))
                audio.PlayAudioSource(AudioType.Sfx, FirefightingAudioTrackIds.Click, transform.position, NetworkObject, false, 0.4f, SoundPitch.Vary(), 1f, 10f);
        }

        /// <summary>Whether a click at <paramref name="point"/> is on the swung-out door rather than the cabinet.</summary>
        public bool IsOnOpenDoor(Vector3 point) =>
            _open.Value && _doorLeaf != null && (_doorLeaf.ClosestPoint(point) - point).sqrMagnitude < DoorTolerance * DoorTolerance;

        public bool ServerStore(Item item)
        {
            if (this.RefuseOnClient()) return false;
            if (!CanStore(item))
                return false;

            AttachedContainer from = item.Container;
            if (from != null)
                from.RemoveItem(item);

            return _container.AddItem(item);
        }

        public bool CanStore(Item item) =>
            item != null && _open.Value && _container.Empty && item.TryGetComponent(out FireExtinguisher _) && _container.CanContainItem(item);

        protected override void OnAwake()
        {
            base.OnAwake();
            TryGetComponent(out _casing);
            _shutPose = _door.localRotation;
            _swinging = SleepingUpdate.On(gameObject, SwingDoor);
            _open.OnChange += (_, _, _) => _swinging.Wake();
            if (_casing != null)
                _casing.OnBrokenChanged += _ => ServerHangOpenIfBroken();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerHangOpenIfBroken();
            _swinging.Wake();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            _swinging.Wake();
        }

        private void ServerHangOpenIfBroken()
        {
            if (IsServerInitialized && IsBroken && !_open.Value)
                ServerSetOpen(true);
        }

        /// <summary>Turns the door toward open or shut; done once it is there.</summary>
        private bool SwingDoor()
        {
            Quaternion target = _open.Value ? _shutPose * Quaternion.Euler(0f, _openAngle, 0f) : _shutPose;
            // The first look is already where it should be: no swing for a late joiner.
            _door.localRotation = _posed
                ? Quaternion.RotateTowards(_door.localRotation, target, DoorDegreesPerSecond * Time.deltaTime)
                : target;
            _posed = _posed || IsSpawned;
            return Quaternion.Angle(_door.localRotation, target) > 0f;
        }
    }
}
