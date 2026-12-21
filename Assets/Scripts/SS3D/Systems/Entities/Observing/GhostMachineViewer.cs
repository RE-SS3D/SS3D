using FishNet.Connection;
using FishNet.Object;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Inputs;
using SS3D.Systems.Selection;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// A ghost clicks a machine to see its screen (<c>observer.md</c> §3). /tg/: a ghost's click on any object runs
    /// <c>attack_ghost</c>, which opens its UI; the ghost may only look, within its view, unless it is an admin ghost
    /// with AI Interact on (<see cref="GhostAdminInteract"/>). The owner's left click names what the selection shows; the
    /// server checks the range and what the target allows (<see cref="IGhostViewable"/>) and opens it. The server closes
    /// it again once the ghost is out of range. Lives on the ghost prefab.
    /// </summary>
    public sealed class GhostMachineViewer : NetworkBehaviour
    {
        /// <summary>How often the server checks that a ghost is still in range of the screen it has open.</summary>
        private const float RangeCheckSeconds = 0.5f;

        // Server: this ghost's request budget. Per ghost, not static: the ghost goes when its client leaves, and the
        // budget with it (SS3D0013).
        private readonly RequestLimiter _limiter = new(GhostViewRules.MaxRequestsPerSecond);

        private InputAction _click;
        private bool _subscribed;

        // Server: the screen this ghost has open, and the machine it is on.
        private IGhostViewable _viewing;
        private Transform _viewingTransform;
        private float _nextRangeCheck;

        public override void OnStopServer()
        {
            _limiter.Clear();
            _viewing = null;
            _viewingTransform = null;
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            UpdateSubscription();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            UpdateSubscription();
        }

        public override void OnStopClient()
        {
            SetSubscribed(false);
            base.OnStopClient();
        }

        // Session teardown clears ownership before OnDisable: unsubscribe without asking IsOwner (interactions-runtime Pitfalls).
        private void OnDisable() => SetSubscribed(false);

        private void Update()
        {
            if (!IsServerInitialized || _viewing == null || Time.unscaledTime < _nextRangeCheck)
                return;

            _nextRangeCheck = Time.unscaledTime + RangeCheckSeconds;
            if (_viewingTransform == null || !GhostViewRules.InViewRange(transform.position, _viewingTransform.position))
                ServerCloseViewing();
        }

        /// <summary>Owner: the left click. Names the highlighted machine to the server; a click on a panel or on nothing does nothing.</summary>
        private void HandleClick(InputAction.CallbackContext _)
        {
            if (!IsOwner || InputInterface.IsPointerOverInterface() || !SubSystems.TryGet(out SelectionSubSystem selection))
                return;

            IGhostViewable viewable = selection.GetCurrentSelectable<IGhostViewable>();
            if (viewable is not Component component || !viewable.GhostsMayView)
                return;

            NetworkObject target = component.GetComponentInParent<NetworkObject>();
            if (target != null)
                CmdView(target);
        }

        // Owner-only (RequireOwnership); the target is only a name: the server finds the screen on it, checks the range from its
        // own copy of the ghost, and decides whether it opens interactive.
        [AuthorityCheck(AuthorityKind.Revalidated, "the caller's own ghost; target looked up on the server, range from the server's ghost position, rate limited; interactive only for a server-checked admin with Admin Interact on")]
        [ServerRpc]
        private void CmdView(NetworkObject target, NetworkConnection conn = null)
        {
            if (conn == null || conn != Owner || target == null || !_limiter.TryTake(conn.ClientId, Time.realtimeSinceStartupAsDouble)
                || !GhostViewRules.InViewRange(transform.position, target.transform.position)
                || !TryFindViewable(target, out IGhostViewable viewable))
            {
                return;
            }

            bool interactive = TryGetComponent(out GhostAdminInteract admin) && admin.ServerMayOperate(conn);
            if (_viewing != null && _viewing != viewable)
                ServerCloseViewing();

            _viewing = viewable;
            _viewingTransform = target.transform;
            _nextRangeCheck = Time.unscaledTime + RangeCheckSeconds;
            viewable.ServerOpenForGhost(conn, interactive);
            if (interactive)
                GhostAdminInteract.ServerRecord(conn, $"object:{target.ObjectId}", target.name, "admin-interact-open", "opened a machine screen with Admin Interact on");
            else
                Log.Information(this, "Ghost of client {client} viewing {target}", Logs.ServerOnly, conn.ClientId, target.name);
        }

        /// <summary>The first screen on the target a ghost may open; a vending machine's wire panel sits beside its own screen.</summary>
        private static bool TryFindViewable(NetworkObject target, out IGhostViewable viewable)
        {
            foreach (IGhostViewable candidate in target.GetComponentsInChildren<IGhostViewable>())
            {
                if (candidate != null && candidate.GhostsMayView)
                {
                    viewable = candidate;
                    return true;
                }
            }

            viewable = null;
            return false;
        }

        private void ServerCloseViewing()
        {
            IGhostViewable viewing = _viewing;
            _viewing = null;
            _viewingTransform = null;
            if (viewing is Component component && component != null && Owner != null && Owner.IsValid)
                viewing.ServerCloseForGhost(Owner);
        }

        private void UpdateSubscription() => SetSubscribed(IsOwner);

        private void SetSubscribed(bool subscribed)
        {
            if (_subscribed == subscribed)
                return;

            if (subscribed)
            {
                InputSubSystem input = SubSystems.GetOrNull<InputSubSystem>();
                if (input == null)
                    return;

                _click = input.Inputs.Interactions.RunPrimary;
                _click.performed += HandleClick;
            }
            else if (_click != null)
            {
                _click.performed -= HandleClick;
            }

            _subscribed = subscribed;
        }
    }
}
