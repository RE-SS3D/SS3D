using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Core.Behaviours;
using SS3D.Logging;
using SS3D.Networking;
using SS3D.Permissions;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Rounds;

namespace SS3D.Systems.Admin
{
    /// <summary>
    /// Kick, ban and unban on the server (admin-tools.md §7), for the console commands. Each returns false when it did
    /// nothing, with the answer for the admin. The rules are <see cref="BanRules"/>; the list is <see cref="PlayerSubSystem.Bans"/>.
    /// </summary>
    public static class Moderation
    {
        private const int MaxListed = 40;

        /// <summary>Ends a connected player's connection, telling them why. Their body stays, and they may rejoin at once.</summary>
        public static bool Kick(string admin, string who, string reason, out string answer)
        {
            if (!TryGetServer(out PlayerSubSystem players, out answer))
            {
                return false;
            }

            // The exact name first: "Ann" and "ann" may both be here.
            Player target = players.OnlinePlayers.Where(player => BanRules.SameName(player.Ckey, who))
                .OrderByDescending(player => player.Ckey == who).FirstOrDefault();
            if (target == null)
            {
                answer = $"{who} isn't connected.";
                return false;
            }

            if (!MayActOn(players, admin, target.Ckey, out answer))
            {
                return false;
            }

            reason = BanRules.CleanReason(reason);
            ConnectionNotices.Disconnect(target.Owner, DisconnectCode.Kicked, reason.Length > 0 ? reason + "." : null);
            answer = $"Kicked {target.Ckey}.";
            Notice($"{admin} kicked {target.Ckey}{(reason.Length > 0 ? ": " + reason : string.Empty)}.");
            return true;
        }

        /// <summary>Bans a name, connected or not, with its address when that may be kept, and ends its connections.</summary>
        public static bool Ban(string admin, string who, string length, string reason, out string answer)
        {
            if (!TryGetServer(out PlayerSubSystem players, out answer))
            {
                return false;
            }

            if (!BanRules.TryParseLength(length, out long seconds, out answer))
            {
                return false;
            }

            if (BanRules.CleanReason(reason).Length == 0 || BanRules.NameKey(who).Length == 0)
            {
                answer = "A ban needs a name and a reason.";
                return false;
            }

            if (!MayActOn(players, admin, who, out answer))
            {
                return false;
            }

            string address = BanRules.AddressToKeep(who, players.Bans.LastAddress(who), players.ConnectedAddresses());
            int round = SubSystems.TryGet(out RoundSubSystem rounds) ? rounds.RoundId : 0;
            Ban ban = players.Bans.Add(who, address, reason, admin, seconds, round, out string saveError);
            string refusal = BanRules.RefusalText(ban, ban.bannedAt);
            // Whoever else the name stops goes too, but not someone this admin couldn't ban: an Ann, when it was "ann_".
            foreach (Player player in players.OnlinePlayers.Where(player => BanRules.SameName(player.Ckey, who)
                && MayActOn(players, admin, player.Ckey, out _)).ToArray())
            {
                ConnectionNotices.Disconnect(player.Owner, DisconnectCode.Banned, refusal);
            }

            string span = ban.IsPermanent ? "for good" : "for " + BanRules.Describe(seconds);
            answer = $"Banned {who} {span} (ban #{ban.id}, {(ban.HasAddress ? "name and address" : "name only")}).{Unsaved(saveError)}";
            Notice($"{admin} banned {who} {span}: {ban.reason}. Ban #{ban.id}.");
            return true;
        }

        /// <param name="who">A name, or a ban's number as <c>#12</c>.</param>
        public static bool Unban(string admin, string who, out string answer)
        {
            if (!TryGetServer(out PlayerSubSystem players, out answer))
            {
                return false;
            }

            Ban ban = players.Bans.Lift(who, out string saveError);
            if (ban == null)
            {
                answer = $"No ban for {who}. See banlist.";
                return false;
            }

            answer = $"Unbanned {ban.ckey} (ban #{ban.id}).{Unsaved(saveError)}";
            Notice($"{admin} lifted ban #{ban.id} on {ban.ckey}.");
            return true;
        }

        /// <summary>The bans in force, the newest <see cref="MaxListed"/> of them, one a line.</summary>
        public static bool List(out string answer)
        {
            if (!TryGetServer(out PlayerSubSystem players, out answer))
            {
                return false;
            }

            long now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            IReadOnlyList<Ban> bans = players.Bans.InForce();
            int skipped = Math.Max(0, bans.Count - MaxListed);
            answer = bans.Count == 0 ? "Nobody is banned." : string.Join("\n", bans.Skip(skipped).Select(ban => BanRules.ListLine(ban, now)));
            if (skipped > 0)
            {
                answer = $"{skipped} older bans not shown.\n{answer}";
            }

            if (players.Bans.Problem != null)
            {
                answer = $"{players.Bans.Problem}\n{answer}";
            }

            return true;
        }

        private static string Unsaved(string error) =>
            error == null ? string.Empty : $" It couldn't be saved ({error}), so it only lasts until the server stops.";

        private static bool TryGetServer(out PlayerSubSystem players, out string answer)
        {
            answer = null;
            if (SubSystems.TryGet(out players) && !players.RefuseOnClient() && players.Bans != null)
            {
                return true;
            }

            answer = "No server is running here.";
            return false;
        }

        private static bool MayActOn(PlayerSubSystem players, string admin, string who, out string refusal)
        {
            PermissionSubSystem permissions = SubSystems.Get<PermissionSubSystem>();
            permissions.TryGetUserRole(admin, out ServerRoleTypes role);
            bool isHere = players.OnlinePlayers.Any(player => player.Ckey == who);
            bool isHost = players.OnlinePlayers.Any(player => player.Owner.IsHost && BanRules.IsMeant(player.Ckey, who, isHere));
            return BanRules.MayActOn(role, BanRules.RoleOf(who, permissions.ExportUserPermissions(), isHere), BanRules.IsMeant(admin, who, isHere),
                isHost, out refusal);
        }

        /// <summary>Only admins are told, as on /tg/.</summary>
        private static void Notice(string text)
        {
            Log.Information(typeof(Moderation), "{notice}", Logs.ServerOnly, text);
            if (SubSystems.TryGet(out CommsSubSystem comms))
            {
                comms.PostOocSystem(OocChannel.Admin, text);
            }
        }
    }
}
