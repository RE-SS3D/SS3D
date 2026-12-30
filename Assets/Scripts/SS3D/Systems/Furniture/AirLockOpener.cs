using System.Collections;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Audio;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEngine;
using AudioType = SS3D.Systems.Audio.AudioType;
namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Opens when an authorized character is in the door volume, stays open while occupied,
    /// and closes after a delay when empty. Also offers click Open/Close and access-denied feedback.
    /// </summary>
    /// <remarks>
    /// Proximity uses spawned entity transforms against the door trigger (with padding), not
    /// CharacterController physics triggers. Remotes are moved by their timeline on the server;
    /// CC.Move never runs for them, so OnTriggerEnter / OverlapBox against the CC miss them.
    /// A moving body a remote client owns is also tested ahead of itself (<see cref="AirlockApproachLead"/>).
    /// </remarks>
    [RequireComponent(typeof(Selectable))]
    public class AirLockOpener : NetworkBehaviour, IDynamicTileOccupant, ISealableDoor, IInteractionTarget, IWiredDoor, IExamineContentProvider, IUseTarget
    {
        /// <summary>
        /// Default seconds before the door starts closing once the volume is empty (see <see cref="_autoCloseDelay"/>). The
        /// timer wire pulsed fast cuts it to <see cref="AirlockCloseRules.FastCloseSeconds"/>.
        /// </summary>
        private const float DoorWaitCloseTime = 4.0f;

        /// <summary>
        /// Extra reach beyond the trigger collider. Closed door solids stop characters ~5–10cm
        /// outside the OBB, so a strict contains check never authorizes.
        /// </summary>
        private const float ProximityPadding = 0.85f;

        /// <summary>Seconds between doorway checks while a close waits for a body to clear it.</summary>
        private const float BlockedCloseRetryInterval = 0.25f;

        private const int DenyBlinkPulseCount = 3;
        private const float DenyBlinkHalfPeriod = 0.22f;

        private static readonly int OpenId = Animator.StringToHash("Open");

        public static readonly Color DoorLightOpeningColor = new Color(0.07f, 1f, 0.32f);
        public static readonly Color DoorLightClosingColor = new Color(1f, 0.18f, 0.2f);
        public static readonly Color DoorLightIdleColor = Color.black;

        private AirLockDoorInteraction _cachedDoorInteraction;
        private AirLockPryInteraction _cachedPryInteraction;
        private IInteraction[] _cachedDoorInteractions;

        [SerializeField]
        private Animator _animator;

        [SerializeField]
        private BasicPowerConsumer _powerConsumer;

        [SerializeField]
        private LayerMask doorTriggerLayers = -1;

        /// <summary>Optional; if unset, first trigger collider under this object is used.</summary>
        [SerializeField]
        private Collider _proximityVolume;

        [SerializeField]
        [Tooltip("Renderers whose door-light material slot is tinted: the leaves of a sliding door, or a skinned door's one mesh.")]
        private List<Renderer> _meshesToColor;

        [SerializeField]
        private List<SkinnedMeshRenderer> _skinnedMeshesToColor;

        /// <summary>Material slot of the door light on <see cref="_meshesToColor"/>; glass airlock meshes put it after the glass.</summary>
        [SerializeField]
        private int _doorLightMaterialIndex = 1;

        /// <summary>
        /// False for doors that open only through the Open interaction (the external airlock): they skip the
        /// proximity service, so walking up never opens them and never plays the deny sound.
        /// </summary>
        [SerializeField]
        private bool _opensOnApproach = true;

        /// <summary>Seconds an opened door waits before it closes on its own (it still waits for a clear doorway).</summary>
        [SerializeField, SS3D.Attributes.AdminEditable(nameof(SetAutoCloseDelay), Min = 0.5f, Max = 60f)]
        private float _autoCloseDelay = DoorWaitCloseTime;

        /// <summary>Sounds database id played as the door opens; empty plays the standard airlock sound.</summary>
        [SerializeField]
        private string _openSoundId;

        /// <summary>Sounds database id played as the door closes; empty plays the standard airlock sound.</summary>
        [SerializeField]
        private string _closeSoundId;

        private readonly SyncVar<bool> _isOpen = new();

        /// <summary>The server tick the door last opened on: a remote owner's step holds its leaves shut until it saw them clear (<see cref="DoorwayHold"/>).</summary>
        private readonly SyncVar<uint> _openedTick = new();

        /// <summary>The weld beads shown across the seam while the door is welded shut.</summary>
        [SerializeField]
        private GameObject[] _weldMarks = System.Array.Empty<GameObject>();

        private readonly SyncVar<bool> _welded = new();

        /// <summary>Server: the next door movement was forced (a crowbar), so it plays the forced sound, not the motors.</summary>
        private bool _forcedMotion;

        private AirLockWeldInteraction _cachedWeldInteraction;

        private readonly HashSet<HumanInventory> _authorizedOccupants = new();
        private readonly HashSet<HumanInventory> _deniedOccupants = new();

        /// <summary>
        /// Occupants who were in the volume when someone clicked Close. They don't reopen the door
        /// until they leave the volume; anyone else arriving still opens it.
        /// </summary>
        private readonly HashSet<HumanInventory> _closeHeldOccupants = new();
        private readonly HashSet<HumanInventory> _proximityScratch = new();
        private readonly AirLockPassers _passers = new();
        private System.Predicate<HumanInventory> _notInProximity;

        private AirlockDoorLight _doorLight;

        /// <summary>What lies in the doorway, checked before every close (safeties and the crush).</summary>
        private readonly AirlockDoorway _doorway = new();

        /// <summary>Who walked into the door while it was electrified this approach (/tg/ bumpopen shock).</summary>
        private readonly AirlockShockTouch _shockTouch = new();

        private AirLockAccessGate _accessGate;

        /// <summary>The wires behind the maintenance panel (power, bolts, timer); null on a door without them.</summary>
        private MachineWiring _wiring;

        /// <summary>Looked up on first use: the map can spawn a door (and read IsPowered) before its Awake has run.</summary>
        private MachineWiring Wiring => _wiring != null ? _wiring : _wiring = GetComponent<MachineWiring>();
        private Coroutine _closeTimer;
        private Coroutine _blockedCloseTimer;
        private Coroutine _denyBlinkTimer;
        private AirlockPanelMotion _panelMotion;
        private DoorwayHold _doorwayHold;
        private bool? _animatedOpen;

        public ReadOnlyCollection<Renderer> MeshesToColor => _meshesToColor.AsReadOnly();

        public ReadOnlyCollection<SkinnedMeshRenderer> SkinnedMeshesToColor => _skinnedMeshesToColor.AsReadOnly();

        public bool IsOpen => _isOpen.Value;

        public uint OpenedTick => _openedTick.Value;

        public string OpenSoundId => string.IsNullOrEmpty(_openSoundId) ? Sounds.AirlockOpen : _openSoundId;

        public string CloseSoundId => string.IsNullOrEmpty(_closeSoundId) ? Sounds.AirlockClose : _closeSoundId;

        /// <summary>True while the door animates regardless of camera visibility, because its panels are moving.</summary>
        public bool PanelsInMotion => _panelMotion != null && _panelMotion.InMotion;

        /// <summary>Its APC channel is on and its wiring still carries main or backup power.</summary>
        public bool IsPowered => PowerGate.IsPowered(_powerConsumer, NullConsumerPolicy.Allow) && (Wiring == null || Wiring.HasWirePower);

        /// <summary>
        /// The safety wire is cut (or pulsed off): the door closes on its timer from when it opened, whoever stands in it,
        /// and crushes them (/tg/ autoclose with <c>safe</c> off).
        /// </summary>
        private bool SafetiesOff => Wiring != null && !Wiring.SafetiesOn;

        /// <summary>Shut and electrified with power behind it: walking into it shocks (<see cref="AirlockShockTouch"/>).</summary>
        private bool ShocksOnTouch => !_isOpen.Value && Wiring != null && Wiring.IsLive;

        /// <summary>The bolts are down: the door stays where it is, open or shut, until they rise.</summary>
        public bool IsBolted => Wiring != null && Wiring.Bolted;

        /// <summary>Server: the bolt state last played a sound for, so only a change clunks.</summary>
        private bool _boltedHeard;

        /// <summary>Welded shut (/tg/ welded): nothing opens it until it's unwelded.</summary>
        public bool IsWelded => _welded.Value;

        /// <summary>A shut firelock stands around it: it can close, but not open.</summary>
        public bool IsSealed => FireSafety.Firelock.IsShutAround(this);

        bool IWiredMachine.WiringPowered => IsPowered;

        /// <summary>Examine: a line each for welds and dropped bolts (<see cref="AirlockExamineLines"/>).</summary>
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections) => AirlockExamineLines.Append(sections, _welded.Value, IsBolted);

        /// <summary>False for external airlocks, which open only when used (and so lead to space).</summary>
        public bool OpensOnApproach { get => _opensOnApproach; internal set => _opensOnApproach = value; }

        /// <summary>True when this door still needs a proximity pass after players leave its HashGrid neighborhood.</summary>
        internal bool NeedsEmptyProximityPass =>
            _authorizedOccupants.Count > 0 || _deniedOccupants.Count > 0 || _closeHeldOccupants.Count > 0 || _shockTouch.Count > 0 || _passers.Count > 0;

        private void OnEnable() => SceneRegistry<AirLockOpener>.Register(this);

        private void OnDisable() => SceneRegistry<AirLockOpener>.Unregister(this);

        private void Awake()
        {
            _isOpen.OnChange += OnOpenChanged;
            _welded.OnChange += OnWeldedChanged;
            // Every peer needs it, not only the server: the door light reads IsPowered on clients too.
            if (_powerConsumer == null)
            {
                TryGetComponent(out _powerConsumer);
            }

            if (_animator != null)
            {
                _panelMotion ??= new AirlockPanelMotion(this, _animator);
            }

            _doorLight = new AirlockDoorLight(_meshesToColor, _skinnedMeshesToColor, _doorLightMaterialIndex);
            if (_proximityVolume == null)
            {
                Collider[] colliders = GetComponentsInChildren<Collider>(true);
                for (int i = 0; i < colliders.Length; i++)
                {
                    if (colliders[i] != null && colliders[i].isTrigger)
                    {
                        _proximityVolume = colliders[i];
                        break;
                    }
                }
            }
        }

        public override void OnStartServer()
        {
            base.OnStartServer();

            _accessGate = GetComponent<AirLockAccessGate>();

            if (_powerConsumer == null)
            {
                TryGetComponent(out _powerConsumer);
            }

            if (_powerConsumer != null)
            {
                _powerConsumer.OnPowerStatusUpdated += HandlePowerStatusUpdated;
            }

            if (_opensOnApproach)
            {
                AirLockProximityService.Instance.Register(this);
            }

            UpdateAnimator();
            NotifyTileStateChanged();
            ApplyWeldMarks();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            ApplyWeldMarks();

            UpdateAnimator();
            NotifyTileStateChanged();
        }

        public override void OnStopServer()
        {
            if (_powerConsumer != null)
            {
                _powerConsumer.OnPowerStatusUpdated -= HandlePowerStatusUpdated;
            }

            AirLockProximityService.Instance.Unregister(this);

            base.OnStopServer();
        }

        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            _cachedDoorInteraction ??= new AirLockDoorInteraction(this);
            _cachedDoorInteraction.Name = IsOpen ? "Close" : "Open";
            _cachedPryInteraction ??= new AirLockPryInteraction(this);
            _cachedWeldInteraction ??= new AirLockWeldInteraction(this);
            _cachedDoorInteractions ??= new IInteraction[] { _cachedDoorInteraction, _cachedPryInteraction, _cachedWeldInteraction };
            return _cachedDoorInteractions;
        }

        /// <summary>
        /// Shared door-light presentation used by the animator state machine and access-denied blink.
        /// A door with no power keeps its light dark: a crowbar pry still runs the Opening and Closing
        /// states, but nothing powers the light (the power status is a SyncVar, so every peer agrees).
        /// </summary>
        public void SetDoorLightColor(Color color)
        {
            if (!IsPowered)
            {
                color = DoorLightIdleColor;
            }

            _doorLight ??= new AirlockDoorLight(_meshesToColor, _skinnedMeshesToColor, _doorLightMaterialIndex);
            _doorLight.Paint(color);
        }

        public void ServerPlayAccessDenied()
        {
            if (this.RefuseOnClient()) return;
            if (!IsPowered)
            {
                return;
            }

            if (SubSystems.TryGet(out AudioSubSystem audio))
            {
                audio.PlayAudioSource(AudioType.Sfx, AirlockAudioTrackIds.AirlockDeny, transform.position, null);
            }

            RpcPlayAccessDeniedBlink();
        }

        public bool TryServerOpenFromInteraction(HumanInventory inventory)
        {
            if (this.RefuseOnClient()) return false;
            if (!IsPowered)
            {
                return false;
            }

            if (IsBolted || IsWelded || IsSealed)
            {
                ServerPlayAccessDenied();
                return false;
            }

            if (_accessGate != null && !_accessGate.TryAuthorizeInventory(inventory, out _))
            {
                ServerPlayAccessDenied();
                return false;
            }

            _closeHeldOccupants.Clear();
            CancelCloseTimer();
            SetOpen(true);
            ScheduleCloseAfterDelay();
            return true;
        }

        /// <summary>Opens the door with no close timer, bypassing access. Debug/automation only (door).</summary>
        public bool ServerDebugHoldOpen()
        {
            if (this.RefuseOnClient()) return false;
            if (!IsPowered)
            {
                return false;
            }

            _closeHeldOccupants.Clear();
            CancelCloseTimer();
            SetOpen(true);
            return true;
        }

        /// <summary>
        /// A crowbar on a door with no power: forces it open if it's shut, shut if it's open, ignoring
        /// access (tgstation <c>try_to_crowbar</c>, unpowered branch). A powered door's motors resist,
        /// so it refuses. The door then stays where it was put: with no power there is no proximity
        /// pass and no close timer to move it again.
        /// </summary>
        public bool ServerPryWithoutPower()
        {
            if (this.RefuseOnClient()) return false;
            // Not gated on PanelsInMotion: that flag only drives off-camera culling, and prying a door
            // mid-swing just sends it back the other way.
            if (IsPowered || IsBolted || IsWelded)
            {
                return false;
            }

            CancelCloseTimer();
            _closeHeldOccupants.Clear();
            bool was = _isOpen.Value;
            _forcedMotion = true;
            SetOpen(!_isOpen.Value, ignorePower: true);
            if (_isOpen.Value == was)
            {
                // It didn't move (a body in the doorway holds a closing door): no forced sound later.
                _forcedMotion = false;
            }

            return true;
        }

        /// <summary>
        /// Closes the door and keeps it closed for everyone currently in the doorway (and
        /// <paramref name="closer"/>), until they step out of the volume. <paramref name="regardless"/>: at once, without power too, whatever is in the doorway; nothing is crushed.
        /// </summary>
        public void ServerCloseFromInteraction(HumanInventory closer = null, bool regardless = false)
        {
            if (this.RefuseOnClient()) return;
            if (IsBolted)
            {
                ServerPlayAccessDenied();
                return;
            }

            CancelCloseTimer();
            _closeHeldOccupants.Clear();
            _closeHeldOccupants.UnionWith(_authorizedOccupants);
            _passers.Hold();
            if (closer != null)
            {
                _closeHeldOccupants.Add(closer);
            }

            SetOpen(false, regardless, regardless);
        }

        /// <summary>
        /// The open wire pulsed (/tg/ WIRE_OPEN): a powered, unbolted door opens if it's shut and shuts if it's open,
        /// whoever is asking. Returns what the person at the panel sees happen.
        /// </summary>
        public string ServerPulseOpen()
        {
            if (this.RefuseOnClient()) return null;
            if (!IsPowered)
            {
                return string.Empty;
            }

            if (IsBolted)
            {
                return "The door strains against its bolts.";
            }

            if (IsWelded)
            {
                return "The door strains against its welds.";
            }

            if (_isOpen.Value)
            {
                ServerCloseFromInteraction();
                return "The door slides shut.";
            }

            _closeHeldOccupants.Clear();
            CancelCloseTimer();
            SetOpen(true);
            ScheduleCloseAfterDelay();
            return "The door slides open.";
        }

        /// <summary>The safety wire pulsed (/tg/ WIRE_SAFETY): a powered, open door shuts. Returns what the person sees.</summary>
        public string ServerPulseShut()
        {
            if (this.RefuseOnClient()) return null;
            if (!_isOpen.Value || !IsPowered || IsBolted || IsWelded)
            {
                return string.Empty;
            }

            ServerCloseFromInteraction();
            return "The door slides shut.";
        }

        /// <summary>Server, for <see cref="AirlockStateMachine"/>: whether this movement was forced by a crowbar, which plays the
        /// forced sound in place of the motors (/tg/ <c>airlockforced.ogg</c>). Reading it clears it.</summary>
        public bool ServerTakeForcedMotion()
        {
            bool forced = _forcedMotion;
            _forcedMotion = false;
            return forced;
        }

        /// <summary>Server: the admin inspector's setter for <see cref="_autoCloseDelay"/>; the next close timer uses it.</summary>
        public void SetAutoCloseDelay(float seconds) => _autoCloseDelay = Mathf.Clamp(seconds, 0.5f, 60f);

        public float AutoCloseDelay => _autoCloseDelay;

        /// <summary>Welds the door shut or cuts the welds (/tg/ weld airlock, 4 s). Only a shut door can be welded.</summary>
        public bool ServerSetWelded(bool welded)
        {
            if (this.RefuseOnClient()) return false;
            if (welded && (_isOpen.Value || PanelsInMotion))
            {
                return false;
            }

            _welded.Value = welded;
            ApplyWeldMarks();
            return true;
        }

        /// <summary>
        /// Wiring changed: the bolts clunk, and an open door with power (again) and its timer whole starts its close. A door
        /// that loses power stays where it is (/tg/: an unpowered airlock doesn't move).
        /// </summary>
        public void ServerOnWiringChanged()
        {
            if (this.RefuseOnClient()) return;
            // /tg/ bolt() / unbolt(): the bolts clunk down or lift, heard a few tiles off.
            bool bolted = IsBolted;
            if (bolted != _boltedHeard)
            {
                _boltedHeard = bolted;
                if (SubSystems.TryGet(out AudioSubSystem audio))
                {
                    audio.PlayAudioSource(AudioType.Sfx, bolted ? AirlockAudioTrackIds.BoltsDown : AirlockAudioTrackIds.BoltsUp,
                        transform.position, NetworkObject, false, 0.6f, 1f, 1f, 10f);
                }
            }

            if (IsPowered && _isOpen.Value)
            {
                ScheduleCloseAfterDelay();
            }
        }

        /// <summary>How far a door looks for people and bots: its volume's box and the reach around it. False without a volume.</summary>
        internal bool TryGetProximity(out Bounds volume, out float reach)
        {
            reach = ProximityPadding;
            volume = _proximityVolume != null ? _proximityVolume.bounds : default;
            return _proximityVolume != null;
        }

        /// <summary>Called by <see cref="AirLockProximityService"/> for doors someone is at (or needing an empty pass).</summary>
        internal void ServerUpdateProximityFromService(IReadOnlyList<AirLockApproach> people, IReadOnlyList<AirLockPasserAt> passers)
        {
            if (this.RefuseOnClient()) return;
            if (_proximityVolume == null)
            {
                return;
            }

            if (!IsPowered)
            {
                // No power: the door stays where it is (/tg/); the close starts once power returns.
                _authorizedOccupants.Clear();
                _deniedOccupants.Clear();
                _closeHeldOccupants.Clear();
                _passers.Clear();
                return;
            }

            Bounds volume = _proximityVolume.bounds;
            bool wasEmpty = _authorizedOccupants.Count == 0 && _passers.Count == 0;
            _authorizedOccupants.Clear();
            _proximityScratch.Clear();

            for (int i = 0; i < people.Count; i++)
            {
                AirLockApproach approach = people[i];
                if (!approach.MayReach(volume, ProximityPadding))
                {
                    continue;
                }

                Entity entity = approach.Person;
                if ((doorTriggerLayers.value & (1 << entity.gameObject.layer)) == 0)
                {
                    continue;
                }

                // A remote client's running body is tested where it is heading too, or the door opens late on its screen.
                if (!IsPointInReach(approach.Here, ProximityPadding + approach.Extra) && !IsPointInReach(approach.Ahead, ProximityPadding + approach.Extra))
                {
                    continue;
                }

                if (!entity.TryGetHumanInventory(out HumanInventory inventory))
                {
                    continue;
                }

                _proximityScratch.Add(inventory);

                // Whatever their access: a live door doesn't open on approach, and shocks whoever walks into it.
                if (_shockTouch.Blocks(entity, inventory, ShocksOnTouch, IsPointInReach(approach.Here, AirlockShockTouch.TouchReach), NetworkObject))
                {
                    continue;
                }

                if (_accessGate != null &&
                    !_accessGate.TryAuthorizeInventory(inventory, out _))
                {
                    if (_deniedOccupants.Add(inventory))
                    {
                        ServerPlayAccessDenied();
                    }

                    continue;
                }

                _deniedOccupants.Remove(inventory);
                _authorizedOccupants.Add(inventory);
            }

            // Kept, not built here: this runs for every door near a player on every physics step.
            _notInProximity ??= inventory => inventory == null || !_proximityScratch.Contains(inventory);
            _deniedOccupants.RemoveWhere(_notInProximity);
            _shockTouch.Prune(_proximityScratch, ShocksOnTouch);
            _closeHeldOccupants.RemoveWhere(_notInProximity);

            bool isEmpty = !_passers.Scan(passers, _proximityVolume, ProximityPadding, ShocksOnTouch, _accessGate, _isOpen.Value, _blockedCloseTimer != null) && _authorizedOccupants.Count == 0;
            if (!isEmpty)
            {
                // With safeties off the timer runs from the opening, whoever stands in the doorway (the crusher).
                if (!SafetiesOff)
                {
                    CancelCloseTimer();
                }

                // A click Close holds for whoever was in the doorway then, bots too; a newcomer still opens it,
                // or keeps it open if the close is still waiting for the doorway to clear.
                if (_passers.HasNewcomer || ShutsOnSomething || !_closeHeldOccupants.IsSupersetOf(_authorizedOccupants))
                {
                    if (!_isOpen.Value)
                    {
                        _closeHeldOccupants.Clear();
                        SetOpen(true);
                        if (SafetiesOff)
                        {
                            ScheduleCloseAfterDelay();
                        }
                    }
                    else
                    {
                        CancelBlockedClose();
                    }
                }
            }
            else if (!wasEmpty)
            {
                ScheduleCloseAfterDelay();
            }
        }

        /// <summary>With safeties on, a door still shutting opens again for whoever got in the way, even one who clicked Close.</summary>
        private bool ShutsOnSomething => !_isOpen.Value && !SafetiesOff && _panelMotion is { InMotion: true } && _doorway.Scan(_proximityVolume, true) == DoorwayClose.Wait;

        private bool IsPointInReach(Vector3 worldPoint, float reach)
        {
            // ClosestPoint returns the point when inside; outside it returns the surface.
            // Padding covers the gap between the closed door mesh and the trigger volume.
            Vector3 closest = _proximityVolume.ClosestPoint(worldPoint);
            return (closest - worldPoint).sqrMagnitude <= reach * reach;
        }

        private IEnumerator RunCloseEventually(float time)
        {
            yield return new WaitForSeconds(time);
            _closeTimer = null;
            // The timer wire may have been cut while it counted down.
            if (Wiring == null || Wiring.AutoCloseEnabled)
            {
                // With safeties off it can close on people at the door: like a click Close, they don't reopen it until
                // they step away, or a crusher door would cycle on whoever stands there.
                _closeHeldOccupants.UnionWith(_authorizedOccupants);
                _passers.Hold();
                SetOpen(false);
            }
        }

        private IEnumerator RunDenyBlink()
        {
            for (int pulse = 0; pulse < DenyBlinkPulseCount; pulse++)
            {
                SetDoorLightColor(DoorLightClosingColor);
                yield return new WaitForSeconds(DenyBlinkHalfPeriod);
                SetDoorLightColor(DoorLightIdleColor);
                yield return new WaitForSeconds(DenyBlinkHalfPeriod);
            }

            _denyBlinkTimer = null;
        }

        [ObserversRpc(RunLocally = true)]
        private void RpcPlayAccessDeniedBlink()
        {
            if (_denyBlinkTimer != null)
            {
                StopCoroutine(_denyBlinkTimer);
            }

            _denyBlinkTimer = StartCoroutine(RunDenyBlink());
        }

        /// <summary>
        /// Moves the door. With no power its motors can't move it either way (/tg/), unless a crowbar forces it
        /// (<paramref name="ignorePower"/>). <paramref name="ignoreDoorway"/>: it shuts whatever is in the way.
        /// </summary>
        private void SetOpen(bool open, bool ignorePower = false, bool ignoreDoorway = false)
        {
            if (this.RefuseOnClient()) return;
            if (!IsPowered && !ignorePower)
            {
                return;
            }

            if (IsBolted || (open && (IsWelded || IsSealed)))
            {
                return;
            }

            if (open)
            {
                CancelBlockedClose();
            }
            else if (_isOpen.Value && !ignoreDoorway && !TryCloseThroughDoorway())
            {
                // With safeties on, a body or furniture in the doorway holds the door (/tg/ safe): the panels' colliders
                // used to push a body sideways into the wall beside the door. Wait until the doorway is clear instead.
                _blockedCloseTimer ??= StartCoroutine(RunBlockedClose(ignorePower));
                return;
            }

            if (open && !_isOpen.Value)
            {
                _openedTick.Value = TimeManager.Tick;
            }

            _isOpen.Value = open;
            UpdateAnimator();
        }

        /// <summary>
        /// Whether a close may go ahead now. With safeties off (the safety wire cut or pulsed) it always may, and crushes
        /// whoever is in the doorway first (/tg/ <c>crush</c>), so they lie collapsed as the panels meet.
        /// </summary>
        private bool TryCloseThroughDoorway()
        {
            bool safetiesOn = Wiring == null || Wiring.SafetiesOn;
            DoorwayClose decision = _doorway.Scan(_proximityVolume, safetiesOn);
            if (decision == DoorwayClose.Wait)
            {
                return false;
            }

            if (decision == DoorwayClose.Crush)
            {
                _doorway.ServerCrush(NetworkObject, transform.position, _closeHeldOccupants);
            }

            return true;
        }

        private IEnumerator RunBlockedClose(bool ignorePower)
        {
            WaitForSeconds wait = new(BlockedCloseRetryInterval);
            do
            {
                yield return wait;
            }
            while ((IsPowered || ignorePower) && !IsBolted && !TryCloseThroughDoorway());

            _blockedCloseTimer = null;
            if (IsBolted || (!IsPowered && !ignorePower))
            {
                // The bolts dropped, or the power went, while it waited: it stays open.
                yield break;
            }

            _isOpen.Value = false;
            UpdateAnimator();
        }

        private void CancelBlockedClose()
        {
            if (_blockedCloseTimer == null)
            {
                return;
            }

            StopCoroutine(_blockedCloseTimer);
            _blockedCloseTimer = null;
        }

        private void OnWeldedChanged(bool previous, bool next, bool asServer)
        {
            ApplyWeldMarks();
        }

        private void ApplyWeldMarks()
        {
            if (_weldMarks == null)
            {
                return;
            }

            foreach (GameObject mark in _weldMarks)
            {
                if (mark != null)
                {
                    mark.SetActive(_welded.Value);
                }
            }
        }

        private void OnOpenChanged(bool _, bool __, bool asServer)
        {
            BasicPowerConsumer.UseEnergyOnce(_powerConsumer, asServer && IsPowered, 50f); // /tg/: 50 J to open, 50 J to close.
            UpdateAnimator();
            NotifyTileStateChanged();
            DoorwayHold.Note(ref _doorwayHold, this, _isOpen.Value);
        }

        private void UpdateAnimator()
        {
            if (_animator == null)
            {
                return;
            }

            // The first time too: it puts the animator to sleep once the door has settled.
            if (_animatedOpen != _isOpen.Value)
            {
                AnimatePanelMotion(moves: _animatedOpen.HasValue || _isOpen.Value);
                _animatedOpen = _isOpen.Value;
            }

            _animator.SetBool(OpenId, _isOpen.Value);
            if (_isOpen.Value) _panelMotion?.OpenFromHere();
        }

        /// <summary>Off-camera, a moving door keeps animating until its panels settle (<see cref="AirlockPanelMotion"/>).</summary>
        private void AnimatePanelMotion(bool moves)
        {
            _panelMotion ??= new AirlockPanelMotion(this, _animator);
            _panelMotion.Begin(moves);
        }

        private void NotifyTileStateChanged()
        {
            // A wide door opens and closes every tile it covers.
            if (TryGetComponent(out PlacedTileObject placed) && placed.tileObjectSO is { IsMultiTile: true })
                TileFootprint.NotifyStateChanged(TileMaps.MapOf(placed), placed);
            else
                TileMaps.NotifyTileStateChanged(TileMaps.TileOf(transform));
        }

        /// <summary>Power back on an open door starts its close; losing power leaves it where it is (/tg/).</summary>
        private void HandlePowerStatusUpdated(object sender, PowerStatus newStatus)
        {
            if (!IsServerInitialized || newStatus != PowerStatus.Powered || !_isOpen.Value)
            {
                return;
            }

            ScheduleCloseAfterDelay();
        }

        private void ScheduleCloseAfterDelay()
        {
            if (_authorizedOccupants.Count > 0 && !SafetiesOff)
            {
                return;
            }

            // The timer wire cut (or pulsed off): an opened door stays open (/tg/ WIRE_TIMING).
            if (Wiring != null && !Wiring.AutoCloseEnabled)
            {
                return;
            }

            // Do not restart a running timer. Power-status churn (or repeated exits) used to
            // reset the 2s delay forever so the door never closed.
            if (_closeTimer != null)
            {
                return;
            }

            float delay = AirlockCloseRules.CloseDelay(_autoCloseDelay, Wiring != null && Wiring.FastClose);
            _closeTimer = StartCoroutine(RunCloseEventually(delay));
        }

        private void CancelCloseTimer()
        {
            if (_closeTimer == null)
            {
                return;
            }

            StopCoroutine(_closeTimer);
            _closeTimer = null;
        }
    }
}
