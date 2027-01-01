using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.Comms;
using SS3D.Systems.Entities;
using SS3D.Systems.Roles;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// What the round-end loop of <see cref="RoundSubSystem"/> needs that holds none of its state: the outcome's roster and
    /// mode name, and the admin notice a beat action posts. Server only.
    /// </summary>
    internal static class RoundEndSupport
    {
        /// <summary>The gamemode asset name, as players know the mode.</summary>
        public static string ModeDisplayName(string gamemodeName) =>
            gamemodeName switch
            {
                null or "" or "unknown" => "",
                "Extended" => "Extended",
                _ when gamemodeName.IndexOf("nuke", StringComparison.OrdinalIgnoreCase) >= 0 => "Nuclear Emergency",
                _ => gamemodeName,
            };

        /// <summary>Everyone who took a body, as their current body stands: a ghost counts as dead; observers are left out.</summary>
        public static List<RoundOutcomePlayer> CollectRoster()
        {
            List<RoundOutcomePlayer> roster = new();
            if (!SubSystems.TryGet(out EntitySubSystem entities))
                return roster;

            SubSystems.TryGet(out RoleSubSystem roles);
            foreach (Entity entity in entities.SpawnedPlayers)
            {
                Player player = entity != null && entity.Mind != null ? entity.Mind.player.Value : null;
                // Observers never took a body; the summary shows them as not having played.
                if (player == null || entities.IsObserver(player))
                    continue;

                roster.Add(new RoundOutcomePlayer
                {
                    Ckey = player.Ckey,
                    Name = entity.Mind.DisplayName,
                    Job = roles != null && roles.TryGetRole(player, out RoleData role) ? role.Name : "",
                    Alive = entity is Human, // A ghost isn't, nor a player an admin left in a rat.
                    Antagonist = roles != null && roles.IsOperative(player),
                });
            }

            return roster;
        }

        /// <summary>Adds what the crew got done besides: the mail it delivered.</summary>
        public static RoundOutcome WithCrewNote(RoundOutcome outcome)
        {
            outcome.CrewNote = SubSystems.TryGet(out CargoShuttleSubSystem cargo) ? cargo.ServerMail.Summary : "";
            return outcome;
        }

        /// <summary>Logs <paramref name="notice"/> and posts it to Admin chat.</summary>
        public static void NoticeAdmins(object source, string notice)
        {
            Log.Information(source, notice, Logs.ServerOnly);
            if (SubSystems.TryGet(out CommsSubSystem comms))
                comms.PostOocSystem(OocChannel.Admin, notice);
        }
    }
}
