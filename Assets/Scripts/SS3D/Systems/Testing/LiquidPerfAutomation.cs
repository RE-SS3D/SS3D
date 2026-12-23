#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Gravity;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using Debug = UnityEngine.Debug;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The floor liquid's performance and stability run, on a host playing a round on a station (Testing/performance/README.md,
    /// Floor liquids). <c>liquid_steady</c> measures the frames with more and more of the floor flooded; <c>liquid_flood</c>
    /// the frames while one big spill spreads; <c>liquid_wade</c> the frames with more and more people walking through deep
    /// water; <c>liquid_mix</c> the frames with every tile holding more and more kinds of liquid at once, while they spread
    /// and once settled; <c>liquid_flip</c> the frames while gravity switches over a flooded floor and the liquid lifts or
    /// drops (liquids-zero-g.md); <c>liquid_churn</c> floods and clears over and over, recording what stays behind. Each writes JSON for
    /// Testing/performance/liquid_perf.py after every step, so a run that dies keeps what it measured.
    /// </summary>
    [ReagentIdBoundary("its mix list names the liquids by id, resolved once a sample")]
    internal static class LiquidPerfAutomation
    {
        // Floor tiles this near the host's body are flooded, nearest first.
        private const int FloodReach = 24;

        // A spill is measured against this many seconds just before it, at least this far from the host.
        private const float BaselineSeconds = 1.5f;
        private const float SpillDistance = 2.5f;

        // People walk round circles this wide, this fast, in the water poured this near the host; not on the host's own tile.
        private const float WalkRadius = 0.8f;
        private const float WalkSpeed = 1.4f;
        private const float WadeReach = 4.5f;
        private const float WadeClearance = 1.2f;

        // Of every this many tiles flooded, one is blood, the rest water: tiles of two kinds mix where they meet.
        private const int BloodEvery = 4;

        // The liquids mixed, every one that lies on the floor; each tile takes a run of them starting at its own place in
        // the list, so the tiles beside hold different mixes and mix again as they run together.
        private static readonly string[] MixReagents =
        {
            ReagentIds.Water, ReagentIds.Blood, "oil", "welding_fuel", "lube", ReagentIds.Vomit, ReagentIds.Urine, ReagentIds.Feces,
            "space_cola",
        };

        // Bodies are given this long to start on every machine before anything is measured.
        private const float SpawnSettleSeconds = 1.5f;

        // A body in liquid this deep or more stirs it (FloorLiquidStir).
        private const float WadingLevel = 0.02f;

        // A cleared floor dries up on screen over a few seconds: the most a clear waits for it.
        private const float DriedWithin = 15f;

        private static readonly string[] MarkerNames =
        {
            FloorLiquidRunner.FrameMarkerName, FloorLiquidSubSystem.StepMarkerName, "FloorLiquidView.Sample", "FloorLiquidView.BuildMeshes",
            FloorLiquidRunner.FloatMarkerName,
        };

        private static readonly Report Result = new();
        private static readonly PerfErrors Errors = new();
        private static readonly List<Vector3> Floor = new();
        private static readonly List<Walker> Walkers = new();
        private static string OutputPath;
        private static Vector3 Centre;
        private static bool IsWalking;

        public static bool Handles(string opcode) =>
            opcode is "liquid_output" or "liquid_steady" or "liquid_flood" or "liquid_wade" or "liquid_mix" or "liquid_flip" or "liquid_churn"
                or "liquid_looks" or "liquid_deep";

        /// <summary>Runs one of the test script's floor liquid performance opcodes, and signals a measurement done.</summary>
        public static IEnumerator Run(object sender, AutomationInstruction instruction)
        {
            string[] args = instruction.Args;
            switch (instruction.Opcode)
            {
                // Where the others write their JSON.
                case "liquid_output":
                    OutputPath = instruction.ArgsJoined;
                    break;

                // <warmup s> <sample s> <litres a tile> <tiles>...: the frames with that many floor tiles flooded.
                case "liquid_steady":
                    yield return Steady(Number(args[0]), Number(args[1]), Number(args[2]), Array.ConvertAll(args[3..], int.Parse));
                    TestSignal.Emit(sender, "LiquidSteadyDone");
                    break;

                // <repeats> <litres> <seconds after>: the frames while one spill that big spreads.
                case "liquid_flood":
                    yield return Flood(int.Parse(args[0]), Number(args[1]), Number(args[2]));
                    TestSignal.Emit(sender, "LiquidFloodDone");
                    break;

                // <warmup s> <sample s> <litres a tile> <bodies>...: the frames with that many people walking through it.
                case "liquid_wade":
                    yield return Wade((MonoBehaviour)sender, Number(args[0]), Number(args[1]), Number(args[2]),
                        Array.ConvertAll(args[3..], int.Parse));
                    TestSignal.Emit(sender, "LiquidWadeDone");
                    break;

                // <warmup s> <sample s> <litres a tile> <tiles> <kinds>...: the frames with that many kinds on every tile.
                case "liquid_mix":
                    yield return Mix(Number(args[0]), Number(args[1]), Number(args[2]), int.Parse(args[3]),
                        Array.ConvertAll(args[4..], int.Parse));
                    TestSignal.Emit(sender, "LiquidMixDone");
                    break;

                // <warmup s> <sample s> <litres a tile> <tiles> <switches>: gravity switched over that many tiles flooded.
                case "liquid_flip":
                    yield return Flip(Number(args[0]), Number(args[1]), Number(args[2]), int.Parse(args[3]), int.Parse(args[4]));
                    TestSignal.Emit(sender, "LiquidFlipDone");
                    break;

                // <cycles> <tiles> <litres a tile>: floods and clears over and over, recording what stays behind.
                case "liquid_churn":
                    yield return Churn(int.Parse(args[0]), int.Parse(args[1]), Number(args[2]));
                    TestSignal.Emit(sender, "LiquidChurnDone");
                    break;

                // <sheet png path> <reagent>...: each liquid drawn from two camera turns (LiquidLookAutomation).
                case "liquid_looks":
                    yield return LiquidLookAutomation.Sheet(args[0], args[1..]);
                    TestSignal.Emit(sender, "LiquidLooksDone");
                    break;

                // <sheet png path> <litres>: a deep flood, still and stirred (LiquidLookAutomation.Deep).
                case "liquid_deep":
                    yield return LiquidLookAutomation.Deep(args[0], Number(args[1]));
                    TestSignal.Emit(sender, "LiquidLooksDone");
                    break;
            }
        }

        private static float Number(string text) => float.Parse(text, CultureInfo.InvariantCulture);

        /// <summary>
        /// For each count in <paramref name="counts"/>: that many floor tiles round the host are flooded with
        /// <paramref name="litres"/> each, given <paramref name="warmup"/> seconds to spread, and the frames measured.
        /// </summary>
        private static IEnumerator Steady(float warmup, float seconds, float litres, int[] counts)
        {
            Prepare();
            using PerfRecorders recorders = new(MarkerNames);
            foreach (int count in counts)
            {
                yield return Clear();
                int flooded = Pour(count, litres);
                yield return new WaitForSecondsRealtime(warmup);
                Errors.Begin();
                long sent = FloorLiquidSubSystem.SentTiles;
                PerfWindow window = null;
                yield return PerfWindows.Measure(recorders, seconds, null, measured => window = measured);
                float sentASecond = (FloorLiquidSubSystem.SentTiles - sent) / window.seconds;
                PerfMarkerMean[] breakdown = null;
                yield return PerfWindows.Breakdown(measured => breakdown = measured);
                yield return PerfWindows.Capture(OutputPath, $"steady_{flooded}.raw");
                Errors.End();
                Result.steady.Add(new SteadyPoint
                {
                    tiles = flooded,
                    litres = litres,
                    wetTiles = FloorLiquidView.WetTileCount,
                    liquidMeshes = FloorLiquidView.ChunkCount,
                    sentTilesASecond = sentASecond,
                    window = window,
                    breakdown = breakdown,
                    errors = Errors.Count,
                    errorSamples = Errors.Samples,
                });
                Debug.Log($"[liquid-perf] steady {flooded} tiles: frame mean {window.frameMs.mean:F2} ms, {FloorLiquidView.WetTileCount} wet, errors {Errors.Count}");
                PerfWindows.Save(OutputPath, Result);
            }

            yield return Clear();
        }

        /// <summary>
        /// <paramref name="repeats"/> times: <paramref name="litres"/> of water are spilled on one tile, and the frames before
        /// and for <paramref name="seconds"/> after, while it spreads, are measured. Each time starts dry, at the same spot.
        /// </summary>
        private static IEnumerator Flood(int repeats, float litres, float seconds)
        {
            Prepare();
            using PerfRecorders recorders = new(MarkerNames);
            Vector3 spot = Floor.First(at => Vector3.Distance(at, Centre) >= SpillDistance);
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            for (int repeat = 0; repeat < repeats; repeat++)
            {
                yield return Clear();
                Errors.Begin();
                PerfWindow baseline = null;
                yield return PerfWindows.Measure(recorders, BaselineSeconds, null, window => baseline = window);
                long sent = FloorLiquidSubSystem.SentTiles;
                PerfWindow after = null;
                yield return PerfWindows.Measure(recorders, seconds, () => liquids.Moves.Pour(spot, MatterSite.External(MatterAccount.Admin), CoreReagents.Water, litres), window => after = window);
                Errors.End();
                Result.floods.Add(new FloodSample
                {
                    repeat = repeat,
                    litres = litres,
                    wetTiles = FloorLiquidView.WetTileCount,
                    sentTilesASecond = (FloorLiquidSubSystem.SentTiles - sent) / after.seconds,
                    baseline = baseline,
                    after = after,
                    errors = Errors.Count,
                    errorSamples = Errors.Samples,
                });
                Debug.Log($"[liquid-perf] flood {repeat}: worst {after.frameMs.max:F1} ms against {baseline.frameMs.mean:F1} ms, errors {Errors.Count}");
                PerfWindows.Save(OutputPath, Result);
            }

            // One more, unmeasured: a Profiler capture of the spill spreading, to see what its frames are spent on.
            yield return Clear();
            yield return PerfWindows.Capture(OutputPath, "flood.raw", () => liquids.Moves.Pour(spot, MatterSite.External(MatterAccount.Admin), CoreReagents.Water, litres));
            yield return Clear();
        }

        /// <summary>
        /// The floor round the host is flooded with <paramref name="litres"/> a tile; then for each count in
        /// <paramref name="counts"/>, that many people walk round circles in it, and the frames are measured.
        /// </summary>
        private static IEnumerator Wade(MonoBehaviour runner, float warmup, float seconds, float litres, int[] counts)
        {
            Prepare();
            using PerfRecorders recorders = new(MarkerNames);
            yield return Clear();
            List<Vector3> pool = Floor.Where(at => Vector3.Distance(at, Centre) <= WadeReach).ToList();
            Pour(pool.Count, litres);
            List<Vector3> spots = pool.Where(at => Vector3.Distance(at, Centre) >= WadeClearance).ToList();
            IsWalking = true;
            runner.StartCoroutine(Walking());
            Errors.Begin();
            foreach (int count in counts)
            {
                int before = Walkers.Count;
                while (Walkers.Count < count)
                {
                    Spawn(spots[Walkers.Count % spots.Count], Walkers.Count);
                }

                // The bodies' network objects start over the next frames; then their procedural bodies walk, stepping
                // through the water as a player's would.
                yield return null;
                yield return null;
                foreach (Walker walker in Walkers.Skip(before))
                {
                    if (walker.Entity != null && walker.Entity.TryGetComponent(out HumanoidBodyStateMachine body))
                    {
                        body.SetLocomotionVelocity(0f, 1f);
                    }
                }

                yield return new WaitForSecondsRealtime(SpawnSettleSeconds + warmup);
                long sent = FloorLiquidSubSystem.SentTiles;
                PerfWindow window = null;
                yield return PerfWindows.Measure(recorders, seconds, null, measured => window = measured);
                FloorLiquidCatalog catalog = FloorLiquidCatalog.Instance;
                Result.wade.Add(new WadePoint
                {
                    bodies = Walkers.Count,
                    wading = catalog == null ? 0 : Walkers.Count(walker => FloorLiquidView.LevelAt(walker.Body.position, catalog) >= WadingLevel),
                    wetTiles = FloorLiquidView.WetTileCount,
                    sentTilesASecond = (FloorLiquidSubSystem.SentTiles - sent) / window.seconds,
                    window = window,
                    errors = Errors.Count,
                    errorSamples = Errors.Samples,
                });
                Debug.Log($"[liquid-perf] wade {Walkers.Count} bodies: frame mean {window.frameMs.mean:F2} ms, errors {Errors.Count}");
                PerfWindows.Save(OutputPath, Result);
            }

            yield return PerfWindows.Capture(OutputPath, $"wade_{Walkers.Count}.raw");
            Errors.End();
            IsWalking = false;
            foreach (Walker walker in Walkers.Where(walker => walker.Entity != null && walker.Entity.IsSpawned))
            {
                InstanceFinder.ServerManager.Despawn(walker.Entity.gameObject);
            }

            Walkers.Clear();
            yield return Clear();
        }

        /// <summary>
        /// For each count in <paramref name="kinds"/>: the nearest <paramref name="tiles"/> floor tiles each take that many
        /// different liquids, <paramref name="litres"/> in all, in one frame. The frames are measured while they spread and mix,
        /// for <paramref name="seconds"/> from the pour, and again after <paramref name="warmup"/> more, settled.
        /// </summary>
        private static IEnumerator Mix(float warmup, float seconds, float litres, int tiles, int[] kinds)
        {
            Prepare();
            using PerfRecorders recorders = new(MarkerNames);
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            int poured = Mathf.Min(tiles, Floor.Count);
            foreach (int count in kinds)
            {
                int each = Mathf.Clamp(count, 1, MixReagents.Length);
                yield return Clear();
                Errors.Begin();
                double pourMs = 0;
                long sent = FloorLiquidSubSystem.SentTiles;
                PerfWindow spreading = null;
                ushort[] reagents = System.Array.ConvertAll(MixReagents, SubstancesSubSystem.IndexOf);
                yield return PerfWindows.Measure(recorders, seconds, () =>
                {
                    Stopwatch watch = Stopwatch.StartNew();
                    for (int i = 0; i < poured; i++)
                    {
                        for (int kind = 0; kind < each; kind++)
                        {
                            liquids.Moves.Pour(Floor[i], MatterSite.External(MatterAccount.Admin), reagents[(i + kind) % reagents.Length], litres / each);
                        }
                    }

                    pourMs = watch.Elapsed.TotalMilliseconds;
                }, measured => spreading = measured);
                float spreadingSent = (FloorLiquidSubSystem.SentTiles - sent) / spreading.seconds;
                yield return new WaitForSecondsRealtime(warmup);
                sent = FloorLiquidSubSystem.SentTiles;
                PerfWindow settled = null;
                yield return PerfWindows.Measure(recorders, seconds, null, measured => settled = measured);
                Errors.End();
                Result.mix.Add(new MixPoint
                {
                    kinds = each,
                    tiles = poured,
                    litres = litres,
                    pourMs = (float)pourMs,
                    wetTiles = FloorLiquidView.WetTileCount,
                    liquidMeshes = FloorLiquidView.ChunkCount,
                    spreadingSentASecond = spreadingSent,
                    settledSentASecond = (FloorLiquidSubSystem.SentTiles - sent) / settled.seconds,
                    spreading = spreading,
                    settled = settled,
                    errors = Errors.Count,
                    errorSamples = Errors.Samples,
                });
                Debug.Log($"[liquid-perf] mix {each} kinds: pour {pourMs:F1} ms, settled frame mean {settled.frameMs.mean:F2} ms, errors {Errors.Count}");
                PerfWindows.Save(OutputPath, Result);
            }

            yield return PerfWindows.Capture(OutputPath, $"mix_{kinds[^1]}.raw");
            yield return Clear();
        }

        /// <summary>
        /// The nearest <paramref name="tiles"/> floor tiles are flooded with <paramref name="litres"/> each and left
        /// <paramref name="warmup"/> seconds; then gravity is switched <paramref name="switches"/> times. The frames are measured
        /// before each switch and for <paramref name="seconds"/> after it, while the liquid lifts or drops, and what is loaded is
        /// counted after. Gravity ends as it started.
        /// </summary>
        private static IEnumerator Flip(float warmup, float seconds, float litres, int tiles, int switches)
        {
            Prepare();
            using PerfRecorders recorders = new(MarkerNames);
            GravitySubSystem gravity = SubSystems.Get<GravitySubSystem>();
            bool started = gravity.StationHasGravity;
            yield return Clear();
            int flooded = Pour(tiles, litres);
            yield return new WaitForSecondsRealtime(warmup);
            Errors.Begin();
            for (int flip = 1; flip <= switches; flip++)
            {
                bool on = !gravity.StationHasGravity;
                PerfWindow before = null;
                yield return PerfWindows.Measure(recorders, BaselineSeconds, null, window => before = window);
                PerfWindow after = null;
                yield return PerfWindows.Measure(recorders, seconds, () => gravity.ServerSetGravity(on), window => after = window);
                yield return Resources.UnloadUnusedAssets();
                Result.flips.Add(new FlipSample
                {
                    flip = flip,
                    gravity = on,
                    tiles = flooded,
                    wetTiles = FloorLiquidView.WetTileCount,
                    gameObjects = ProceduralPerfAutomation.CountLoaded<GameObject>(),
                    meshes = ProceduralPerfAutomation.CountLoaded<Mesh>(),
                    materials = ProceduralPerfAutomation.CountLoaded<Material>(),
                    before = before,
                    after = after,
                    errors = Errors.Count,
                    errorSamples = Errors.Samples,
                });
                Debug.Log($"[liquid-perf] gravity {(on ? "on" : "off")} over {flooded} tiles: worst {after.frameMs.max:F1} ms against {before.frameMs.mean:F1} ms, errors {Errors.Count}");
                PerfWindows.Save(OutputPath, Result);
            }

            Errors.End();

            // One more, unmeasured: a Profiler capture of a switch, to see what its frames are spent on.
            yield return PerfWindows.Capture(OutputPath, "flip.raw", () => gravity.ServerSetGravity(!gravity.StationHasGravity));
            if (gravity.StationHasGravity != started)
            {
                gravity.ServerSetGravity(started);
                yield return new WaitForSecondsRealtime(1f);
            }

            yield return Clear();
        }

        /// <summary>
        /// <paramref name="cycles"/> times: <paramref name="tiles"/> floor tiles are flooded, left to spread, and cleared, and
        /// what stays in memory afterwards is recorded.
        /// </summary>
        private static IEnumerator Churn(int cycles, int tiles, float litres)
        {
            Prepare();
            using PerfRecorders recorders = new(MarkerNames);
            Errors.Begin();
            yield return Clear();
            yield return Settle(recorders, 0);
            for (int cycle = 1; cycle <= cycles; cycle++)
            {
                Pour(tiles, litres);
                yield return new WaitForSecondsRealtime(3f);
                yield return Clear();
                yield return Settle(recorders, cycle);
                Result.churnErrors = Errors.Count;
                Result.churnErrorSamples = Errors.Samples;
                PerfWindows.Save(OutputPath, Result);
            }

            Errors.End();
        }

        private static void Prepare()
        {
            if (!InstanceFinder.IsServerStarted || !InstanceFinder.IsClientStarted)
            {
                throw new InvalidOperationException("The floor liquid run pours on the server and measures its look, so it runs on a host.");
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
            {
                throw new InvalidOperationException("The floor liquid run needs a station: its liquid lies on the tile map.");
            }

            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
            {
                throw new InvalidOperationException("The floor liquid run floods the floor round the host's own body: embark first.");
            }

            UnityEngine.Application.runInBackground = true;
            QualitySettings.vSyncCount = 0;
            UnityEngine.Application.targetFrameRate = -1;
            Result.role = "host";
            Result.development = Debug.isDebugBuild;
            Result.editor = UnityEngine.Application.isEditor;
            Result.unity = UnityEngine.Application.unityVersion;
            Result.cpu = $"{SystemInfo.processorType} ({SystemInfo.processorCount} threads)";
            Result.gpu = SystemInfo.graphicsDeviceName;
            Result.screen = $"{Screen.width}x{Screen.height}";
            Result.gravity = SubSystems.Get<GravitySubSystem>().StationHasGravity;

            Centre = own.transform.position;
            FindFloor(tiles);
        }

        /// <summary>The floor tiles round the host, nearest first: a floor with no wall or door on it.</summary>
        private static void FindFloor(TileSubSystem tiles)
        {
            Floor.Clear();
            ITileQueryService query = tiles.QueryService;
            int map = tiles.CurrentMap.MapId;
            TileCoord home = query.WorldToTile(Centre, map);
            for (int x = -FloodReach; x <= FloodReach; x++)
            {
                for (int y = -FloodReach; y <= FloodReach; y++)
                {
                    TileCoord coord = new(map, home.Grid + new Vector2Int(x, y));
                    if (!query.TryGetOccupancy(coord, out TileOccupancy occupancy) || !occupancy.HasPlenum || occupancy.HasWall || occupancy.IsDoor)
                    {
                        continue;
                    }

                    Vector3 at = query.TileToWorld(coord);
                    at.y = Centre.y;
                    Floor.Add(at);
                }
            }

            Floor.Sort((a, b) => Vector3.Distance(a, Centre).CompareTo(Vector3.Distance(b, Centre)));
            if (Floor.Count < 50)
            {
                throw new InvalidOperationException($"Only {Floor.Count} floor tiles round the host at {Centre}.");
            }
        }

        // Pours on the nearest floor tiles: how many it poured on.
        private static int Pour(int count, float litres)
        {
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            int poured = Mathf.Min(count, Floor.Count);
            for (int i = 0; i < poured; i++)
            {
                liquids.Moves.Pour(Floor[i], MatterSite.External(MatterAccount.Admin), i % BloodEvery == BloodEvery - 1 ? CoreReagents.Blood : CoreReagents.Water, litres);
            }

            return poured;
        }

        private static void Spawn(Vector3 at, int index)
        {
            // The combat dummy wears the same every time, so runs compare.
            Entity entity = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.identity);
            if (entity.TryGetComponent(out CharacterController controller))
            {
                controller.enabled = false;
            }

            Walkers.Add(new Walker { Entity = entity, Body = entity.transform, Centre = at, Angle = index * 0.7f });
        }

        /// <summary>Moves the walkers round their circles every frame, while <see cref="IsWalking"/>.</summary>
        private static IEnumerator Walking()
        {
            while (IsWalking)
            {
                foreach (Walker walker in Walkers.Where(walker => walker.Entity != null))
                {
                    walker.Angle += WalkSpeed / WalkRadius * Time.deltaTime;
                    Vector3 position = walker.Centre + (new Vector3(Mathf.Cos(walker.Angle), 0f, Mathf.Sin(walker.Angle)) * WalkRadius);
                    Vector3 tangent = new(-Mathf.Sin(walker.Angle), 0f, Mathf.Cos(walker.Angle));
                    walker.Body.SetPositionAndRotation(position, Quaternion.LookRotation(tangent));
                }

                yield return null;
            }
        }

        // Clears the floor and waits until it has dried up on screen too, so the next measurement starts dry.
        private static IEnumerator Clear()
        {
            SubSystems.Get<FloorLiquidSubSystem>().ServerClear();
            float asked = Time.realtimeSinceStartup;
            while ((FloorLiquidView.WetTileCount > 0 || FloorLiquidView.ChunkCount > 0) && Time.realtimeSinceStartup - asked < DriedWithin)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.5f);
        }

        /// <summary>Frees what can be freed, then records what is still there.</summary>
        private static IEnumerator Settle(PerfRecorders recorders, int cycle)
        {
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            yield return null;
            yield return null;
            Result.churn.Add(new ChurnPoint
            {
                cycle = cycle,
                totalMemoryMb = recorders.TotalMemory.LastValue / (1024f * 1024f),
                managedMb = GC.GetTotalMemory(true) / (1024f * 1024f),
                gameObjects = ProceduralPerfAutomation.CountLoaded<GameObject>(),
                meshes = ProceduralPerfAutomation.CountLoaded<Mesh>(),
                wetTiles = FloorLiquidView.WetTileCount,
                liquidMeshes = FloorLiquidView.ChunkCount,
            });
            Debug.Log($"[liquid-perf] churn {cycle}: {Result.churn[^1].meshes} meshes, {Result.churn[^1].managedMb:F1} MB managed, errors {Errors.Count}");
        }

        private sealed class Walker
        {
            public Entity Entity;
            public Transform Body;
            public Vector3 Centre;
            public float Angle;
        }

        [Serializable]
        private sealed class Report
        {
            public string role;
            public bool development;
            public bool editor;
            public string unity;
            public string cpu;
            public string gpu;
            public string screen;
            public bool gravity;
            public List<SteadyPoint> steady = new();
            public List<FloodSample> floods = new();
            public List<WadePoint> wade = new();
            public List<MixPoint> mix = new();
            public List<FlipSample> flips = new();
            public List<ChurnPoint> churn = new();
            public int churnErrors;
            public string[] churnErrorSamples;
        }

        [Serializable]
        private struct SteadyPoint
        {
            public int tiles;
            public float litres;
            public int wetTiles;
            public int liquidMeshes;
            public float sentTilesASecond;
            public PerfWindow window;
            public PerfMarkerMean[] breakdown;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct FloodSample
        {
            public int repeat;
            public float litres;
            public int wetTiles;
            public float sentTilesASecond;
            public PerfWindow baseline;
            public PerfWindow after;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct WadePoint
        {
            public int bodies;
            public int wading;
            public int wetTiles;
            public float sentTilesASecond;
            public PerfWindow window;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct MixPoint
        {
            public int kinds;
            public int tiles;
            public float litres;
            public float pourMs;
            public int wetTiles;
            public int liquidMeshes;
            public float spreadingSentASecond;
            public float settledSentASecond;
            public PerfWindow spreading;
            public PerfWindow settled;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct FlipSample
        {
            public int flip;
            public bool gravity;
            public int tiles;
            public int wetTiles;
            public int gameObjects;
            public int meshes;
            public int materials;
            public PerfWindow before;
            public PerfWindow after;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct ChurnPoint
        {
            public int cycle;
            public float totalMemoryMb;
            public float managedMb;
            public int gameObjects;
            public int meshes;
            public int wetTiles;
            public int liquidMeshes;
        }
    }
}
