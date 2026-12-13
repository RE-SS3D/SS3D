using System;
using System.Collections;
using System.Collections.Generic;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Navigation;
using SS3D.Systems.Npc;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The NPC budget (npcs.md, Performance): <c>npc_budget &lt;id&gt; &lt;count&gt; &lt;seconds&gt;</c> spawns that many of a
    /// catalog creature on open tiles around the host, past <see cref="NpcSubSystem.MaxLiving"/>, all awake, and logs what
    /// the <c>npc</c> channel costs a tick and what the server sends, as <c>[npc-budget]</c>. Then it clears them. Every
    /// player is invincible meanwhile, so hunters keep hunting the same bodies (100 hostile rats killed the remote client).
    /// </summary>
    public sealed class NpcBudgetAutomation : IRemoteProofSteps
    {
        /// <summary>Seconds after the spawn before sampling: the spawn burst and first paths are not the steady cost.</summary>
        private const float SettleSeconds = 3f;

        /// <summary>Spawn tiles lie this far from the host at most (tiles), well inside <see cref="NpcSubSystem.SleepRange"/>.</summary>
        private const int SpawnRadius = 14;

        public bool Handles(string opcode) => opcode is "npc_budget";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "npc_budget" => Budget(args[0], int.Parse(args[1]), float.Parse(args[2], System.Globalization.CultureInfo.InvariantCulture)),
            _ => throw new InvalidOperationException($"NpcBudgetAutomation has no step {opcode}"),
        };

        private static IEnumerator Budget(string id, int count, float seconds)
        {
            NpcSubSystem npcs = SubSystems.Get<NpcSubSystem>();
            NpcActor prefab = null;
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet(id, out prefab))
                throw new InvalidOperationException($"npc_budget: the catalog has no {id}");

            npcs.ServerClearAll();
            Entity host = HostBody();
            List<int> players = PlayerIds();
            foreach (int player in players)
                EntityInvincibility.SetServer(player, true);
            try
            {
                List<Vector2Int> cells = OpenCellsAround(npcs.Navigator, prefab.Profile.NavMode, npcs.Navigator.ToCell(host.transform.position));
                if (cells.Count == 0)
                    throw new InvalidOperationException($"npc_budget: no open tile near {host.transform.position}");

                for (int i = 0; i < count; i++)
                {
                    Vector3 spot = npcs.Navigator.ToWorld(cells[i % cells.Count]);
                    NpcCatalog.Instance.TryGet(id, out NpcActor each); // Each its own look.
                    spot.y = each.Profile.HoverHeight;
                    NpcActor npc = UnityEngine.Object.Instantiate(each, spot, Quaternion.Euler(0f, i * 37f, 0f));
                    InstanceFinder.ServerManager.Spawn(npc.NetworkObject);
                }

                yield return new WaitForSeconds(SettleSeconds);
                yield return Sample(id, count, cells.Count, seconds);
            }
            finally
            {
                foreach (int player in players)
                    EntityInvincibility.SetServer(player, false);
                npcs.ServerClearAll();
            }
        }

        private static IEnumerator Sample(string id, int count, int tiles, float seconds)
        {
            SimulationChannel channel = SimulationClock.GetOrCreate(NpcSubSystem.ChannelName,
                (float)InstanceFinder.TimeManager.TickDelta, pausedByWorldSuspension: true);
            var perTick = new List<float>();
            var frames = new List<float>();
            var sent = new List<float>();
            long ticks = channel.TickCount;
            double fireMs = channel.FireMs;
            long startTicks = ticks;
            double startFireMs = fireMs;
            int awake = 0;
            using (new AtmosAutomation.TrafficPerSecond(sent, asServer: true))
            {
                float end = Time.realtimeSinceStartup + seconds;
                while (Time.realtimeSinceStartup < end)
                {
                    yield return null;
                    frames.Add(Time.unscaledDeltaTime * 1000f);
                    long fired = channel.TickCount - ticks;
                    if (fired > 0)
                    {
                        perTick.Add((float)((channel.FireMs - fireMs) / fired));
                        ticks = channel.TickCount;
                        fireMs = channel.FireMs;
                    }
                }

                awake = CountAwake();
            }

            long totalTicks = channel.TickCount - startTicks;
            float meanMs = totalTicks > 0 ? (float)((channel.FireMs - startFireMs) / totalTicks) : 0f;
            float p50 = AtmosAutomation.Percentile(perTick, 0.5f);
            string report = $"{id} x{count} ({awake} awake, {tiles} tiles) over {seconds:F0} s: npc tick mean/p50/p95/max=" +
                $"{meanMs:F3}/{p50:F3}/{AtmosAutomation.Percentile(perTick, 0.95f):F3}/{AtmosAutomation.Percentile(perTick, 1f):F3} ms " +
                $"per npc={(count > 0 ? meanMs * 1000f / count : 0f):F1} us, frame p50/max={AtmosAutomation.Percentile(frames, 0.5f):F1}/" +
                $"{AtmosAutomation.Percentile(frames, 1f):F1} ms, sent p50/max={AtmosAutomation.Percentile(sent, 0.5f):F1}/" +
                $"{AtmosAutomation.Percentile(sent, 1f):F1} KB/s";
            Debug.Log($"[npc-budget] {report}");
            TestSignal.Emit(nameof(NpcBudgetAutomation), "NpcBudget", report);
        }

        /// <summary>Open tiles for this kind of mover, from the host outward (breadth first), skipping the nearest two rings.</summary>
        private static List<Vector2Int> OpenCellsAround(NpcNavigator navigator, NavMode mode, Vector2Int start)
        {
            var open = new List<Vector2Int>();
            var seen = new HashSet<Vector2Int> { start };
            var queue = new Queue<Vector2Int>();
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                Vector2Int cell = queue.Dequeue();
                int distance = Mathf.Max(Mathf.Abs(cell.x - start.x), Mathf.Abs(cell.y - start.y));
                if (distance >= 3)
                    open.Add(cell);

                foreach (Vector2Int step in new[] { Vector2Int.up, Vector2Int.down, Vector2Int.left, Vector2Int.right })
                {
                    Vector2Int next = cell + step;
                    if (Mathf.Max(Mathf.Abs(next.x - start.x), Mathf.Abs(next.y - start.y)) <= SpawnRadius && seen.Add(next)
                        && navigator.IsPassableNow(mode, next))
                        queue.Enqueue(next);
                }
            }

            return open;
        }

        private static int CountAwake()
        {
            int awake = 0;
            foreach (NpcActor npc in SceneRegistry<NpcActor>.All)
            {
                if (npc != null && !npc.IsDead && NpcPerception.AnyoneNear(npc.transform.position, NpcSubSystem.SleepRange))
                    awake++;
            }

            return awake;
        }

        private static List<int> PlayerIds()
        {
            var ids = new List<int>();
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && body.Owner != null && body.Owner.IsValid)
                    ids.Add(body.Owner.ClientId);
            }

            return ids;
        }

        private static Entity HostBody()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && body.IsOwner)
                    return body;
            }

            throw new InvalidOperationException("npc_budget: no host body");
        }
    }
}
