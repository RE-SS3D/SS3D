using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using FishNet.Managing.Server;
using SS3D.Core;
using SS3D.Data.Management;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.Profiling;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Rounds
{
    /// <summary>One line of <c>reset-health.jsonl</c>: what was left after a round's station was unloaded.</summary>
    [Serializable]
    public sealed class ResetHealthEntry
    {
        public string timestamp;
        public int roundId;
        public int players;
        public int networkObjects;
        public int gameObjects;
        public long managedHeapBytes;
        public long totalAllocatedBytes;
        /// <summary>Placed tile objects still in the scene after unload; anything above 0 is a leak.</summary>
        public int tileObjects;
        /// <summary>Items still in the scene after unload; anything above 0 is a leak.</summary>
        public int items;
        /// <summary>The largest groups of game objects left after unload, by scene and root name; see <see cref="LeftoverGroup"/>.</summary>
        public LeftoverGroup[] leftovers;
        /// <summary>
        /// The round resets (<see cref="SessionScope.EndRound"/>) that found something, by registrant. An <c>Empty</c> one is
        /// a leak the reset just fixed; a <c>Clears</c> one is the round's own state.
        /// </summary>
        public ResetRegistrant[] registrants;
    }

    /// <summary>One round reset that found something: the reset, whether it expected anything, and how much it cleared.</summary>
    [Serializable]
    public sealed class ResetRegistrant
    {
        public string name;
        public string expect;
        public int count;
    }

    /// <summary>
    /// Game objects left after an unload that share a scene and a root name (<c>(Clone)</c> stripped):
    /// how many such roots there are and how many game objects they hold between them. A group that grows
    /// from reset to reset is what the round didn't clean up.
    /// </summary>
    [Serializable]
    public sealed class LeftoverGroup
    {
        public string scene;
        public string root;
        public int roots;
        public int gameObjects;
    }

    /// <summary>
    /// Sandbox observability (<c>2026-11_sandbox-server.md</c> P4): a <c>reset-health.jsonl</c> line in
    /// <c>ServerMeta</c>, beside the round history, after every station unload. Bug reports, once here too,
    /// are <see cref="SS3D.Systems.BugReports.BugReportIntake"/> (tech-debt P6.5).
    /// </summary>
    public static class RoundObservability
    {
        /// <summary>
        /// Server, once the station is unloaded, the crew despawned and the settle has passed: runs the round reset
        /// (<see cref="SessionScope.EndRound"/>) and writes the reset-health line with what it found. Not straight after the
        /// unload: Destroy finishes at the end of the frame, so the last despawns' registrations would count as leaks. A stop
        /// cancelled before this point is covered by the next round's start.
        /// </summary>
        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Leak check after a station unload: counts what by definition isn't in any registry (TECH_DEBT 1.12).")]
        public static void EndRound(object logSource, int roundId, ServerManager serverManager)
        {
            SessionScope.EndRound();
            GameObject[] gameObjects = Object.FindObjectsByType<GameObject>(FindObjectsInactive.Include, FindObjectsSortMode.None);
            ResetHealthEntry entry = new()
            {
                timestamp = DateTime.UtcNow.ToString("o", CultureInfo.InvariantCulture),
                roundId = roundId,
                players = serverManager != null ? serverManager.Clients.Count : 0,
                networkObjects = serverManager != null ? serverManager.Objects.Spawned.Count : 0,
                gameObjects = gameObjects.Length,
                managedHeapBytes = GC.GetTotalMemory(false),
                totalAllocatedBytes = Profiler.GetTotalAllocatedMemoryLong(),
                tileObjects = Object.FindObjectsByType<PlacedTileObject>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                items = Object.FindObjectsByType<Item>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length,
                leftovers = GroupByRoot(gameObjects, MaxLeftoverGroups),
                registrants = SessionScope.LastRoundReset.Where(reset => reset.Count > 0)
                    .Select(reset => new ResetRegistrant { name = reset.Name, expect = reset.Expect.ToString(), count = reset.Count })
                    .ToArray(),
            };
            if (!LocalStorage.AppendJsonlLine(PersistencePaths.ResetHealth, JsonUtility.ToJson(entry)))
                Log.Warning(logSource, "Could not write reset-health", Logs.ServerOnly);
            Log.Information(logSource,
                "Round {roundId} reset health: {networkObjects} network objects, {gameObjects} game objects, {tileObjects} tile objects, {items} items, {heap} B heap",
                Logs.ServerOnly, entry.roundId, entry.networkObjects, entry.gameObjects, entry.tileObjects, entry.items, entry.managedHeapBytes);
            Log.Information(logSource, "Round {roundId} reset leftovers: {leftovers}", Logs.ServerOnly, entry.roundId, Describe(entry.leftovers));
        }

        /// <summary>Groups kept in the reset-health line and log; the long tail of one-off roots isn't news.</summary>
        public const int MaxLeftoverGroups = 25;

        /// <summary>
        /// Groups <paramref name="gameObjects"/> by scene and root name, largest first (by game objects held),
        /// at most <paramref name="max"/> groups.
        /// </summary>
        public static LeftoverGroup[] GroupByRoot(IEnumerable<GameObject> gameObjects, int max)
        {
            Dictionary<GameObject, int> perRoot = new();
            foreach (GameObject gameObject in gameObjects)
            {
                if (gameObject == null)
                    continue;
                GameObject root = gameObject.transform.root.gameObject;
                perRoot[root] = perRoot.TryGetValue(root, out int count) ? count + 1 : 1;
            }

            return perRoot
                .GroupBy(pair => (scene: pair.Key.scene.name ?? string.Empty, root: RootName(pair.Key)))
                .Select(group => new LeftoverGroup
                {
                    scene = group.Key.scene,
                    root = group.Key.root,
                    roots = group.Count(),
                    gameObjects = group.Sum(pair => pair.Value),
                })
                .OrderByDescending(group => group.gameObjects)
                .ThenBy(group => group.root, StringComparer.Ordinal)
                .Take(max)
                .ToArray();
        }

        /// <summary>One log-friendly line: <c>scene/root ×roots (game objects)</c> per group.</summary>
        public static string Describe(IEnumerable<LeftoverGroup> groups) =>
            string.Join(", ", groups.Select(group => $"{group.scene}/{group.root} ×{group.roots} ({group.gameObjects})"));

        /// <summary>
        /// Why <paramref name="later"/> holds more game objects than <paramref name="earlier"/>: both counts and
        /// the leftover groups that grew between the two resets.
        /// </summary>
        public static string DescribeGrowth(ResetHealthEntry earlier, ResetHealthEntry later)
        {
            IEnumerable<LeftoverGroup> grown = (later.leftovers ?? Array.Empty<LeftoverGroup>()).Where(group => group.gameObjects >
                (earlier.leftovers ?? Array.Empty<LeftoverGroup>()).Where(before => before.scene == group.scene && before.root == group.root)
                    .Sum(before => before.gameObjects));
            return $"Game objects grew from {earlier.gameObjects} to {later.gameObjects} between resets; grown: {Describe(grown)}";
        }

        private static string RootName(GameObject root)
        {
            string name = root.name;
            const string clone = "(Clone)";
            while (name.EndsWith(clone, StringComparison.Ordinal))
                name = name.Substring(0, name.Length - clone.Length).TrimEnd();
            return name;
        }
    }
}
