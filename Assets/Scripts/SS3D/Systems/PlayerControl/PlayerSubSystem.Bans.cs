using System;
using System.Collections.Generic;
using System.Linq;
using FishNet.Connection;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Networking;
using SS3D.Permissions;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// The ban list at the door (admin-tools.md §7): a banned login ends before it gets a player or a body. No log line here
    /// or in <c>Moderation</c> may hold an address.
    /// </summary>
    public sealed partial class PlayerSubSystem
    {
        /// <summary>Server: the bans in force, read when the server starts. Null on a client.</summary>
        public BanList Bans { get; private set; }

        /// <summary>Server: each connected player's name and address, for <see cref="BanRules.AddressToKeep"/>.</summary>
        public IEnumerable<KeyValuePair<string, string>> ConnectedAddresses() => this.RefuseOnClient()
            ? Enumerable.Empty<KeyValuePair<string, string>>()
            : OnlinePlayers.Where(player => player.Owner.IsActive)
                .Select(player => new KeyValuePair<string, string>(player.Ckey, player.Owner.GetAddress()));

        private void LoadBans()
        {
            if (this.RefuseOnClient()) return;
            string path = Paths.GetPath(GamePaths.Data, true) + PersistencePaths.Bans;
            Bans = new BanList(new BanStore(path), () => DateTimeOffset.UtcNow.ToUnixTimeSeconds());
            if (Bans.Problem != null) Log.Error(this, "Ban list: {problem}", Logs.Important, Bans.Problem);
        }

        /// <summary>Server: sends a banned login away, telling them why, and returns true.</summary>
        private bool RefuseBanned(NetworkConnection conn, string ckey)
        {
            if (this.RefuseOnClient()) return true;
            if (conn.IsHost) return false;

            string address = conn.GetAddress();
            Ban ban = Bans.FindFor(ckey, address);
            if (ban == null)
            {
                Bans.Remember(ckey, address);
                return false;
            }

            // Their token was checked just before this. Without tokens an admin name proves nothing, so the ban holds.
            if (AdminTokens.AreEnforced(IsServerOnlyInitialized) && SubSystems.TryGet(out PermissionSubSystem permissions)
                && permissions.IsAtLeast(ckey, ServerRoleTypes.Administrator))
            {
                Log.Warning(this, "Admin {ckey} logged in past ban #{ban}", Logs.Important, ckey, ban.id);
                return false;
            }

            Log.Warning(this, "Rejected login from client {clientId}: {ckey} is stopped by ban #{ban}", Logs.Important, conn.ClientId, ckey, ban.id);
            ConnectionNotices.Disconnect(conn, DisconnectCode.Banned, BanRules.RefusalText(ban, DateTimeOffset.UtcNow.ToUnixTimeSeconds()));
            return true;
        }

#if UNITY_EDITOR
        /// <summary>Tests and films only: another ban list, so the server's own file is never written.</summary>
        public void UseBansForTesting(BanList bans)
        {
            if (this.RefuseOnClient()) return;
            Bans = bans;
        }
#endif
    }
}
