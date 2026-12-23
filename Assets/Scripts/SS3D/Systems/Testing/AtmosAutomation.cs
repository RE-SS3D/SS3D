#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using FishNet;
using FishNet.Editing.NetworkProfiler;
using FishNet.Managing.Statistic;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Jobs;
using SS3D.Systems.Atmospherics.Visualization;
using SS3D.Systems.Audio;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for the atmosphere and blast proofs: the server breaches the hull, detonates on a remote body and
    /// blows wind at it; the remote client checks it saw, heard and felt them, and that its internals and magboots answer.
    /// Also the atmos budget's samples, the server's tick cost and the client's received traffic.
    /// </summary>
    public static class AtmosAutomation
    {
        private const float MinHeardWindSpeed = 0.5f;
        private const float MaxHeardAir = 0.95f;

        /// <summary>Server: where the last <c>breach_hull</c> opened, so <c>scatter_items</c> spawns beside it.</summary>
        private static Vector3 LastBreach;

        public static bool Handles(string opcode) => opcode is "breach_beside_client" or "blast_on_client" or "breach_hull"
            or "scatter_items" or "atmos_budget" or "client_traffic" or "assert_wind_felt" or "assert_blast_felt"
            or "assert_internals_toggle" or "wind_on_clients" or "assert_magboots_wind";

        public static IEnumerator Run(object sender, AutomationInstruction instruction, float timeoutSeconds)
        {
            switch (instruction.Opcode)
            {
                // Server: opens a hole to space beside the first body this process does not own.
                case "breach_beside_client":
                    TestSignal.Emit(sender, "BreachOpened", BreachBesideClient());
                    break;

                // Server: detonates this yield and falloff on the tile of the first body this process does not own.
                case "blast_on_client":
                    TestSignal.Emit(sender, "BlastDetonated", BlastOnClient(ParseFloat(instruction.Args[0]), ParseFloat(instruction.Args[1])));
                    break;

                // Server: opens a one-tile hole in the hull, the way destruction does: the wall goes
                // and the plenum stays, so the hole is a neck between the air and space.
                case "breach_hull":
                    TestSignal.Emit(sender, "BreachOpened", BreachHull());
                    break;

                // Server: spawns this many loose items on the air tiles nearest the last breach_hull.
                case "scatter_items":
                    ScatterItems(int.Parse(instruction.Args[0]));
                    TestSignal.Emit(sender, "ItemsScattered");
                    break;

                // Server: records atmos tick cost and patch traffic for this many seconds.
                case "atmos_budget":
                    yield return SampleAtmosBudget(sender, ParseFloat(instruction.Args[0]));
                    break;

                // Client: records the bytes this process really received from the server for this many seconds.
                case "client_traffic":
                    yield return SampleClientTraffic(sender, ParseFloat(instruction.Args[0]));
                    break;

                // Client: this process drew wind streaks, its own body was pushed, and it heard the wind and the air thinning.
                case "assert_wind_felt":
                    yield return AssertWindFelt(timeoutSeconds);
                    TestSignal.Emit(sender, "WindFelt");
                    break;

                // Client: a weak blast shoved the owned body while it stood, then a strong one floored and threw it, and it got up.
                case "assert_blast_felt":
                    yield return AssertBlastFelt(timeoutSeconds);
                    TestSignal.Emit(sender, "BlastFelt");
                    break;

                // Client: the owned body's gear offers internals, and a toggle from this process reaches the server.
                case "assert_internals_toggle":
                    yield return AssertInternalsToggle(timeoutSeconds);
                    TestSignal.Emit(sender, "InternalsToggled");
                    break;

                // Server: blows this speed at every remote body for this many seconds, reversing every 2 s so a wall cannot end the test.
                case "wind_on_clients":
                    yield return BlowWindOnClients(ParseFloat(instruction.Args[0]), ParseFloat(instruction.Args[1]));
                    break;

                // Client: the wind moves the owned body, boots switched on from this process stop it, and off lets it move again.
                case "assert_magboots_wind":
                    yield return AssertMagbootsWind(timeoutSeconds);
                    TestSignal.Emit(sender, "MagbootsHeld");
                    break;

                default:
                    throw new InvalidOperationException($"AtmosAutomation has no step {instruction.Opcode}");
            }
        }

        private static float ParseFloat(string value) => float.Parse(value, System.Globalization.CultureInfo.InvariantCulture);

        private static string BreachBesideClient()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body == null || body.IsOwner)
                    continue;

                TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
                TileCoord beside = tiles.QueryService.WorldToTile(body.transform.position + Vector3.right * 2f, tiles.CurrentMap.MapId);
                Vector3 hole = tiles.QueryService.TileToWorld(beside);
                tiles.Construction.TryClearTile(hole, TileLayer.Turf, Direction.North);
                tiles.Construction.TryClearTile(hole, TileLayer.Plenum, Direction.North);
                return hole.ToString();
            }

            throw new InvalidOperationException("breach_beside_client: no remote body");
        }

        private static string BlastOnClient(float yield, float falloff)
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body == null || body.IsOwner)
                    continue;

                TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
                TileCoord tile = tiles.QueryService.WorldToTile(body.transform.position, tiles.CurrentMap.MapId);
                SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(tile, yield, falloff);
                return tile.ToString();
            }

            throw new InvalidOperationException("blast_on_client: no remote body");
        }

        private static void ScatterItems(int count)
        {
            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            ItemSubSystem items = SubSystems.Get<ItemSubSystem>();
            var open = new List<Vector3>();
            simulation.ForEachCell((coord, index) =>
            {
                if (IsAir(simulation.CellMeta[index]))
                    open.Add(tiles.QueryService.TileToWorld(coord));
            });
            open.Sort((a, b) => (a - LastBreach).sqrMagnitude.CompareTo((b - LastBreach).sqrMagnitude));
            for (int i = 0; i < count; i++)
                items.SpawnItemAtRest(Items.Wrench, open[i % open.Count] + Vector3.up * 0.2f);
        }

        private static string BreachHull()
        {
            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            string hole = null;
            int candidates = 0;
            simulation.ForEachCell((coord, index) =>
            {
                if (hole != null || !IsHullBetweenAirAndSpace(simulation, coord, index)) return;
                candidates++;
                Vector3 world = tiles.QueryService.TileToWorld(coord);
                if (!tiles.Construction.TryClearTile(world, TileLayer.Turf, Direction.North).Success) return;
                hole = world.ToString();
                LastBreach = world;
            });
            return hole ?? throw new InvalidOperationException($"breach_hull: {candidates} hull walls between air and space, none cleared");
        }

        internal static bool IsHullBetweenAirAndSpace(AtmosSimulation simulation, TileCoord coord, int index)
        {
            if (simulation.CellMeta[index].State != AtmosCellState.Blocked) return false;
            return IsAirAcross(simulation, coord, 1, 0) || IsAirAcross(simulation, coord, 0, 1);
        }

        private static bool IsAirAcross(AtmosSimulation simulation, TileCoord coord, int x, int z)
        {
            var east = new TileCoord(simulation.MapId, coord.Grid.x + x, coord.Grid.y + z);
            var west = new TileCoord(simulation.MapId, coord.Grid.x - x, coord.Grid.y - z);
            if (!simulation.TryGetCellIndex(east, out int a) || !simulation.TryGetCellIndex(west, out int b)) return false;
            AtmosCellMeta metaA = simulation.CellMeta[a];
            AtmosCellMeta metaB = simulation.CellMeta[b];
            return (metaA.State == AtmosCellState.Vacuum && IsAir(metaB)) || (metaB.State == AtmosCellState.Vacuum && IsAir(metaA));
        }

        // Air that has settled sleeps as Inactive, which IsSimulated excludes; a sealed map is asleep within seconds of loading.
        private static bool IsAir(AtmosCellMeta meta) => meta.State is not (AtmosCellState.Vacuum or AtmosCellState.Blocked);

        private static IEnumerator SampleAtmosBudget(object sender, float seconds)
        {
            AtmosSubSystem atmos = SubSystems.Get<AtmosSubSystem>();
            var tick = new List<float>();
            var sim = new List<float>();
            var chunks = new List<int>();
            var bytes = new List<int>();
            int maxActive = 0;
            int maxPushed = 0;
            var sent = new List<float>();
            var sentMeter = new TrafficPerSecond(sent, asServer: true);
            int lastTick = atmos.TickCount;
            IReadOnlyList<SimulationChannel> channels = SimulationClock.All;
            var channelTicks = new long[channels.Count];
            for (int i = 0; i < channels.Count; i++)
            {
                channelTicks[i] = channels[i].TickCount;
            }

            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                yield return null;
                if (atmos.TickCount == lastTick) continue;
                lastTick = atmos.TickCount;
                tick.Add(atmos.LastTickMilliseconds);
                sim.Add(atmos.LastSimulationMilliseconds);
                chunks.Add(atmos.LastPatchChunks);
                bytes.Add(atmos.LastPatchBytes);
                maxActive = Mathf.Max(maxActive, atmos.Simulation.ActiveCellCount);
                maxPushed = Mathf.Max(maxPushed, atmos.LooseBodies.PushedCount);
            }

            sentMeter.Dispose();
            int totalChunks = 0;
            int maxChunks = 0;
            foreach (int count in chunks)
            {
                totalChunks += count;
                maxChunks = Mathf.Max(maxChunks, count);
            }

            int totalBytes = 0;
            int maxBytes = 0;
            foreach (int count in bytes)
            {
                totalBytes += count;
                maxBytes = Mathf.Max(maxBytes, count);
            }

            float ticksPerSecond = 1f / AtmosConstants.TickInterval;
            string report = $"ticks={tick.Count} tick p50/max={Percentile(tick, 0.5f):F2}/{Percentile(tick, 1f):F2} ms " +
                $"sim p50/max={Percentile(sim, 0.5f):F2}/{Percentile(sim, 1f):F2} ms active max={maxActive} " +
                $"chunks mean/max={(float)totalChunks / Mathf.Max(tick.Count, 1):F1}/{maxChunks} " +
                $"traffic mean/max={ticksPerSecond * totalBytes / Mathf.Max(tick.Count, 1) / 1024f:F1}/{ticksPerSecond * maxBytes / 1024f:F1} KB/s " +
                $"sent to all connections p50/max={Percentile(sent, 0.5f):F0}/{Percentile(sent, 1f):F0} KB/s pushed max={maxPushed} adrift={atmos.LooseBodies.AdriftCount}";
            Debug.Log($"[atmos-budget] {report}");
            // Fires per simulation channel over the sample; per-tick GC is read from the SS3D.Clock.* Profiler markers.
            var rates = new System.Text.StringBuilder();
            for (int i = 0; i < channelTicks.Length; i++)
            {
                rates.Append($"{channels[i].Name}={channels[i].TickCount - channelTicks[i]} ");
            }

            Debug.Log($"[clock-budget] ticks over {seconds:F0} s: {rates}");
            TestSignal.Emit(sender, "AtmosBudget", report);
        }

        private static IEnumerator SampleClientTraffic(object sender, float seconds)
        {
            var received = new List<float>();
            using (new TrafficPerSecond(received, asServer: false))
            {
                yield return new WaitForSeconds(seconds);
            }

            string series = string.Join(" ", received.ConvertAll(kilobytes => kilobytes.ToString("F0")));
            string report = $"received p50/p90/max={Percentile(received, 0.5f):F0}/{Percentile(received, 0.9f):F0}/{Percentile(received, 1f):F0} KB/s";
            Debug.Log($"[atmos-budget] client {report} per second: {series}");
            TestSignal.Emit(sender, "ClientTraffic", report);
        }

        /// <summary>
        /// Adds the KB the local server sent (or the local client received) in each whole second to a list, as
        /// FishNet 3's one-second traffic event did. FishNet 4 reports traffic every tick.
        /// </summary>
        internal sealed class TrafficPerSecond : IDisposable
        {
            private readonly List<float> _kilobytes;
            private readonly bool _asServer;
            private readonly NetworkTrafficStatistics _statistics;
            private ulong _bytes;
            private float _windowEnd = Time.realtimeSinceStartup + 1f;

            public TrafficPerSecond(List<float> kilobytes, bool asServer)
            {
                _kilobytes = kilobytes;
                _asServer = asServer;
                if (InstanceFinder.NetworkManager.StatisticsManager.TryGetNetworkTrafficStatistics(out _statistics))
                {
                    _statistics.OnNetworkTraffic += OnTraffic;
                }
            }

            public void Dispose()
            {
                if (_statistics != null)
                {
                    _statistics.OnNetworkTraffic -= OnTraffic;
                }
            }

            private void OnTraffic(uint tick, BidirectionalNetworkTraffic server, BidirectionalNetworkTraffic client)
            {
                _bytes += _asServer ? server.OutboundBytes : client.InboundBytes;
                if (Time.realtimeSinceStartup < _windowEnd)
                {
                    return;
                }

                _kilobytes.Add(_bytes / 1024f);
                _bytes = 0;
                _windowEnd += 1f;
            }
        }

        internal static float Percentile(List<float> samples, float fraction)
        {
            if (samples.Count == 0) return 0f;
            samples.Sort();
            return samples[Mathf.Clamp(Mathf.CeilToInt(samples.Count * fraction) - 1, 0, samples.Count - 1)];
        }

        private static IEnumerator AssertWindFelt(float timeoutSeconds)
        {
            yield return Wait(IsEmbarked, timeoutSeconds, "assert_wind_felt embarked");
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity);
            Ragdoll body = entity.GetComponent<Ragdoll>();
            AtmosWindView view = SubSystems.Get<AtmosSubSystem>().GetComponent<AtmosWindView>();
            Vector3 start = body.WindSamplePosition;
            AmbienceSubSystem ambience = SubSystems.Get<AmbienceSubSystem>();
            bool sawStreaks = false;
            bool heardWind = false;
            yield return Wait(() =>
            {
                sawStreaks |= view != null && view.VisibleStreaks > 0;
                heardWind |= ambience.ListenerWindSpeed > MinHeardWindSpeed;
                return sawStreaks && heardWind && Vector3.Distance(body.WindSamplePosition, start) > 0.3f;
            }, timeoutSeconds, "assert_wind_felt");

            yield return Wait(() => AudioSourceOcclusion.ListenerAir < MaxHeardAir, timeoutSeconds,
                "assert_wind_felt thin air");
        }

        private static IEnumerator AssertBlastFelt(float timeoutSeconds)
        {
            const float shovedMetres = 0.3f;
            // Half the launch from a force of 120. A body that only collapses stays well under it, though
            // it can end half a metre to the side, so distance proves nothing here.
            const float thrownSpeed = 3f;
            const float sampleSeconds = 0.1f;
            const int samples = 15;
            yield return Wait(IsEmbarked, timeoutSeconds, "assert_blast_felt embarked");
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity);
            Ragdoll body = entity.GetComponent<Ragdoll>();

            Vector3 start = body.WindSamplePosition;
            yield return Wait(() => Planar(body.WindSamplePosition - start) > shovedMetres, timeoutSeconds, "assert_blast_felt shove");
            if (body.IsKnockedDown) throw new InvalidOperationException("assert_blast_felt: a weak blast floored the body");

            yield return Wait(() => body.IsKnockedDown, timeoutSeconds, "assert_blast_felt knockdown");
            float peak = 0f;
            Vector3 last = body.WindSamplePosition;
            for (int i = 0; i < samples; i++)
            {
                yield return new WaitForSeconds(sampleSeconds);
                Vector3 now = body.WindSamplePosition;
                peak = Mathf.Max(peak, Planar(now - last) / sampleSeconds);
                last = now;
            }

            if (peak < thrownSpeed) throw new InvalidOperationException($"assert_blast_felt: peak speed {peak:F1} m/s, not thrown");

            yield return Wait(() => !body.IsKnockedDown, timeoutSeconds, "assert_blast_felt recovery");

            static float Planar(Vector3 offset) => new Vector2(offset.x, offset.z).magnitude;
        }

        private static IEnumerator AssertInternalsToggle(float timeoutSeconds)
        {
            yield return Wait(IsEmbarked, timeoutSeconds, "assert_internals_toggle embarked");
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity);
            EvaGearController gear = entity.GetComponent<EvaGearController>();
            HumanHealthController health = entity.GetComponent<HumanHealthController>();
            yield return Wait(() => gear.InternalsAvailable, timeoutSeconds, "assert_internals_toggle available");

            gear.ClientToggleInternals();
            yield return Wait(
                () => gear.InternalsOn && health.Snapshot.Environment.OnInternals && health.Snapshot.Environment.TankFill < 1f,
                timeoutSeconds,
                "assert_internals_toggle on");

            gear.ClientToggleInternals();
            yield return Wait(
                () => !gear.InternalsOn && !health.Snapshot.Environment.OnInternals,
                timeoutSeconds,
                "assert_internals_toggle off");
        }

        private static IEnumerator BlowWindOnClients(float speed, float seconds)
        {
            for (float elapsed = 0f; elapsed < seconds; elapsed += AtmosConstants.TickInterval)
            {
                // The server moves an owned body by the wind it broadcast wherever it has sent any, and this wind is in no
                // patch: forget those, so its step takes what ServerApplyWind holds.
                AtmosSentWind.Clear();
                float direction = Mathf.Repeat(elapsed, 4f) < 2f ? 1f : -1f;
                foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
                {
                    if (body != null && !body.IsOwner && body.TryGetComponent(out Ragdoll ragdoll))
                    {
                        ragdoll.ServerApplyWind(Vector3.right * (speed * direction));
                    }
                }

                yield return new WaitForSeconds(AtmosConstants.TickInterval);
            }
        }

        private static IEnumerator AssertMagbootsWind(float timeoutSeconds)
        {
            const float settleSeconds = 2f;
            const float holdSeconds = 5f;
            const float movedMetres = 0.3f;
            const float heldMetres = 0.05f;

            yield return Wait(IsEmbarked, timeoutSeconds, "assert_magboots_wind embarked");
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity);
            EvaGearController gear = entity.GetComponent<EvaGearController>();
            Ragdoll body = entity.GetComponent<Ragdoll>();
            yield return Wait(() => gear.MagbootsAvailable, timeoutSeconds, "assert_magboots_wind available");

            Vector3 start = body.WindSamplePosition;
            yield return Wait(() => Vector3.Distance(body.WindSamplePosition, start) > movedMetres, timeoutSeconds, "assert_magboots_wind blown");

            gear.ClientToggleMagboots();
            yield return Wait(() => gear.MagbootsOn, timeoutSeconds, "assert_magboots_wind on");
            yield return new WaitForSeconds(settleSeconds);
            Vector3 anchored = body.WindSamplePosition;
            yield return new WaitForSeconds(holdSeconds);
            float drift = Vector3.Distance(body.WindSamplePosition, anchored);
            if (drift > heldMetres)
            {
                throw new InvalidOperationException($"assert_magboots_wind: the anchored body drifted {drift} m");
            }

            gear.ClientToggleMagboots();
            yield return Wait(() => !gear.MagbootsOn, timeoutSeconds, "assert_magboots_wind off");
            yield return Wait(() => Vector3.Distance(body.WindSamplePosition, anchored) > movedMetres, timeoutSeconds, "assert_magboots_wind blown again");
        }

        private static bool IsEmbarked() =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out _);

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float startTime = Time.time;
            while (true)
            {
                // The body goes with the connection, and the condition would fail on it without naming the step.
                if (!InstanceFinder.IsClientStarted && !InstanceFinder.IsServerStarted)
                {
                    throw new InvalidOperationException($"The connection ended while waiting for {label}");
                }

                if (condition())
                {
                    yield break;
                }

                if (Time.time - startTime > timeoutSeconds)
                {
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                }

                yield return null;
            }
        }
    }
}
