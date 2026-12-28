using FishNet.Connection;
using FishNet.Object;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Systems.Health;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The player lets their own body fall (K, <see cref="InputSubSystem.FallDown"/>) and lies limp until they press it again.
    /// The server decides: a standing body on a floor falls as in any timed knockdown, whose time this keeps from running out,
    /// so a stun, a hit or the wind still adds its own time and health still takes the body over.
    /// </summary>
    [RequireComponent(typeof(Ragdoll))]
    public sealed class FallDownAction : NetworkBehaviour
    {
        /// <summary>The least time on the floor, seconds: a second press before it gets up only then.</summary>
        public const float MinSeconds = 1f;

        /// <summary>How much knockdown time is kept in hand while the body stays down, seconds.</summary>
        private const float HoldSeconds = 0.25f;

        private const int MaxRequestsPerSecond = 4;

        /// <summary>Where the fall's push comes from: behind the body at chest height, metres, so it goes over forward.</summary>
        private static readonly Vector3 PushFrom = new(0f, 1.2f, -0.5f);

        private readonly RequestLimiter _limiter = new(MaxRequestsPerSecond);

        private Ragdoll _ragdoll;
        private HumanHealthController _health;
        private InputAction _key;

        /// <summary>Server: the body lies down because its player chose to, until they choose to get up.</summary>
        public bool StaysDown { get; private set; }

        private void Awake()
        {
            _ragdoll = GetComponent<Ragdoll>();
            _health = GetComponent<HumanHealthController>();
        }

        public override void OnStopServer()
        {
            StaysDown = false;
            _limiter.Clear();
            base.OnStopServer();
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            UpdateKey();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            UpdateKey();
        }

        public override void OnStopClient()
        {
            ReleaseKey();
            base.OnStopClient();
        }

        private void OnEnable() => UpdateKey();

        private void OnDisable() => ReleaseKey();

        private void Update()
        {
            if (!StaysDown || !IsServerInitialized)
            {
                return;
            }

            // Critical or death took the body over. Downed waits for the knockdown to run out (HealthBodyPresentation), so
            // the hold ends here for it: the body then lies Downed and crawls without another press.
            if (!_ragdoll.IsKnockdownTimed || (_health != null && _health.Snapshot.State == HealthState.Downed))
            {
                StaysDown = false;
                return;
            }

            ServerHoldDown();
        }

        /// <summary>Server: tops the knockdown's time up while the body lies by choice, so nothing that shortens it gets it up.</summary>
        public void ServerHoldDown()
        {
            if (this.RefuseOnClient()) return;
            if (StaysDown && _ragdoll.IsKnockdownTimed)
            {
                _ragdoll.ServerKnockdownAtLeast(HoldSeconds);
            }
        }

        /// <summary>Server: falls when standing, gets up when lying by choice; otherwise nothing.</summary>
        public void ServerToggle()
        {
            if (this.RefuseOnClient()) return;
            if (StaysDown)
            {
                // The knockdown's last moments run out, and the body gets up as from any other.
                StaysDown = false;
                return;
            }

            // The same footing a slip needs: up, alive, not getting up, and not over open space.
            if (!SlipLaunch.CanSlip(_ragdoll) || _ragdoll.IsStowed())
            {
                return;
            }

            _ragdoll.ServerKnockdownAtLeast(MinSeconds, transform.TransformPoint(PushFrom));
            StaysDown = _ragdoll.IsKnockdownTimed;
        }

        private void HandleKey(InputAction.CallbackContext context)
        {
            if (IsOwner && !InputInterface.IsCapturingText)
            {
                CmdToggle();
            }
        }

        // Owner-only (RequireOwnership); the server decides from its own state whether the body may fall.
        [ServerRpc]
        private void CmdToggle(NetworkConnection conn = null)
        {
            if (conn != null && _limiter.TryTake(conn.ClientId, Time.realtimeSinceStartupAsDouble))
            {
                ServerToggle();
            }
        }

        private void UpdateKey()
        {
            // Not while switched off (a dead body): no OnDisable would follow to let the key go.
            if (!IsOwner || !isActiveAndEnabled)
            {
                ReleaseKey();
                return;
            }

            if (_key == null && SubSystems.TryGet(out InputSubSystem input) && input != null)
            {
                _key = input.FallDown;
                _key.performed += HandleKey;
            }
        }

        private void ReleaseKey()
        {
            if (_key != null)
            {
                _key.performed -= HandleKey;
                _key = null;
            }
        }
    }
}
