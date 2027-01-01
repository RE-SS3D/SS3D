using System;
using System.Collections.Generic;
using SS3D.Networking.Status;
using SS3D.UI.Shell.MainMenu;

namespace SS3D.Launcher
{
    /// <summary>The servers the menu lists, and their rows: a server and its latest status reply.</summary>
    public static class MainMenuServers
    {
        /// <summary>
        /// The project's own servers, listed under Public in every build. Use a host name, never an IP address:
        /// shipped builds keep this list, so a server that moves must keep its name.
        /// </summary>
        public static RecentServer[] Official() => new[]
        {
            new RecentServer { Name = "SS3D Official – US East", Host = "play.ss3d.space", Port = 1151 },
            new RecentServer { Name = "SS3D Test – EU West", Host = "ss3d.duckdns.org", Port = 1151 },
        };

        /// <summary>Every server on the list once: the remembered ones, then the official ones not among them.</summary>
        public static List<RecentServer> Listed(MainMenuState state)
        {
            List<RecentServer> servers = new(state.Recent);
            foreach (RecentServer official in Official())
            {
                if (state.Find(official.Id) == null)
                {
                    servers.Add(official);
                }
            }

            return servers;
        }

        /// <summary>A server on the list, or null. The remembered row wins: it holds the player's admin token.</summary>
        public static RecentServer Find(MainMenuState state, string id) => Listed(state).Find(server => server.Id == id);

        /// <summary>The Public section's rows.</summary>
        /// <param name="lastJoin">The latest join, or null: its refusal shows on the row it was for.</param>
        public static MainMenuServerPresentation[] PresentOfficial(IReadOnlyDictionary<string, ServerStatusResult> results, int localProtocol,
            MainMenuJoinAttempt lastJoin) =>
            Array.ConvertAll(Official(), server =>
            {
                if (lastJoin?.Id == server.Id)
                {
                    server.Refusal = lastJoin.Refusal;
                    server.RefusalTime = lastJoin.RefusalTime;
                }

                return Present(server, results.TryGetValue(server.Id, out ServerStatusResult result) ? result : null, false, localProtocol);
            });

        /// <param name="result">Latest reply, or null before the first check finished.</param>
        public static MainMenuServerPresentation Present(RecentServer server, ServerStatusResult? result, bool expanded, int localProtocol)
        {
            MainMenuServerPresentation row = new()
            {
                Id = server.Id,
                Address = server.Address,
                Refusal = server.Refusal,
                RefusalTime = server.RefusalTime,
                Expanded = expanded,
                AdminToken = server.AdminToken,
                State = Classify(result, localProtocol),
            };

            string reported = result is { Reachable: true } ? result.Value.Status.Name : "";
            row.Name = !string.IsNullOrWhiteSpace(server.Name) ? server.Name
                : !string.IsNullOrWhiteSpace(reported) ? reported
                : server.Address;
            if (result is { Reachable: true } reply)
            {
                row.RequiredVersion = reply.Status.Version;
                row.Players = reply.Status.PlayerCap > 0 ? $"{reply.Status.Players}/{reply.Status.PlayerCap}" : reply.Status.Players.ToString();
                row.Ping = $"{reply.PingMilliseconds} ms";
            }

            return row;
        }

        public static MainMenuServerState Classify(ServerStatusResult? result, int localProtocol)
        {
            if (result == null)
            {
                return MainMenuServerState.Checking;
            }

            if (!result.Value.Reachable)
            {
                return MainMenuServerState.Offline;
            }

            ServerStatus status = result.Value.Status;
            if (status.Protocol > localProtocol)
            {
                return MainMenuServerState.NeedsUpdate;
            }

            if (status.Protocol < localProtocol)
            {
                return MainMenuServerState.OlderVersion;
            }

            return status.IsFull ? MainMenuServerState.Full : MainMenuServerState.Compatible;
        }
    }
}
