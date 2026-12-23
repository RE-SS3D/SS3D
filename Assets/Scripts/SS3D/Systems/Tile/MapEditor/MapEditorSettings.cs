using FishNet.Connection;
using FishNet.Object;
using FishNet.Transporting;
using SS3D.Attributes;
using SS3D.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using UnityEngine;
using SS3D.Core;

namespace SS3D.Systems.Tile.MapEditor
{
    /// <summary>
    /// Builder-facing map editor settings that outlive the editor overlay, so a map can be play-tested
    /// right after closing it: always-powered light fixtures (server-wide) and per-builder invincibility. Invincibility
    /// is also switched from outside the editor, by the editor toolbar's Invulnerable toggle (<see cref="RequestInvincible"/>)
    /// and the <c>invulnerable</c> console command (<see cref="ServerSetInvincible"/>); the editor's switch follows.
    /// </summary>
    public sealed partial class MapEditorSubSystem
    {
        public override void OnStartServer()
        {
            base.OnStartServer();
            ServerManager.OnRemoteConnectionState += HandleRemoteConnectionState;
        }

        public override void OnStopServer()
        {
            base.OnStopServer();
            // Invincibility outlives closing the editor, but not the session.
            EntityInvincibility.ResetAll();
            ResetAuthoringState();
            SystemsViews.Clear();
            SystemsViewServer.ServerStopped();
            ServerInteractionSteps.Wrap = null;
            ServerManager.OnRemoteConnectionState -= HandleRemoteConnectionState;
            LightingDevBypass.MapEditorOverride = false;
        }

        public override void OnStopClient()
        {
            base.OnStopClient();
            // A client that leaves must not carry its mirror into the next server it joins.
            EntityInvincibility.ForgetLocal();
        }

        private void HandleRemoteConnectionState(NetworkConnection conn, RemoteConnectionStateArgs args)
        {
            // FishNet reuses client ids; never let a new joiner inherit a builder's invincibility or open editor.
            if (args.ConnectionState == RemoteConnectionState.Stopped)
            {
                EntityInvincibility.ClearServer(conn.ClientId);
                SetEditing(conn.ClientId, false);
                SystemsViewEditorOpenChanged(conn, false);
            }
        }

        /// <summary>Invincible defaults on; push it the first time the editor opens this session, unless it was set already.</summary>
        private void ApplySessionSettingsOnOpen()
        {
            if (!EntityInvincibility.EditorSettingSent)
                RequestInvincible(_viewModel.Invincible);
        }

        /// <summary>Client: ask the server to make this player invincible or not; opening the editor later leaves it so.</summary>
        public void RequestInvincible(bool enabled)
        {
            EntityInvincibility.EditorSettingSent = true;
            RpcSetInvincible(enabled, LocalConnection);
        }

        public void ServerSetInvincible(NetworkConnection conn, bool enabled)
        {
            EntityInvincibility.SetServer(conn.ClientId, enabled);
            TargetSetInvincible(conn, enabled);
        }

        private void OnAlwaysPowerLightsChanged(bool value)
        {
            _viewModel.AlwaysPowerLights = value;
            RpcSetAlwaysPowerLights(value, LocalConnection);
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcSetAlwaysPowerLights(bool enabled, NetworkConnection conn = null)
        {
            if (!MapEditorPermissions.TryAuthorize(conn))
                return;

            LightingDevBypass.MapEditorOverride = enabled;
            LightPower.RefreshAllFixtures();
        }

        [AuthorityCheck(AuthorityKind.MapEditorPermission)]
        [ServerRpc(RequireOwnership = false)]
        private void RpcSetInvincible(bool enabled, NetworkConnection conn = null)
        {
            if (conn == null || !MapEditorPermissions.TryAuthorize(conn))
                return;

            // Sandbox players stay vulnerable while editing; the answer corrects the client's mirror.
            ServerSetInvincible(conn, enabled && MapEditorPermissions.MayToggleInvincibility(conn));
        }

        [TargetRpc]
        private void TargetSetInvincible(NetworkConnection conn, bool enabled)
        {
            EntityInvincibility.MirrorServer(enabled);
            _viewModel.Invincible = enabled;
        }
    }
}
