using System;
using FishNet.Connection;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Abilities;
using SS3D.Systems.Comms;
using SS3D.Systems.Rounds;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>
    /// An admin ghost's Admin Interact switch (<c>observer.md</c> §3, <c>admin-tools.md</c> §4), a slot on the ability
    /// bar that only administrators get. /tg/'s "AI Interact" admin toggle (<c>isAdminGhostAI</c>): while it is on, a
    /// machine screen the ghost opens works as it would for the AI, controls live and the lock skipped
    /// (<c>HAS_SILICON_ACCESS</c>). Off by default, as in /tg/, so watching a screen never changes it by accident (owner,
    /// 2026-12-20). The server keeps the switch and checks the role again on every use; every change it lets through goes
    /// to the admin log.
    /// </summary>
    public sealed class GhostAdminInteract : NetworkBehaviour, IAbilitySource
    {
        /// <summary>How often the owner checks whether its admin role arrived or went (permissions load after the ghost spawns).</summary>
        private const float RoleCheckSeconds = 1f;

        private readonly SyncVar<bool> _on = new();

        [SerializeField]
        private AbilityDefinition _definition;

        private bool _registered;
        private float _nextRoleCheck;

        public AbilityDefinition Definition => _definition;

        public bool IsActive => _on.Value;

        public bool IsLocked => false;

        public InputAction Hotkey => null;

        public event Action StateChanged;

        /// <summary>Recipes and tests: the slot's look.</summary>
        public void SetDefinition(AbilityDefinition definition) => _definition = definition;

        public void Activate()
        {
            if (IsOwner)
                CmdSetOn(!_on.Value);
        }

        /// <summary>
        /// Server: whether a screen <paramref name="conn"/> opens through this ghost works for them
        /// (<see cref="GhostViewRules.OpensInteractive"/>): the switch is on, they own this ghost, and they are still an
        /// administrator.
        /// </summary>
        public bool ServerMayOperate(NetworkConnection conn) =>
            conn != null && conn == Owner && GhostViewRules.OpensInteractive(_on.Value, ServerSettingsService.IsAdministrator(conn));

        /// <summary>
        /// Server: tells the admin log what an admin ghost did (admin-tools.md §1: who, what, to whom, when), through
        /// <see cref="EntitySubSystem.ServerAdminGhostActed"/> so Entities doesn't depend on Admin, and the server log too.
        /// </summary>
        public static void ServerRecord(NetworkConnection conn, string targetKey, string targetName, string key, string text)
        {
            Log.Information(typeof(GhostAdminInteract), "Admin ghost of client {client}: {text} ({target})", Logs.ServerOnly,
                conn != null ? conn.ClientId : -1, text, targetName);
            SubSystems.GetOrNull<EntitySubSystem>()?.RaiseServerAdminGhostActed(conn, targetKey, targetName, key, text);
        }

        public override void OnStartNetwork()
        {
            base.OnStartNetwork();
            _on.OnChange += HandleOnChanged;
        }

        public override void OnStopNetwork()
        {
            _on.OnChange -= HandleOnChanged;
            base.OnStopNetwork();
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

        private void Update()
        {
            if (!IsClientInitialized || !IsOwner || Time.unscaledTime < _nextRoleCheck)
                return;

            _nextRoleCheck = Time.unscaledTime + RoleCheckSeconds;
            UpdateRegistration();
        }

        // Owner-only (RequireOwnership). A player who is not an administrator is refused without a word; the role is the
        // server's, never the client's.
        [ServerRpc]
        private void CmdSetOn(bool on, NetworkConnection conn = null)
        {
            if (conn == null || conn != Owner || !ServerSettingsService.IsAdministrator(conn) || _on.Value == on)
                return;

            _on.Value = on;
            ServerRecord(conn, $"ghost:{ObjectId}", "their ghost", "admin-interact", on ? "turned Admin Interact on" : "turned Admin Interact off");
        }

        private void HandleOnChanged(bool previous, bool next, bool asServer)
        {
            if (!asServer)
                StateChanged?.Invoke();
        }

        private void UpdateRegistration() => SetRegistered(IsOwner && _definition != null && ClientSessionIsAdmin());

        private static bool ClientSessionIsAdmin() => LocalChatRole.IsAdmin();

        private void SetRegistered(bool registered)
        {
            if (_registered == registered)
                return;

            AbilitySubSystem abilities = SubSystems.GetOrNull<AbilitySubSystem>();
            if (abilities == null)
                return;

            _registered = registered;
            if (registered)
                abilities.Register(this);
            else
                abilities.Unregister(this);
        }
    }
}
