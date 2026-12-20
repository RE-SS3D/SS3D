#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using UnityEngine;

namespace SS3D.Networking
{
    /// <summary>
    /// Wire-compatibility number checked by <see cref="ProtocolVersionAuthenticator"/> before a
    /// client may talk to the server. Nobody edits it: a change that means a build can no longer talk
    /// to the previous one (new/renamed NetworkBehaviours or SyncVars, changed RPC/broadcast signatures,
    /// FishNet upgrades) ends a commit message with a <c>Protocol-Bump: yes</c> trailer. The build counts
    /// those trailers since <see cref="Anchor"/> into the generated BuildInfo file, so two PRs that both
    /// break the protocol never conflict, and builds from the same commit always agree. A bump also forces
    /// a MINOR release — see Documents/architecture/2026-10_game-versioning.md.
    /// </summary>
    public static class ProtocolVersion
    {
        /// <summary>The protocol at <see cref="Anchor"/>, when bumps were still hand-edited here.</summary>
        public const int Base = 76;

        /// <summary>develop's head when counting started; only trailers after it count.</summary>
        public const string Anchor = "efcf3a97a178c3cc34fe7bcca76093b99b02f56c";

        public const string Trailer = "Protocol-Bump";

        /// <summary>Same Resources text asset as SS3D.Systems.Rounds.BuildInfo, which this assembly can't reference.</summary>
        private const string BuildInfoResource = "BuildInfo";

        private static int? _bumps;

        public static int Current => Base + Bumps;

        /// <summary>
        /// Game content both sides must hold alike to read each other's messages, beyond the code: today the reagent
        /// registry, whose indices containers and floor liquid send (2026-12_matter-model.md Decision 6). Set by the game
        /// assembly before anything connects; without it the hash is 0 on both sides.
        /// </summary>
        public static Func<uint> ContentHashSource { get; set; }

        public static uint ContentHash => ContentHashSource?.Invoke() ?? 0u;

        /// <summary>
        /// <c>Protocol-Bump</c> trailers since <see cref="Anchor"/>, from the generated build info. 0 without it
        /// (no git when the build ran): such a build only matches others built the same way.
        /// </summary>
        public static int Bumps => _bumps ??= ReadBumps(Resources.Load<TextAsset>(BuildInfoResource)?.text);

        /// <summary>The <c>protocolBumps</c> field of build info JSON; 0 when missing or unreadable.</summary>
        public static int ReadBumps(string buildInfoJson)
        {
            if (string.IsNullOrWhiteSpace(buildInfoJson)) return 0;
            try
            {
                return Math.Max(0, JsonUtility.FromJson<BumpField>(buildInfoJson)?.protocolBumps ?? 0);
            }
            catch (ArgumentException)
            {
                return 0;
            }
        }

        /// <summary>
        /// Counts commits whose <c>Protocol-Bump</c> trailer says yes, from
        /// <c>git log --format=%(trailers:key=Protocol-Bump,valueonly,separator=%x2C)</c>: one line per commit.
        /// </summary>
        public static int CountBumps(string trailerLines)
        {
            if (string.IsNullOrEmpty(trailerLines)) return 0;
            int count = 0;
            foreach (string line in trailerLines.Split('\n'))
            {
                foreach (string value in line.Split(','))
                {
                    if (IsYes(value))
                    {
                        count++;
                        break;
                    }
                }
            }

            return count;
        }

        private static bool IsYes(string value)
        {
            string trimmed = value.Trim();
            return trimmed.Equals("yes", StringComparison.OrdinalIgnoreCase)
                || trimmed.Equals("true", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>Human-readable message for the client UI, e.g. "Server 0.2.0 (protocol 2), you have 0.1.4 (protocol 1)".</summary>
        /// <summary>
        /// Whether the server lets a client in: the same protocol, and the same content hash, which a client at this protocol
        /// always sends before its hello (<paramref name="sentContent"/> false is a client from before the check).
        /// </summary>
        public static bool Accepts(int clientProtocol, bool sentContent, uint clientContent) =>
            clientProtocol == Current && sentContent && clientContent == ContentHash;

        public static string Describe(string serverVersion, int serverProtocol, string clientVersion, int clientProtocol) =>
            $"Version mismatch: server is {serverVersion} (protocol {serverProtocol}), you have {clientVersion} (protocol {clientProtocol}).";

        /// <summary>For a client rejected at the same protocol: the server's content (its reagents) differs from its own.</summary>
        public static string DescribeContentMismatch(string serverVersion, string clientVersion, int protocol) =>
            $"Content mismatch: server {serverVersion} and you ({clientVersion}) both speak protocol {protocol}, but hold different "
            + "reagents. One of you runs a modified or out-of-date build.";

        [Serializable]
        private sealed class BumpField
        {
            public int protocolBumps;
        }
    }
}
