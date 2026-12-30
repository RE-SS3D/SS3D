using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Furniture a body climbs onto and stands on (catalog U45, /tg/ <c>/datum/element/climbable</c>): offers Climb onto to a
    /// standing body beside it, and replicates who climbs and how far they are (<see cref="ClimbPhase"/>), so every peer's body
    /// poses the same (<c>ClimbLayer</c>). The server puts the climber at the edge when they start and on top when they are done;
    /// from there they walk on it, along to the next table and off its edge like on any floor. The top is the box collider's.
    /// </summary>
    public sealed class Climbable : NetworkActor, IInteractionTarget, IGameObjectProvider, IClimbTop
    {
        /// <summary>
        /// How long a body stands where the climb began, seconds: the keys it held when it clicked are still on their way, and
        /// walking cancels the climb.
        /// </summary>
        private const float StartHoldSeconds = 0.25f;

        /// <summary>
        /// A climb still going this long after it should be over has lost its interaction (the item it was begun with is gone),
        /// seconds: nobody else could climb here and the body would keep the pose.
        /// </summary>
        private const float OverdueSeconds = 1f;

        [Tooltip("How long it takes to climb, seconds; twice that in handcuffs.")]
        [SerializeField] private float _climbSeconds = 2f;

        [Tooltip("How long the climber takes to get their balance back on top, seconds: they can't walk or use their hands meanwhile.")]
        [SerializeField] private float _recoverySeconds = 2f;

        [Tooltip("The box whose flat top is stood on. The one on this object when unset.")]
        [SerializeField] private BoxCollider _top;

        private readonly SyncVar<NetworkObject> _climber = new();
        private readonly SyncVar<ClimbPhase> _phase = new();

        private GameObject _body;
        private PlacedTileObject _placed;
        private float _phaseStartedAt;

        /// <summary>Runs <see cref="ServerStep"/> while somebody climbs. A station has a hundred tables, so an idle one runs nothing.</summary>
        private SleepingUpdate _climbStep;

        /// <summary>Server: when the climb under way is overdue. Set as it begins, as cuffs put on or off since don't change its length.</summary>
        private float _overdueAt;

        /// <summary>It is there to climb: not despawned, nor wrecked and waiting to be cleared away.</summary>
        public bool Exists => this != null && isActiveAndEnabled && Top != null && Top.enabled
            && (_placed == null || _placed.IntegrityStage != StructuralIntegrityStage.Destroyed);

        public ClimbPhase Phase => _phase.Value;

        public float PhaseElapsed => Time.time - _phaseStartedAt;

        public float PhaseSeconds => _phase.Value == ClimbPhase.Recovering ? _recoverySeconds : SecondsFor(_body);

        public ClimbSurface Surface => ClimbSurface.Of(Top);

        /// <summary>The body climbing it, or getting its balance back on top; null when nobody is.</summary>
        public GameObject Climber => _body;

        /// <summary>Someone is on top, standing or lying: it can't be taken apart under them.</summary>
        public bool HasBodyOnTop => Exists && ClimbSpace.FindBodyOn(Surface, floating: true) != null;

        private BoxCollider Top
        {
            get
            {
                if (_top == null)
                {
                    TryGetComponent(out _top);
                }

                return _top;
            }
        }

        /// <summary>Climb onto, for a standing body in reach. A new one each time: a timed step remembers where it began.</summary>
        public IInteraction[] CreateTargetInteractions(InteractionEvent interactionEvent)
        {
            HumanoidBodyStateMachine body = InteractionActor.BodyOf(interactionEvent);
            return new IInteraction[] { new ClimbInteraction(this, SecondsFor(body != null ? body.gameObject : null)) };
        }

        /// <summary>Whether <paramref name="body"/> may start climbing now, as far as every peer can tell.</summary>
        public bool CanStart(HumanoidBodyStateMachine body) =>
            body != null && Exists && _phase.Value == ClimbPhase.None && ClimbSpace.Check(body) == ClimbRefusal.None
            && ClimbSpace.IsWithinReach(Surface, body.transform.position);

        /// <summary>Whether the climb <paramref name="body"/> began goes on.</summary>
        public bool CanGoOn(HumanoidBodyStateMachine body) =>
            body != null && Exists && _phase.Value == ClimbPhase.Climbing && _climber.Value == body.NetworkObject
            && ClimbSpace.Check(body) == ClimbRefusal.None;

        /// <summary>Server: <paramref name="body"/> steps up to the edge and starts to climb. False, and told why, when there's no room.</summary>
        public bool ServerBegin(HumanoidBodyStateMachine body)
        {
            if (this.RefuseOnClient()) return false;
            if (!CanStart(body))
            {
                return false;
            }

            if (!ClimbSpace.TryFindWayUp(Surface, transform, body.gameObject, out Vector3 stand, out Quaternion facing))
            {
                WarnNoRoom(body);
                return false;
            }

            _climber.Value = body.NetworkObject;
            _phase.Value = ClimbPhase.Climbing;
            _overdueAt = Time.time + SecondsFor(body.gameObject) + OverdueSeconds;
            BodyMover.ServerTeleport(body.gameObject, stand, facing, StartHoldSeconds);
            Narrate(ActionMessageKeys.ClimbStart, body);
            return true;
        }

        /// <summary>Server: the climb is done, and <paramref name="body"/> stands on top.</summary>
        public void ServerFinish(HumanoidBodyStateMachine body)
        {
            if (this.RefuseOnClient()) return;
            if (!CanGoOn(body))
            {
                ServerRelease();
                return;
            }

            // Somebody may have put a machine up there since.
            Vector3 root = ClimbSpace.RootOf(body.gameObject);
            if (!ClimbSpace.TryFindLanding(Surface, transform, body.gameObject, root, out Vector3 landing))
            {
                WarnNoRoom(body);
                ServerRelease();
                return;
            }

            _phase.Value = ClimbPhase.Recovering;
            BodyMover.ServerTeleport(body.gameObject, landing, body.transform.rotation, _recoverySeconds);
            Narrate(ActionMessageKeys.Climbed, body);
        }

        /// <summary>Server: <paramref name="body"/> stopped climbing before it got up.</summary>
        public void ServerCancel(HumanoidBodyStateMachine body)
        {
            if (this.RefuseOnClient()) return;
            if (_phase.Value == ClimbPhase.Climbing && body != null && _climber.Value == body.NetworkObject)
            {
                ServerRelease();
            }
        }

        public void ServerKnockedOff(Transform shover)
        {
            if (this.RefuseOnClient()) return;
            NetworkObject climber = _climber.Value;
            ServerRelease();
            if (shover != null && climber != null && SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(ActionMessageKeys.ClimbKnockedOff, shover.GetComponentInParent<NetworkObject>(), climber, NetworkObject,
                    ActionVisibility.Public);
            }
        }

        public override void OnStopNetwork()
        {
            base.OnStopNetwork();
            SetBody(null);
        }

        protected override void OnAwake()
        {
            base.OnAwake();
            TryGetComponent(out _placed);
            _climbStep = SleepingUpdate.On(gameObject, ServerStep);
            _climber.OnChange += HandleClimberChanged;
            _phase.OnChange += HandlePhaseChanged;
        }

        protected override void OnDestroyed()
        {
            base.OnDestroyed();
            SetBody(null);
        }

        private float SecondsFor(GameObject body) =>
            ClimbRules.Seconds(_climbSeconds, body != null && body.TryGetComponent(out BodyRestraint restraint) && restraint.IsCuffed);

        private void ServerRelease()
        {
            _phase.Value = ClimbPhase.None;
            _climber.Value = null;
        }

        private void HandleClimberChanged(NetworkObject previous, NetworkObject next, bool asServer)
        {
            // A host gets every change twice (as server and as client): the second finds it already set.
            SetBody(next != null ? next.gameObject : null);
        }

        private void HandlePhaseChanged(ClimbPhase previous, ClimbPhase next, bool asServer)
        {
            // The host's second call, as a client, is the same change: it keeps the time of the first.
            if (previous != next && (asServer || !IsServerInitialized))
            {
                _phaseStartedAt = Time.time;
            }

            if (asServer && next != ClimbPhase.None)
            {
                _climbStep.Wake();
            }
        }

        private void SetBody(GameObject body)
        {
            if (_body == body)
            {
                return;
            }

            ClimbRegistry.Clear(_body, this);
            _body = body;
            if (_body != null)
            {
                ClimbRegistry.Set(_body, this);
            }
        }

        /// <summary>
        /// The recovery ends on time, an overdue climb too, and either at once when the climber left or was knocked down. Returns
        /// whether anyone is still climbing.
        /// </summary>
        private bool ServerStep()
        {
            if (!IsServerInitialized || _phase.Value == ClimbPhase.None)
            {
                return false;
            }

            NetworkObject climber = _climber.Value;
            bool stands = climber != null && climber.TryGetComponent(out HumanoidBodyStateMachine body)
                && ClimbSpace.Check(body) != ClimbRefusal.NotStanding;
            bool over = _phase.Value == ClimbPhase.Recovering ? PhaseElapsed >= _recoverySeconds : Time.time >= _overdueAt;
            if (stands && !over)
            {
                return true;
            }

            ServerRelease();
            return false;
        }

        private void Narrate(string key, HumanoidBodyStateMachine body)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Narrate(key, body.NetworkObject, NetworkObject, null, ActionVisibility.Public);
            }
        }

        private static void WarnNoRoom(HumanoidBodyStateMachine body)
        {
            if (SubSystems.TryGet(out ActionMessageSubSystem messages))
            {
                messages.Warn(ActionMessageKeys.ClimbNoRoom, body.NetworkObject);
            }
        }
    }
}
