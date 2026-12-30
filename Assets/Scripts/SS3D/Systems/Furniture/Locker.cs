using Coimbra;
using DG.Tweening;
using FishNet.CodeGenerating;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using JetBrains.Annotations;
using SS3D.Core.Behaviours;
using SS3D.Attributes;
using SS3D.Data.Persistence;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Furniture.LockerHiding;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Interactions;
using SS3D.Systems.Selection;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using SS3D.Core;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Station locker: door open/close + optional ID lock. Storage UI is gated on the door —
    /// view/store only while open; closing the door closes any open storage panels. The door itself is
    /// <see cref="LockerDoor"/>, what is solid <see cref="LockerWalls"/>, what lies inside <see cref="LockerContents"/> and whoever
    /// is shut in it <see cref="LockerOccupants"/>, whose synced state is here as only the prefab can hold a networked component.
    /// </summary>
    [RequireComponent(typeof(Selectable))]
    public class Locker : NetworkActor, IInteractionTarget, IStorageAccessGate, IEditableSetup, IUseTarget, IPointedAtTarget
    {
        private static readonly int ColorPropertyIndex = Shader.PropertyToID("_Color");

        public readonly SyncVar<bool> IsLocked = new();

        public readonly SyncVar<bool> IsOpen = new();

        /// <summary>The value of <see cref="ForcedBy"/> while nobody is at the door.</summary>
        internal const int Nobody = -1;

        /// <summary>
        /// Who is shut in, by object id: a late joiner may hear of the locker before the bodies. Only
        /// <see cref="LockerOccupants"/> changes it.
        /// </summary>
        internal readonly SyncList<int> Occupants = new();

        /// <summary>Which of them is breaking out, by object id, or <see cref="Nobody"/>.</summary>
        internal readonly SyncVar<int> ForcedBy = new(Nobody);

        [FormerlySerializedAs("_lockable")]
        [SerializeField]
        [AllowMutableSyncType]
        [Header("Define if the locker is lockable")]
        public SyncVar<bool> Lockable = new();

        [SerializeField]
        [AllowMutableSyncType]
        [Header("Optional")]
        private SyncVar<IDPermission> permissionToUnlock = new();

        [SerializeField] private ulong _requiredAccessBits;

        internal bool HasLockPermission(InteractionEvent interactionEvent) =>
            _requiredAccessBits == 0
                ? InteractionPermission.HasPermission(interactionEvent, permissionToUnlock.Value)
                : InteractionPermission.HasPermission(interactionEvent, new AccessMask(_requiredAccessBits));

        [CanBeNull]
        [Header("Optional")]
        public GameObject LockLight;

        private Material _lightMaterial;

        private LockerDoor _swing;
        private LockerContents _contents;
        private LockerOccupants _people;
        private LockerSpill _spill;

        // The frame this peer first knew the locker on: how its door stands then is not an opening to act out.
        private int _appearedOn = -1;

        // The prefab's door and lock state, read on Awake before anything changes them: the setup default.
        private bool _defaultOpen;
        private bool _defaultLocked;

        /// <inheritdoc />
        public bool AllowsStorageAccess => IsOpen.Value;

        /// <summary>The people shut in it.</summary>
        public LockerOccupants People => _people;

        /// <summary>What of it is solid, open and shut.</summary>
        internal LockerWalls Walls { get; private set; }

        protected override void OnAwake()
        {
            base.OnAwake();
            if (_requiredAccessBits != 0 && Lockable.Value)
            {
                IsLocked.SetInitialValues(true);
            }

            IsLocked.OnChange += OnLocked;
            IsOpen.OnChange += SyncIsOpen;
            _swing = GetComponent<LockerDoor>();
            _contents = GetComponentInChildren<LockerContents>(true);
            _spill = GetComponent<LockerSpill>();
            Walls = gameObject.AddComponent<LockerWalls>();
            _people = gameObject.AddComponent<LockerOccupants>();
            Occupants.OnChange += (_, _, _, _, _) => _people.Wake();
            _defaultOpen = IsOpen.Value;
            _defaultLocked = IsLocked.Value;
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _appearedOn = Time.frameCount;
        }

        /// <summary>Destroyed, taken apart or off the map: whoever is in it stays behind.</summary>
        public override void OnStopServer()
        {
            _people.ServerLetAllOut();
            base.OnStopServer();
        }

        public override void OnStopNetwork()
        {
            _people.LetGo();
            base.OnStopNetwork();
        }

        public string SetupKey => "locker";

        [System.Serializable]
        private sealed class LockerSetup
        {
            [SetupField("Open")]
            public bool isOpen;

            [SetupField("Locked")]
            public bool isLocked;
        }

        public string SetupTitle => "Locker";

        public object DescribeSetup() => new LockerSetup { isOpen = IsOpen.Value, isLocked = IsLocked.Value };

        /// <summary>A locker without a lock has nothing to lock.</summary>
        public bool ShowsSetupField(string field) => field != nameof(LockerSetup.isLocked) || Lockable.Value;

        public void ApplyEditedSetup(object setup) => RestoreSetup(JsonUtility.ToJson(setup));

        public string CaptureSetup() =>
            IsOpen.Value == _defaultOpen && IsLocked.Value == _defaultLocked
                ? null
                : JsonUtility.ToJson(new LockerSetup { isOpen = IsOpen.Value, isLocked = IsLocked.Value });

        /// <summary>Opens or closes the door and sets the lock, as the locker's own interactions would.</summary>
        public void RestoreSetup(string json)
        {
            if (this.RefuseOnClient()) return;
            LockerSetup setup = new() { isOpen = _defaultOpen, isLocked = _defaultLocked };
            if (!string.IsNullOrEmpty(json))
                JsonUtility.FromJsonOverwrite(json, setup);

            bool wasOpen = IsOpen.Value;
            IsOpen.Value = setup.isOpen;
            IsLocked.Value = Lockable.Value && setup.isLocked;
            if (wasOpen && !IsOpen.Value)
                CloseStorageUIs();
        }

        protected override void OnStart()
        {
            base.OnStart();

            if (LockLight != null)
            {
                _lightMaterial = LockLight.GetComponent<Renderer>().material;
                _lightMaterial.SetColor(ColorPropertyIndex, IsLocked.Value ? Color.red : Color.green);
            }
        }

        /// <summary>
        /// Server: close storage UI for every <see cref="ContainerViewer"/> still showing this locker's
        /// containers. Called when the door closes so panels cannot outlive the open door.
        /// </summary>
        public void CloseStorageUIs()
        {
            if (this.RefuseOnClient()) return;
            AttachedContainer[] containers = GetComponentsInChildren<AttachedContainer>();
            if (containers.Length == 0)
            {
                return;
            }

            IReadOnlyList<ContainerViewer> viewers = SceneRegistry<ContainerViewer>.All;
            foreach (AttachedContainer container in containers)
            {
                if (!container.HasUi)
                {
                    continue;
                }

                foreach (ContainerViewer viewer in viewers)
                {
                    if (viewer != null && viewer.HasContainer(container))
                    {
                        viewer.CloseContainerUI(container);
                    }
                }
            }
        }

        /// <summary>
        /// Server: opens or shuts the door, by hand or by a body pushing it (<see cref="LockerDoor"/>). Shutting it closes
        /// the panels that show what is inside. On other peers this does nothing.
        /// </summary>
        public void ServerSetOpen(bool open)
        {
            if (!IsServerInitialized || IsOpen.Value == open)
            {
                return;
            }

            IsOpen.Value = open;
            if (open || !_people.IsGoingIn)
            {
                ServerPlaySound(LockerAudioTrackIds.Door);
            }

            if (!open)
            {
                CloseStorageUIs();
            }
        }

        /// <summary>Server: an admin's lock or unlock, without an ID. False when the locker can't lock or nothing changes.</summary>
        public bool ServerSetLocked(bool locked)
        {
            if (!IsServerInitialized || !Lockable.Value || IsLocked.Value == locked)
            {
                return false;
            }

            IsLocked.Value = locked;
            return true;
        }

        /// <summary>Server: someone inside broke the lock: it opens now, and never locks again.</summary>
        internal void ServerBreakLock()
        {
            if (this.RefuseOnClient()) return;
            IsLocked.Value = false;
            Lockable.Value = false;
        }

        /// <summary>The owner of <paramref name="body"/>, shut in here, asks to be let out.</summary>
        internal void RequestOut(NetworkObject body)
        {
            if (IsServerInitialized)
            {
                _people.ServerTryOut(body);
            }
            else
            {
                CmdTryOut(body);
            }
        }

        [AuthorityCheck(AuthorityKind.OwnerOfArgument)]
        [ServerRpc(RequireOwnership = false)]
        private void CmdTryOut(NetworkObject body, NetworkConnection sender = null)
        {
            if (body != null && sender != null && body.Owner == sender)
            {
                _people.ServerTryOut(body);
            }
        }

        /// <summary>Server: plays a locker clip (<see cref="LockerAudioTrackIds"/>) at the locker for everyone near it.</summary>
        public void ServerPlaySound(string clipId)
        {
            if (IsServerInitialized && SubSystems.TryGet(out SS3D.Systems.Audio.AudioSubSystem audio))
            {
                audio.PlayAudioSource(SS3D.Systems.Audio.AudioType.Sfx, clipId, transform.position, null, false,
                    LockerAudioTrackIds.Volume, SS3D.Systems.Audio.SoundPitch.Vary());
            }
        }

        /// <summary>
        /// Runs on every peer, a server without a client too: its heap says where an item lies when it falls out. On a host
        /// it runs twice and the second changes nothing.
        /// </summary>
        private void SyncIsOpen(bool prev, bool next, bool asServer)
        {
            // However it came about: by hand, by a body walking into the door, by a push from inside or by an edited setup. What
            // lies and stands in it is taken in while there is still room for it.
            if (asServer && !next)
            {
                _people.ServerTakeIn();
                if (_spill != null)
                {
                    _spill.ServerTakeIn();
                }
            }

            Walls.SetOpen(next);
            _people.Wake();
            if (asServer && next)
            {
                _people.ServerLetAllOut();
            }

            bool appeared = _appearedOn < 0 || _appearedOn == Time.frameCount;
            if (_swing != null)
            {
                _swing.SetOpen(next, appeared);
                _people.HoldDoor();
            }

            if (_contents != null)
            {
                _contents.SetOpen(next, appeared);
            }
        }

        private void OnLocked(bool prev, bool next, bool asServer)
        {
            if (_lightMaterial == null)
            {
                return;
            }

            DOTween.Kill(_lightMaterial);

            _lightMaterial.DOColor(next ? Color.red : Color.green, ColorPropertyIndex, 0.25f);
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            List<IInteraction> interactions = ListPool.Pop<IInteraction>();

            LockLockerInteraction lockLockerInteraction = new(this);
            UnlockLockerInteraction unlockLockerInteraction = new(this);

            LockerDoorInteraction lockerDoorInteraction = new(this)
            {
                Name = IsOpen.Value ? "Close Locker" : "Open Locker",
            };

            interactions.Add(lockLockerInteraction);
            interactions.Add(unlockLockerInteraction);

            interactions.Add(lockerDoorInteraction);
            if (_contents != null)
            {
                interactions.Add(_contents.WhenFull);
            }

            interactions.Add(new LockerPutInInteraction(_people));

            IInteraction[] targetInteractions = interactions.ToArray();
            ListPool.Push(interactions);

            return targetInteractions;
        }

        /// <summary>Pointed at by a player who could open it now: what lies inside is there when they do.</summary>
        public void OnPointedAt(InteractionEvent interactionEvent)
        {
            if (_contents != null && !IsOpen.Value && new LockerDoorInteraction(this).CanInteract(interactionEvent))
            {
                _contents.WorkOutAhead();
            }
        }
    }
}