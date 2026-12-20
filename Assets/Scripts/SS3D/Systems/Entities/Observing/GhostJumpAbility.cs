#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using FishNet.Connection;
using FishNet.Managing.Server;
using FishNet.Object;
using FishNet.Transporting;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Abilities;
using SS3D.Systems.Entities.Humanoid;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// A ghost's jump to a player (<c>observer.md</c> §3), its slot on the ability bar (<c>main-hud.md</c> §8a). Using
    /// the slot opens the picker and asks the server for the list; the server sends it to this ghost's owner only.
    /// Picking a row asks the server to jump; the server checks the pick again and moves the ghost. The same list serves
    /// the follow (<see cref="GhostFollowAbility"/>, /tg/'s orbit menu): opened in <see cref="GhostPickerMode.Follow"/>, a
    /// pick asks the server to follow, and the server tells the owner's <see cref="GhostOrbit"/> to begin. Lives on the
    /// ghost prefab, so a living body never has it.
    /// </summary>
    public sealed class GhostJumpAbility : NetworkBehaviour, IAbilitySource
    {
        /// <summary>List and jump requests a client may send in a second, together; the rest are dropped without an answer.</summary>
        public const int MaxRequestsPerSecond = 4;

        /// <summary>Server: one request budget per client over list and jump requests, across every ghost it owns.</summary>
        private static RequestLimiter Limiter = new(MaxRequestsPerSecond);
        private static ServerManager SubscribedServer;

        [SerializeField]
        private AbilityDefinition _definition;

        /// <summary>Server scratch for <see cref="GhostJumpRoster.Gather"/>.</summary>
        private readonly List<GhostJumpRoster.Target> _targets = new();

        private GhostRosterEntry[] _roster = Array.Empty<GhostRosterEntry>();
        private bool _pickerOpen;
        private GhostPickerMode _mode = GhostPickerMode.Jump;
        private bool _registered;

        public AbilityDefinition Definition => _definition;

        /// <summary>The picker is open for a jump: the jump's slot draws as active.</summary>
        public bool IsActive => _pickerOpen && _mode == GhostPickerMode.Jump;

        /// <summary>The picker is open, for a jump or a follow.</summary>
        public bool PickerOpen => _pickerOpen;

        /// <summary>What a pick in the open picker does.</summary>
        public GhostPickerMode Mode => _mode;

        public bool IsLocked => false;

        /// <summary>None: the jump has only its slot's key.</summary>
        public InputAction Hotkey => null;

        public event Action StateChanged;

        /// <summary>Client: raised when a new list arrives; read <see cref="Roster"/>.</summary>
        public event Action RosterReceived;

        /// <summary>Client: the one-line result of a jump ("Jumped to X", "X is no longer there").</summary>
        public event Action<string> ResultReceived;

        /// <summary>Client: the last list the server sent, in display order.</summary>
        public IReadOnlyList<GhostRosterEntry> Roster => _roster;

        /// <summary>Client: the last result line; empty before the first jump.</summary>
        public string LastResultLine { get; private set; } = string.Empty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            if (SubscribedServer != null)
                SubscribedServer.OnRemoteConnectionState -= HandleRemoteConnectionState;

            SubscribedServer = null;
            Limiter = new RequestLimiter(MaxRequestsPerSecond);
        }

        /// <summary>Recipes and tests: the slot's look.</summary>
        public void SetDefinition(AbilityDefinition definition) => _definition = definition;

        /// <summary>The slot was pressed: opens the picker for a jump (asking for a fresh list) or closes it.</summary>
        public void Activate()
        {
            if (IsActive)
                SetPickerOpen(false);
            else
                OpenPicker(GhostPickerMode.Jump);
        }

        /// <summary>Client: opens the picker so a pick does <paramref name="mode"/>; an open picker switches to it.</summary>
        public void OpenPicker(GhostPickerMode mode)
        {
            if (_pickerOpen && _mode == mode)
                return;

            _mode = mode;
            if (_pickerOpen)
                StateChanged?.Invoke();
            else
                SetPickerOpen(true);
        }

        /// <summary>Client: opens or closes the picker; opening asks the server for the list (a snapshot, /tg/ orbit).</summary>
        public void SetPickerOpen(bool open)
        {
            if (_pickerOpen == open)
                return;

            _pickerOpen = open;
            if (open)
                RequestRoster();

            StateChanged?.Invoke();
        }

        /// <summary>Owner: asks the server for the list of players to jump to.</summary>
        public void RequestRoster()
        {
            if (IsOwner)
                CmdRequestRoster();
        }

        /// <summary>Owner: a row of <see cref="Roster"/> was picked: jumps or follows, as the picker was opened for.</summary>
        public void Pick(int objectId)
        {
            if (_mode == GhostPickerMode.Follow)
                Follow(objectId);
            else
                JumpTo(objectId);
        }

        /// <summary>Owner: asks the server to jump to <paramref name="objectId"/>, a row of <see cref="Roster"/>, and closes the picker.</summary>
        public void JumpTo(int objectId)
        {
            if (!IsOwner)
                return;

            // A jump is the ghost moving itself: a follow ends.
            if (TryGetComponent(out GhostOrbit orbit))
                orbit.Stop();

            CmdJump(objectId);
            SetPickerOpen(false);
        }

        /// <summary>Owner: asks the server to follow <paramref name="objectId"/>, a row of <see cref="Roster"/>, and closes the picker.</summary>
        public void Follow(int objectId)
        {
            if (!IsOwner)
                return;

            CmdFollow(objectId);
            SetPickerOpen(false);
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            if (SubscribedServer == ServerManager)
                return;

            if (SubscribedServer != null)
                SubscribedServer.OnRemoteConnectionState -= HandleRemoteConnectionState;

            SubscribedServer = ServerManager;
            SubscribedServer.OnRemoteConnectionState += HandleRemoteConnectionState;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();
            UpdateRegistration();
        }

        public override void OnOwnershipClient(NetworkConnection prevOwner)
        {
            base.OnOwnershipClient(prevOwner);
            UpdateRegistration();
        }

        public override void OnStopClient()
        {
            SetRegistered(false);
            base.OnStopClient();
        }

        // Owner-only (RequireOwnership); ServerAllows also checks the station and the rate limit.
        [ServerRpc]
        private void CmdRequestRoster(NetworkConnection conn = null)
        {
            if (!ServerAllows(conn, out string refusal))
            {
                if (refusal != null)
                    TargetResult(conn, GhostJumpOutcome.NotAllowed, 0);
                return;
            }

            GhostJumpRoster.Gather(_targets);
            List<GhostRosterEntry> roster = GhostJumpRules.BuildRoster(Candidates(), ObjectId, GhostJumpRoster.RespawnEnabled());
            TargetRoster(conn, roster.ToArray());
        }

        // Owner-only; the target id is only looked up among the server's own players, never trusted.
        [ServerRpc]
        private void CmdJump(int objectId, NetworkConnection conn = null)
        {
            if (!ServerAllows(conn, out string refusal))
            {
                if (refusal != null)
                    TargetResult(conn, GhostJumpOutcome.NotAllowed, objectId);
                return;
            }

            GhostJumpRoster.Gather(_targets);
            bool found = GhostJumpRoster.TryFind(_targets, objectId, out GhostJumpRoster.Target target);
            GhostJumpOutcome outcome = GhostJumpRules.CheckTarget(found, target.Candidate, ObjectId);
            if (outcome == GhostJumpOutcome.Jumped && target.Root != null && TryGetComponent(out HumanoidGhostController ghost))
            {
                bool targetIsGhost = target.Candidate.Kind == GhostJumpCandidateKind.Ghost;
                ghost.ServerTeleport(GhostJumpRules.Landing(target.Root.position, targetIsGhost));
                Log.Information(this, "Ghost of client {client} jumped to {target}", Logs.ServerOnly,
                    conn.ClientId, string.IsNullOrEmpty(target.Candidate.Name) ? target.Candidate.Account : target.Candidate.Name);
            }
            else if (outcome == GhostJumpOutcome.Jumped)
            {
                outcome = GhostJumpOutcome.NoLongerThere;
            }

            TargetResult(conn, outcome, objectId);
        }

        // Owner-only; as the jump, the target is looked up among the server's own players. The owner moves the ghost
        // (GhostOrbit), as it already does for all ghost movement.
        [ServerRpc]
        private void CmdFollow(int objectId, NetworkConnection conn = null)
        {
            if (!ServerAllows(conn, out string refusal))
            {
                if (refusal != null)
                    TargetFollowResult(conn, GhostJumpOutcome.NotAllowed, objectId);
                return;
            }

            GhostJumpRoster.Gather(_targets);
            bool found = GhostJumpRoster.TryFind(_targets, objectId, out GhostJumpRoster.Target target);
            GhostJumpOutcome outcome = GhostJumpRules.CheckTarget(found, target.Candidate, ObjectId);
            if (outcome == GhostJumpOutcome.Jumped && target.Root != null && TryGetComponent(out GhostOrbit orbit))
            {
                orbit.TargetBegin(conn, objectId);
                Log.Information(this, "Ghost of client {client} follows {target}", Logs.ServerOnly,
                    conn.ClientId, string.IsNullOrEmpty(target.Candidate.Name) ? target.Candidate.Account : target.Candidate.Name);
            }
            else if (outcome == GhostJumpOutcome.Jumped)
            {
                outcome = GhostJumpOutcome.NoLongerThere;
            }

            TargetFollowResult(conn, outcome, objectId);
        }

        [TargetRpc]
        private void TargetFollowResult(NetworkConnection conn, GhostJumpOutcome outcome, int objectId)
        {
            LastResultLine = GhostOrbitRules.ResultLine(outcome, RosterName(objectId));
            ResultReceived?.Invoke(LastResultLine);
        }

        private string RosterName(int objectId)
        {
            foreach (GhostRosterEntry entry in _roster)
            {
                if (entry.ObjectId == objectId)
                    return entry.Name;
            }

            return string.Empty;
        }

        [TargetRpc]
        private void TargetRoster(NetworkConnection conn, GhostRosterEntry[] roster)
        {
            GhostRosterClient.CountReceived();
            _roster = roster ?? Array.Empty<GhostRosterEntry>();
            RosterReceived?.Invoke();
        }

        [TargetRpc]
        private void TargetResult(NetworkConnection conn, GhostJumpOutcome outcome, int objectId)
        {
            string name = string.Empty;
            foreach (GhostRosterEntry entry in _roster)
            {
                if (entry.ObjectId == objectId)
                {
                    name = entry.Name;
                    break;
                }
            }

            LastResultLine = GhostJumpRules.ResultLine(outcome, name);
            ResultReceived?.Invoke(LastResultLine);
        }

        /// <summary>
        /// Server: the caller owns this ghost, a station is loaded, and the caller is under the rate limit. A request
        /// over the limit is dropped without an answer (<paramref name="refusal"/> null).
        /// </summary>
        private bool ServerAllows(NetworkConnection conn, out string refusal)
        {
            return GhostJumpRules.ServerAllows(conn != null && conn == Owner, () => WithinRateLimit(conn),
                TryGetComponent(out HumanoidGhostController _), GhostJumpRoster.StationLoaded(), out refusal);
        }

        private bool WithinRateLimit(NetworkConnection conn)
        {
            if (Limiter.TryTake(conn.ClientId, Time.realtimeSinceStartupAsDouble))
                return true;

            Log.Information(this, "Ghost jump request from client {client} dropped: over the rate limit", Logs.ServerOnly, conn.ClientId);
            return false;
        }

        private IEnumerable<GhostJumpCandidate> Candidates()
        {
            foreach (GhostJumpRoster.Target target in _targets)
                yield return target.Candidate;
        }

        private void UpdateRegistration() => SetRegistered(IsOwner && _definition != null);

        private void SetRegistered(bool registered)
        {
            if (_registered == registered)
                return;

            AbilitySubSystem abilities = SubSystems.GetOrNull<AbilitySubSystem>();
            if (abilities == null)
                return;

            _registered = registered;
            if (registered)
            {
                abilities.Register(this);
            }
            else
            {
                if (_pickerOpen)
                {
                    _pickerOpen = false;
                    StateChanged?.Invoke();
                }

                abilities.Unregister(this);
            }
        }

        private static void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState == RemoteConnectionState.Stopped)
                Limiter.Forget(conn.ClientId);
        }
    }
}
