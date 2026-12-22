#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using Coimbra.Services.Events;
using FishNet.Connection;
using FishNet.Managing.Server;
using FishNet.Object;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Permissions;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Observing;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;
using SS3D.Systems.Rounds.Events;
using UnityEngine;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// The admin inspector's network side (Documents/architecture/2026-12_admin-inspector.md). An Administrator opens a
    /// session on a target; the server sends the open tab's snapshot and re-sends it, four times a second, whenever it
    /// changes. Edits and undos name a row key. Every request but close re-checks the role and shares one limiter. The session ends
    /// on close, disconnect, losing the role, or the target going. Lives on the NetworkSystemsHub.
    /// </summary>
    public sealed class AdminInspectorSubSystem : NetworkSubSystem
    {
        public const int MaxKeyLength = 64;

        /// <summary>Inspector requests (open, tab, edit, undo) a client may send in a second, together (Decision 7).</summary>
        public const int MaxRequestsPerSecond = 10;
        private const float TickSeconds = 0.25f;

        private static RequestLimiter Limiter = new(MaxRequestsPerSecond);
        private static ServerManager SubscribedServer;

        private readonly Dictionary<int, InspectorSession> _sessions = new();
        private readonly List<InspectorSession> _tickScratch = new();
        private InspectorEngine _engine = new(new AdminActionLog());

        // The entity subsystem whose admin-ghost events this logs, kept to unsubscribe from the same one.
        private EntitySubSystem _ghostEvents;

        /// <summary>Client: the latest snapshot arrived; read <see cref="Current"/>.</summary>
        public event Action SnapshotReceived;

        /// <summary>Client: the server refused a request, with words for the panel's footer.</summary>
        public event Action<InspectRefusal, string> RequestRefused;

        /// <summary>Client: the server ended the session ("Airlock is no longer there").</summary>
        public event Action<string> SessionClosed;

        /// <summary>Client: the last snapshot, while a session is open.</summary>
        public InspectSnapshot Current { get; private set; }

        public bool HasCurrent { get; private set; }

        /// <summary>Server: this round's admin log, shared with console commands.</summary>
        public AdminActionLog ActionLog => _engine.Log;

        /// <summary>Server: the inspector logic, for the console command and tests.</summary>
        public InspectorEngine Engine => _engine;

        private static SimulationChannel Channel => SimulationClock.GetOrCreate("admin-inspector", TickSeconds, false);

        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            if (SubscribedServer != null)
            {
                SubscribedServer.OnRemoteConnectionState -= HandleRemoteConnectionState;
            }

            SubscribedServer = null;
            Limiter = new RequestLimiter(MaxRequestsPerSecond);
            return 0;
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
            _engine = new InspectorEngine(new AdminActionLog());
            Channel.Subscribe(TickServer);
            if (SubSystems.TryGet(out _ghostEvents))
            {
                _ghostEvents.ServerAdminGhostActed += HandleAdminGhostActed;
            }

            AddHandle(RoundStateUpdated.AddListener(HandleRoundStateUpdated));
            if (SubscribedServer != ServerManager)
            {
                if (SubscribedServer != null)
                {
                    SubscribedServer.OnRemoteConnectionState -= HandleRemoteConnectionState;
                }

                SubscribedServer = ServerManager;
                SubscribedServer.OnRemoteConnectionState += HandleRemoteConnectionState;
            }
        }

        public override void OnStopServer()
        {
            Channel.Unsubscribe(TickServer);
            if (_ghostEvents != null)
            {
                _ghostEvents.ServerAdminGhostActed -= HandleAdminGhostActed;
                _ghostEvents = null;
            }

            _sessions.Clear();
            base.OnStopServer();
        }

        public override void OnStopClient()
        {
            Current = default;
            HasCurrent = false;
            base.OnStopClient();
        }

        // ---- Client API (the panel, AdminInspectorUiSubSystem, calls these) ----

        public void Open(InspectTarget target) => CmdOpen(target);

        public void SetTab(InspectTab tab) => CmdSetTab((byte)tab);

        public void Edit(string key, InspectValue value) => CmdEdit(key, value);

        public void Undo(int entryId) => CmdUndo(entryId);

        public void Close()
        {
            Current = default;
            HasCurrent = false;
            CmdClose();
        }

        // ---- Server API ----

        /// <summary>Server: <paramref name="target"/>'s snapshot for one tab, or false when it doesn't resolve.</summary>
        public bool TryDescribe(InspectTarget target, InspectTab tab, string admin, out InspectSnapshot snapshot)
        {
            if (this.RefuseOnClient())
            {
                snapshot = default;
                return false;
            }

            if (!TryResolve(target, admin, out InspectSubject subject))
            {
                snapshot = default;
                return false;
            }

            snapshot = _engine.Snapshot(subject, tab);
            return true;
        }

        /// <summary>
        /// Server: the spawned object <paramref name="target"/> names, climbed to the root of a nested object (a body part to
        /// its body), or a tile of the loaded map (Decision 5's bounds check, <see cref="TileInspectorKind.IsOnMap"/>).
        /// </summary>
        public bool TryResolve(InspectTarget target, string admin, out InspectSubject subject, NetworkConnection connection = null)
        {
            if (this.RefuseOnClient())
            {
                subject = default;
                return false;
            }

            subject = default;
            if (target.Kind == InspectTargetKind.Tile)
            {
                if (!TileInspectorKind.IsOnMap(target.Tile))
                {
                    return false;
                }

                subject = new InspectSubject(InspectTarget.ForTile(target.Tile), null, null, admin, connection);
                return true;
            }

            if (target.Kind != InspectTargetKind.Object || ServerManager == null
                || !ServerManager.Objects.Spawned.TryGetValue(target.ObjectId, out NetworkObject networkObject) || networkObject == null)
            {
                return false;
            }

            NetworkObject root = RootOf(networkObject);
            subject = new InspectSubject(InspectTarget.ForObject(root.ObjectId), root.gameObject, root, admin, connection);
            return true;
        }

        /// <summary>Server: every admin looking at <paramref name="was"/> looks at <paramref name="now"/> from here on.</summary>
        public void ServerFollow(InspectTarget was, InspectTarget now)
        {
            foreach (InspectorSession session in _sessions.Values)
            {
                if (session.Target.Equals(was))
                {
                    session.Target = now;
                }
            }
        }

        /// <summary>A nested network object's outermost network parent; a spawned object parented at runtime stays itself.</summary>
        public static NetworkObject RootOf(NetworkObject networkObject)
        {
            NetworkObject current = networkObject;
            while (current.IsNested && current.transform.parent != null)
            {
                NetworkObject parent = current.transform.parent.GetComponentInParent<NetworkObject>();
                if (parent == null)
                {
                    break;
                }

                current = parent;
            }

            return current;
        }

        // ---- RPCs ----

        [AuthorityCheck(AuthorityKind.Admin, "Re-checks Administrator per request (IsAdministrator), rate-limited by RequestLimiter")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdOpen(InspectTarget target, NetworkConnection conn = null)
        {
            if (!TryAdmit(conn, out string ckey))
            {
                return;
            }

            if (!TryResolve(target, ckey, out InspectSubject subject, conn))
            {
                TargetRefused(conn, InspectRefusal.NoSuchTarget, "Nothing to inspect there");
                return;
            }

            InspectorSession session = new(conn, subject.Target, ckey);
            _sessions[conn.ClientId] = session;
            Push(session, true);
        }

        [AuthorityCheck(AuthorityKind.Admin, "Re-checks Administrator per request (IsAdministrator), rate-limited by RequestLimiter")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdSetTab(byte tab, NetworkConnection conn = null)
        {
            if (!TryAdmit(conn, out _) || !TryGetSession(conn, out InspectorSession session))
            {
                return;
            }

            if (tab > (byte)InspectTab.Log)
            {
                TargetRefused(conn, InspectRefusal.BadValue, "No such tab");
                return;
            }

            session.Tab = (InspectTab)tab;
            Push(session, true);
        }

        [AuthorityCheck(AuthorityKind.Admin, "Re-checks Administrator per request (IsAdministrator); key length and value bounded server-side")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdEdit(string key, InspectValue value, NetworkConnection conn = null)
        {
            if (!TryAdmit(conn, out string ckey) || !TryGetSession(conn, out InspectorSession session))
            {
                return;
            }

            if (string.IsNullOrEmpty(key) || key.Length > MaxKeyLength)
            {
                TargetRefused(conn, InspectRefusal.BadValue, "Bad row key");
                return;
            }

            if (!TryResolve(session.Target, ckey, out InspectSubject subject, conn))
            {
                End(session, $"{session.LastName} is no longer there");
                return;
            }

            if (!_engine.TryEdit(subject, key, value, out InspectRefusal refusal, out string detail))
            {
                TargetRefused(conn, refusal, detail);
            }

            Push(session, false);
        }

        [AuthorityCheck(AuthorityKind.Admin, "Re-checks Administrator per request (IsAdministrator); the entry must belong to the open target")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdUndo(int entryId, NetworkConnection conn = null)
        {
            if (!TryAdmit(conn, out string ckey) || !TryGetSession(conn, out InspectorSession session))
            {
                return;
            }

            if (!TryResolve(session.Target, ckey, out InspectSubject subject, conn))
            {
                End(session, $"{session.LastName} is no longer there");
                return;
            }

            if (!_engine.TryUndo(subject, entryId, out InspectRefusal refusal, out string detail))
            {
                TargetRefused(conn, refusal, detail);
            }

            Push(session, false);
        }

        [AuthorityCheck(AuthorityKind.Admin, "Only removes the caller's own session; not rate-limited, since it only frees state")]
        [ServerRpc(RequireOwnership = false)]
        private void CmdClose(NetworkConnection conn = null)
        {
            if (conn != null)
            {
                _sessions.Remove(conn.ClientId);
            }
        }

        [TargetRpc]
        private void TargetSnapshot(NetworkConnection conn, InspectSnapshot snapshot)
        {
            Current = snapshot;
            HasCurrent = true;
            SnapshotReceived?.Invoke();
        }

        [TargetRpc]
        private void TargetRefused(NetworkConnection conn, InspectRefusal reason, string detail)
        {
            RequestRefused?.Invoke(reason, detail);
        }

        [TargetRpc]
        private void TargetClosed(NetworkConnection conn, string reason)
        {
            Current = default;
            HasCurrent = false;
            SessionClosed?.Invoke(reason);
        }

        // ---- Server internals ----

        /// <summary>Admin and under the limit; refuses (and logs a non-admin) otherwise.</summary>
        private bool TryAdmit(NetworkConnection conn, out string ckey)
        {
            ckey = null;
            if (conn == null)
            {
                return false;
            }

            bool isAdmin = IsAdministrator(conn, out ckey);
            InspectRefusal? refusal = Admit(isAdmin, Limiter, conn.ClientId, Time.unscaledTimeAsDouble);
            if (refusal == null)
            {
                return true;
            }

            if (refusal == InspectRefusal.NotAdmin)
            {
                Log.Warning(this, "Refused admin inspector request from non-admin client {clientId} ({ckey})", Logs.ServerOnly, conn.ClientId, ckey ?? "-");
                TargetRefused(conn, InspectRefusal.NotAdmin, "Administrators only");
            }
            else
            {
                TargetRefused(conn, InspectRefusal.RateLimited, "Too many requests");
            }

            return false;
        }

        /// <summary>
        /// The gate every inspector request but close passes: null when admitted, else why not. The role is checked
        /// first, so a non-admin never spends an admin's budget.
        /// </summary>
        internal static InspectRefusal? Admit(bool isAdministrator, RequestLimiter limiter, int clientId, double now)
        {
            if (!isAdministrator)
            {
                return InspectRefusal.NotAdmin;
            }

            return limiter.TryTake(clientId, now) ? null : InspectRefusal.RateLimited;
        }

        private bool TryGetSession(NetworkConnection conn, out InspectorSession session)
        {
            if (_sessions.TryGetValue(conn.ClientId, out session))
            {
                return true;
            }

            TargetRefused(conn, InspectRefusal.NoSuchTarget, "Nothing is open");
            return false;
        }

        /// <summary>Server: an admin ghost switched Admin Interact or worked a machine (<see cref="GhostAdminInteract"/>).</summary>
        private void HandleAdminGhostActed(NetworkConnection conn, string targetKey, string targetName, string key, string text)
        {
            string admin = conn != null && SubSystems.TryGet(out PlayerSubSystem players) ? players.GetCkey(conn) : null;
            ActionLog.RecordAction(string.IsNullOrEmpty(admin) ? "unknown" : admin, targetKey, targetName, key, text);
        }

        private static bool IsAdministrator(NetworkConnection conn, out string ckey)
        {
            ckey = null;
            if (conn == null || !SubSystems.TryGet(out PlayerSubSystem players) || !SubSystems.TryGet(out PermissionSubSystem permissions))
            {
                return false;
            }

            ckey = players.GetCkey(conn);
            return !string.IsNullOrEmpty(ckey) && permissions.IsAtLeast(ckey, ServerRoleTypes.Administrator);
        }

        private void TickServer()
        {
            if (!IsServerInitialized || _sessions.Count == 0)
            {
                return;
            }

            _tickScratch.Clear();
            _tickScratch.AddRange(_sessions.Values);
            foreach (InspectorSession session in _tickScratch)
            {
                if (!session.Connection.IsActive)
                {
                    _sessions.Remove(session.Connection.ClientId);
                }
                else if (!IsAdministrator(session.Connection, out _))
                {
                    End(session, "You are no longer an administrator");
                }
                else
                {
                    Push(session, false);
                }
            }
        }

        /// <summary>Builds the session's open tab and sends it when it changed (or always, when <paramref name="force"/>).</summary>
        private void Push(InspectorSession session, bool force)
        {
            if (!TryResolve(session.Target, session.Admin, out InspectSubject subject, session.Connection))
            {
                End(session, $"{session.LastName} is no longer there");
                return;
            }

            InspectSnapshot snapshot;
            try
            {
                snapshot = _engine.Snapshot(subject, session.Tab);
            }
            catch (Exception e)
            {
                Log.Error(this, "Inspector couldn't build {target}: {error}", Logs.ServerOnly, session.Target.LogKey, e);
                End(session, "The inspector failed on this object");
                return;
            }

            session.LastName = string.IsNullOrEmpty(snapshot.Name) ? "It" : snapshot.Name;
            int signature = InspectorEngine.Signature(snapshot);
            if (!force && signature == session.Signature)
            {
                return;
            }

            session.Signature = signature;
            TargetSnapshot(session.Connection, snapshot);
        }

        private void End(InspectorSession session, string reason)
        {
            _sessions.Remove(session.Connection.ClientId);
            if (session.Connection.IsActive)
            {
                TargetClosed(session.Connection, reason);
            }
        }

        private void HandleRoundStateUpdated(ref EventContext context, in RoundStateUpdated e)
        {
            // Round-scoped: a new round starts with an empty log (Decision 8).
            if (e.RoundState == RoundState.Preparing)
            {
                _engine.Log.Clear();
            }
        }

        private static void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            if (args.ConnectionState != RemoteConnectionState.Stopped)
            {
                return;
            }

            Limiter.Forget(conn.ClientId);
            if (SubSystems.TryGet(out AdminInspectorSubSystem inspector))
            {
                inspector._sessions.Remove(conn.ClientId);
            }
        }

        /// <summary>One admin's open inspector.</summary>
        private sealed class InspectorSession
        {
            public InspectorSession(NetworkConnection connection, InspectTarget target, string admin)
            {
                Connection = connection;
                Target = target;
                Admin = admin;
            }

            public NetworkConnection Connection { get; }
            public InspectTarget Target { get; set; }
            public string Admin { get; }
            public InspectTab Tab { get; set; }
            public int Signature { get; set; }
            public string LastName { get; set; } = "It";
        }
    }
}
