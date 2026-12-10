using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.IngameConsoleSystem.Commands;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Liquids;
using SS3D.Systems.Tile;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.Profiling;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The gib's performance and stability run, on a host playing a round on a station (Testing/performance/README.md,
    /// Gibbing). <c>gib_spike</c> measures the frames round one gib with people standing by; <c>gib_steady</c> the frames
    /// with the remains of more and more gibs in view; <c>gib_churn</c> gibs and clears over and over, recording what
    /// stays behind; <c>gib_explode</c> measures explode against the hull, so it goes last. Each writes JSON for
    /// Testing/performance/gib_perf.py after every step, so a run that dies keeps what it measured.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Test automation, not gameplay; tech-debt P8.1 moves Systems/Testing out of SS3D.Systems (TECH_DEBT 1.12).")]
    internal static class GibPerfAutomation
    {
        // Spots are open floor this near the host's body, and never on its own tile or the ones beside it.
        private const float SpotReach = 8f;
        private const float SpotClearance = 1.5f;

        // A spike is measured against this many seconds just before it.
        private const float BaselineSeconds = 1.5f;

        // The frames after a gib kept one by one in the JSON.
        private const int SeriesFrames = 40;

        // Bodies are given this long to start on every machine before anything is measured.
        private const float SpawnSettleSeconds = 1.5f;

        // How long every marker is recorded for, after a steady measurement, and then a Profiler capture.
        private const float BreakdownSeconds = 4f;
        private const float CaptureSeconds = 1.5f;

        private static readonly string[] MarkerNames =
        {
            GibProfiling.ServerGibName, GibProfiling.BurstName, GibProfiling.SpatterName, GibProfiling.SplatsName,
            GibProfiling.RopesName, GibProfiling.SootName, FloorLiquidRunner.FrameMarkerName, FloorLiquidSubSystem.StepMarkerName,
            "FloorLiquidView.Sample", "FloorLiquidView.BuildMeshes", "SS3D.Blast.Spread", "SS3D.Blast.Crew", "SS3D.Blast.Demolition",
        };

        private static readonly Report Result = new();
        private static readonly List<Entity> Spawned = new();
        private static readonly HashSet<Item> ItemsBefore = new();
        private static readonly List<string> ErrorSamples = new();
        private static readonly List<Vector3> Spots = new();
        private static string OutputPath;
        private static Vector3 Centre;
        private static int Errors;

        /// <summary>Runs one of the test script's gib performance opcodes, and signals a measurement done.</summary>
        public static IEnumerator Run(object sender, AutomationInstruction instruction)
        {
            string[] args = instruction.Args;
            switch (instruction.Opcode)
            {
                // Where the others write their JSON.
                case "gib_output":
                    OutputPath = instruction.ArgsJoined;
                    break;

                // <repeats> <bystanders> <seconds after>: the frames round one gib, the people round it bloodied.
                case "gib_spike":
                    yield return Spike(int.Parse(args[0]), int.Parse(args[1]), Number(args[2]));
                    TestSignal.Emit(sender, "GibSpikeDone");
                    break;

                // <warmup s> <sample s> <bystanders> <gibs>...: the frames with that many gibs' remains lying round.
                case "gib_steady":
                    yield return Steady(Number(args[0]), Number(args[1]), int.Parse(args[2]), Array.ConvertAll(args[3..], int.Parse));
                    TestSignal.Emit(sender, "GibSteadyDone");
                    break;

                // <cycles> <bodies>: gibs a crowd and clears it away, recording what stays behind.
                case "gib_churn":
                    yield return Churn(int.Parse(args[0]), int.Parse(args[1]));
                    TestSignal.Emit(sender, "GibChurnDone");
                    break;

                // <repeats> <seconds after>: explode against the hull, the wall broken and the room let out to space.
                case "gib_explode":
                    yield return Explode(int.Parse(args[0]), Number(args[1]));
                    TestSignal.Emit(sender, "GibExplodeDone");
                    break;
            }
        }

        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// <paramref name="repeats"/> times: a body with <paramref name="bystanders"/> people round it is gibbed, and the
        /// frames before it and for <paramref name="seconds"/> after are measured. Each time starts clean, at the same spot.
        /// </summary>
        private static IEnumerator Spike(int repeats, int bystanders, float seconds)
        {
            Prepare();
            using Recorders recorders = new();
            Vector3 victimSpot = Spots.FirstOrDefault(spot => Vector3.Distance(spot, Centre) >= 2.5f);
            List<Vector3> around = Spots.Where(spot => spot != victimSpot && Vector3.Distance(spot, victimSpot) <= 2.6f)
                .OrderBy(spot => Vector3.Distance(spot, victimSpot)).Take(bystanders).ToList();

            for (int repeat = 0; repeat < repeats; repeat++)
            {
                BeginErrors();
                Entity victim = SpawnDummy(victimSpot);
                foreach (Vector3 spot in around)
                {
                    SpawnDummy(spot);
                }

                yield return new WaitForSecondsRealtime(SpawnSettleSeconds);
                Window baseline = null;
                yield return Measure(recorders, BaselineSeconds, null, window => baseline = window);

                Window after = null;
                yield return Measure(recorders, seconds, () => Gib(victim, explode: false), window => after = window);
                EndErrors();
                Result.spikes.Add(new SpikeSample
                {
                    repeat = repeat,
                    bystanders = around.Count,
                    bloodied = CountBloodied(),
                    baseline = baseline,
                    after = after,
                    errors = Errors,
                    errorSamples = ErrorSamples.ToArray(),
                });
                Debug.Log($"[gib-perf] spike {repeat}: worst {after.frameMs.max:F1} ms against {baseline.frameMs.mean:F1} ms, errors {Errors}");
                Save();
                yield return Clear();
            }

            // One more, unmeasured: a Profiler capture of the gib, to see what its frame is spent on.
            Entity last = SpawnDummy(victimSpot);
            foreach (Vector3 spot in around)
            {
                SpawnDummy(spot);
            }

            yield return new WaitForSecondsRealtime(SpawnSettleSeconds);
            yield return Capture("gib.raw", () => Gib(last, explode: false));
            yield return Clear();
        }

        /// <summary>
        /// <paramref name="bystanders"/> people stand round the host while bodies are gibbed a little further out, until
        /// each count in <paramref name="counts"/> has been gibbed; at each, the frames are measured once the remains have
        /// had <paramref name="warmup"/> seconds to settle.
        /// </summary>
        private static IEnumerator Steady(float warmup, float seconds, int bystanders, int[] counts)
        {
            Prepare();
            using Recorders recorders = new();
            List<Vector3> near = Spots.Where(spot => Vector3.Distance(spot, Centre) < 3.2f).Take(bystanders).ToList();
            List<Vector3> far = Spots.Except(near).ToList();
            foreach (Vector3 spot in near)
            {
                SpawnDummy(spot);
            }

            yield return new WaitForSecondsRealtime(SpawnSettleSeconds);
            int gibbed = 0;
            BeginErrors();
            foreach (int count in counts)
            {
                while (gibbed < count)
                {
                    Entity victim = SpawnDummy(far[gibbed % far.Count]);
                    yield return new WaitForSecondsRealtime(0.3f);
                    Gib(victim, explode: false);
                    gibbed++;
                    yield return new WaitForSecondsRealtime(0.2f);
                }

                yield return new WaitForSecondsRealtime(warmup);
                Window window = null;
                yield return Measure(recorders, seconds, null, measured => window = measured);
                MarkerMean[] breakdown = null;
                yield return Breakdown(measured => breakdown = measured);
                yield return Capture($"steady_{gibbed}.raw");
                Result.steady.Add(new SteadyPoint
                {
                    breakdown = breakdown,
                    gibs = gibbed,
                    bystanders = near.Count,
                    bloodied = CountBloodied(),
                    ropes = UnityEngine.Object.FindObjectsByType<GutRope>(FindObjectsSortMode.None).Length,
                    wetTiles = FloorLiquidView.WetTileCount,
                    liquidMeshes = FloorLiquidView.ChunkCount,
                    window = window,
                    errors = Errors,
                    errorSamples = ErrorSamples.ToArray(),
                });
                Debug.Log($"[gib-perf] steady {gibbed} gibs: frame mean {window.frameMs.mean:F2} ms, errors {Errors}");
                Save();
            }

            EndErrors();
            yield return Clear();
        }

        /// <summary>
        /// <paramref name="cycles"/> times: <paramref name="count"/> bodies are spawned, gibbed and cleared away as a round's
        /// end does, and what stays in memory afterwards is recorded.
        /// </summary>
        private static IEnumerator Churn(int cycles, int count)
        {
            Prepare();
            using Recorders recorders = new();
            BeginErrors();
            yield return Settle(recorders, 0);
            for (int cycle = 1; cycle <= cycles; cycle++)
            {
                List<Entity> victims = Spots.Take(count).Select(SpawnDummy).ToList();
                yield return new WaitForSecondsRealtime(SpawnSettleSeconds);
                foreach (Entity victim in victims)
                {
                    Gib(victim, explode: false);
                    yield return null;
                }

                yield return new WaitForSecondsRealtime(4f);
                yield return Clear();
                yield return Settle(recorders, cycle);
                Result.churnErrors = Errors;
                Result.churnErrorSamples = ErrorSamples.ToArray();
                Save();
            }

            EndErrors();
        }

        /// <summary>
        /// <paramref name="repeats"/> times, each at a different stretch of hull: a body against it is exploded, and the
        /// frames before and for <paramref name="seconds"/> after are measured. The breaches stay, so this goes last.
        /// </summary>
        private static IEnumerator Explode(int repeats, float seconds)
        {
            Prepare();
            using Recorders recorders = new();
            List<Vector3> hull = HullSpots(repeats + 1);
            if (hull.Count == 0)
            {
                Debug.LogWarning("[gib-perf] no floor against the hull near the host: explode not measured");
                yield break;
            }

            int measured = Mathf.Min(repeats, hull.Count);
            for (int repeat = 0; repeat < measured; repeat++)
            {
                BeginErrors();
                Entity victim = SpawnDummy(hull[repeat]);
                yield return new WaitForSecondsRealtime(SpawnSettleSeconds);
                Window baseline = null;
                yield return Measure(recorders, BaselineSeconds, null, window => baseline = window);

                Window after = null;
                yield return Measure(recorders, seconds, () => Gib(victim, explode: true), window => after = window);
                EndErrors();
                Result.explodes.Add(new SpikeSample
                {
                    repeat = repeat,
                    bloodied = CountBloodied(),
                    baseline = baseline,
                    after = after,
                    errors = Errors,
                    errorSamples = ErrorSamples.ToArray(),
                });
                Debug.Log($"[gib-perf] explode {repeat}: worst {after.frameMs.max:F1} ms against {baseline.frameMs.mean:F1} ms, errors {Errors}");
                Save();
                yield return Clear();
            }

            if (hull.Count > measured)
            {
                Entity last = SpawnDummy(hull[measured]);
                yield return new WaitForSecondsRealtime(SpawnSettleSeconds);
                yield return Capture("explode.raw", () => Gib(last, explode: true));
                yield return Clear();
            }
        }

        private static void Prepare()
        {
            if (!InstanceFinder.IsServerStarted || !InstanceFinder.IsClientStarted)
            {
                throw new InvalidOperationException("The gib run spawns bodies and measures their look, so it runs on a host.");
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
            {
                throw new InvalidOperationException("The gib run needs a station: its pools, spray and blast live on the tile map.");
            }

            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
            {
                throw new InvalidOperationException("The gib run measures round the host's own body: embark first.");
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

            Centre = own.transform.position;
            ItemsBefore.Clear();
            ItemsBefore.UnionWith(UnityEngine.Object.FindObjectsByType<Item>(FindObjectsSortMode.None));
            FindSpots(tiles);
        }

        /// <summary>Open floor round the host, nearest first: a floor tile with no wall, door or furniture, clear to head height.</summary>
        private static void FindSpots(TileSubSystem tiles)
        {
            Spots.Clear();
            ITileQueryService query = tiles.QueryService;
            int map = tiles.CurrentMap.MapId;
            TileCoord home = query.WorldToTile(Centre, map);
            int reach = Mathf.CeilToInt(SpotReach);
            for (int x = -reach; x <= reach; x++)
            {
                for (int y = -reach; y <= reach; y++)
                {
                    TileCoord coord = new(map, home.Grid + new Vector2Int(x, y));
                    Vector3 at = query.TileToWorld(coord);
                    at.y = Centre.y;
                    float distance = Vector3.Distance(at, Centre);
                    if (distance < SpotClearance || distance > SpotReach || !IsOpenFloor(query, coord))
                    {
                        continue;
                    }

                    if (!Physics.CheckCapsule(at + (Vector3.up * 0.4f), at + (Vector3.up * 1.6f), 0.3f, FloorLiquidGround.Mask,
                            QueryTriggerInteraction.Ignore))
                    {
                        Spots.Add(at);
                    }
                }
            }

            Spots.Sort((a, b) => Vector3.Distance(a, Centre).CompareTo(Vector3.Distance(b, Centre)));
            if (Spots.Count < 8)
            {
                throw new InvalidOperationException($"Only {Spots.Count} open floor tiles round the host at {Centre}.");
            }
        }

        private static bool IsOpenFloor(ITileQueryService query, TileCoord coord)
        {
            return query.TryGetOccupancy(coord, out TileOccupancy occupancy) && occupancy.HasPlenum && !occupancy.HasWall
                && !occupancy.IsDoor && !query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant _);
        }

        /// <summary>Open floor tiles with a wall beside them and space past the wall, at least 3 tiles from the host, nearest first.</summary>
        private static List<Vector3> HullSpots(int most)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            ITileQueryService query = tiles.QueryService;
            int map = tiles.CurrentMap.MapId;
            TileCoord home = query.WorldToTile(Centre, map);
            Vector2Int[] sides = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            List<(TileCoord Coord, float Distance)> found = new();
            for (int x = -14; x <= 14; x++)
            {
                for (int y = -14; y <= 14; y++)
                {
                    TileCoord coord = new(map, home.Grid + new Vector2Int(x, y));
                    float distance = new Vector2(x, y).magnitude;
                    if (distance < 3f || !IsOpenFloor(query, coord))
                    {
                        continue;
                    }

                    foreach (Vector2Int side in sides)
                    {
                        TileCoord wall = new(map, coord.Grid + side);
                        TileCoord past = new(map, coord.Grid + (side * 2));
                        bool isWall = query.TryGetOccupancy(wall, out TileOccupancy w) && w.HasWall && !w.IsDoor;
                        bool isSpace = !query.TryGetOccupancy(past, out TileOccupancy p) || (!p.HasPlenum && !p.HasWall);
                        if (isWall && isSpace)
                        {
                            found.Add((coord, distance));
                            break;
                        }
                    }
                }
            }

            // Apart from each other, so each blast meets a wall of its own.
            List<TileCoord> chosen = new();
            foreach ((TileCoord coord, float _) in found.OrderBy(entry => entry.Distance))
            {
                if (chosen.Count < most && chosen.All(other => (other.Grid - coord.Grid).sqrMagnitude > 9))
                {
                    chosen.Add(coord);
                }
            }

            return chosen.Select(coord =>
            {
                Vector3 at = query.TileToWorld(coord);
                at.y = Centre.y;
                return at;
            }).ToList();
        }

        private static Entity SpawnDummy(Vector3 at)
        {
            // The combat dummy wears the same every time, so runs compare.
            Entity entity = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.LookRotation(Centre - at == Vector3.zero ? Vector3.forward : Centre - at));
            Spawned.Add(entity);
            return entity;
        }

        private static void Gib(Entity victim, bool explode)
        {
            if (victim == null || !victim.TryGetComponent(out HumanHealthController health))
            {
                Debug.LogError("[gib-perf] the body to gib is gone");
                return;
            }

            string refusal;
            bool done = explode ? ExplodeCommand.TryServerExplode(health, out refusal) : HumanGibbing.TryServerGib(health, out refusal);
            if (!done)
            {
                Debug.LogError($"[gib-perf] could not gib {victim.name}: {refusal}");
            }
        }

        /// <summary>People spawned by the run whose soot view holds blood.</summary>
        private static int CountBloodied()
        {
            int bloodied = 0;
            foreach (Entity entity in Spawned)
            {
                if (entity != null && entity.gameObject.activeInHierarchy && entity.TryGetComponent(out CharacterSoot soot)
                    && soot.Bloodied)
                {
                    bloodied++;
                }
            }

            return bloodied;
        }

        /// <summary>Takes away what the run spawned and what the gibs left, as a round's end does.</summary>
        private static IEnumerator Clear()
        {
            List<Entity> removed = Spawned.Where(entity => entity != null && entity.IsSpawned).ToList();
            foreach (Entity entity in removed)
            {
                foreach (AttachedContainer container in entity.GetComponentsInChildren<AttachedContainer>(true))
                {
                    foreach (Item item in container.Items.ToList())
                    {
                        if (item != null && item.IsSpawned)
                        {
                            item.Delete();
                        }
                    }
                }

                InstanceFinder.ServerManager.Despawn(entity.gameObject);
            }

            Spawned.Clear();
            foreach (Item item in UnityEngine.Object.FindObjectsByType<Item>(FindObjectsSortMode.None))
            {
                if (!ItemsBefore.Contains(item) && item.IsSpawned)
                {
                    item.Delete();
                }
            }

            GibRemains.ClearAll();
            BloodSplats.Clear();
            BloodDecalSpawner.Clear();
            SubSystems.Get<FloorLiquidSubSystem>().ServerClear();

            float asked = Time.realtimeSinceStartup;
            while (removed.Any(entity => entity != null && entity.gameObject.activeInHierarchy)
                   && Time.realtimeSinceStartup - asked < 20f)
            {
                yield return null;
            }

            yield return new WaitForSecondsRealtime(0.5f);
        }

        /// <summary>
        /// Puts the player's cursor in the middle of the view, for this player only (the desktop's stays where it is).
        /// Finding what is under the cursor costs up to 2 ms, and nothing with the cursor off the window, so two runs
        /// don't compare with it wherever the desktop's happened to be.
        /// </summary>
        private static void HoldCursor()
        {
            if (Mouse.current != null)
            {
                InputSystem.QueueStateEvent(Mouse.current, new MouseState { position = new Vector2(Screen.width, Screen.height) * 0.5f });
            }
        }

        /// <summary>
        /// The frames of the next <paramref name="seconds"/>; <paramref name="first"/>, if any, runs at the start of the
        /// first of them (the gib), so its cost lands in the window.
        /// </summary>
        private static IEnumerator Measure(Recorders recorders, float seconds, Action first, Action<Window> done)
        {
            List<float> frame = new();
            List<float> main = new();
            List<float> allocated = new();
            List<float>[] markers = recorders.Markers.Select(_ => new List<float>()).ToArray();
            int over33 = 0;
            int over50 = 0;

            // The recorders read the frame before: skip the one that began before this window.
            yield return null;
            int collections = GC.CollectionCount(0);
            float start = Time.realtimeSinceStartup;
            first?.Invoke();
            while (Time.realtimeSinceStartup - start < seconds)
            {
                HoldCursor();
                yield return null;
                float milliseconds = Time.unscaledDeltaTime * 1000f;
                frame.Add(milliseconds);
                over33 += milliseconds > 33.4f ? 1 : 0;
                over50 += milliseconds > 50f ? 1 : 0;
                main.Add(recorders.MainThread.LastValue / 1e6f);
                allocated.Add(recorders.Allocated.LastValue);
                for (int i = 0; i < markers.Length; i++)
                {
                    markers[i].Add(recorders.Markers[i].LastValue / 1e6f);
                }
            }

            done(new Window
            {
                frames = frame.Count,
                seconds = Time.realtimeSinceStartup - start,
                frameMs = Stat.Of(frame),
                mainThreadMs = Stat.Of(main),
                allocatedBytes = Stat.Of(allocated),
                allocatedTotalKb = allocated.Sum() / 1024f,
                collections = GC.CollectionCount(0) - collections,
                framesOver33 = over33,
                framesOver50 = over50,
                seriesMs = frame.Take(SeriesFrames).ToArray(),
                markers = markers.Select((values, i) => new MarkerStat
                {
                    name = MarkerNames[i],
                    totalMs = values.Sum(),
                    ms = Stat.Of(values),
                }).ToArray(),
                totalMemoryMb = recorders.TotalMemory.LastValue / (1024f * 1024f),
            });
        }

        /// <summary>
        /// The mean a frame of every Profiler marker on the main thread, and of the render and physics counters, that isn't
        /// nothing: where a measurement's time goes. In a window of its own, as recording them all slows the frame.
        /// </summary>
        private static IEnumerator Breakdown(Action<MarkerMean[]> done)
        {
            // Without the wrap-around a recorder keeps the first frame it sees, half of it here, and stops.
            const ProfilerRecorderOptions CounterOptions = ProfilerRecorderOptions.StartImmediately | ProfilerRecorderOptions.WrapAroundWhenCapacityReached;
            const ProfilerRecorderOptions Options = CounterOptions | ProfilerRecorderOptions.SumAllSamplesInFrame | ProfilerRecorderOptions.CollectOnlyOnCurrentThread;
            List<ProfilerRecorderHandle> handles = new();
            ProfilerRecorderHandle.GetAvailable(handles);
            List<(ProfilerRecorderDescription Description, ProfilerRecorder Recorder)> recorders = new();
            foreach (ProfilerRecorderHandle handle in handles)
            {
                ProfilerRecorderDescription description = ProfilerRecorderHandle.GetDescription(handle);
                bool time = description.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds;
                if (time || description.Category == ProfilerCategory.Render || description.Category == ProfilerCategory.Physics)
                {
                    recorders.Add((description, new ProfilerRecorder(handle, 1, time ? Options : CounterOptions)));
                }
            }

            double[] sums = new double[recorders.Count];
            int frames = 0;
            yield return null;
            yield return null;
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < BreakdownSeconds)
            {
                HoldCursor();
                yield return null;
                frames++;
                for (int i = 0; i < sums.Length; i++)
                {
                    sums[i] += recorders[i].Recorder.LastValue;
                }
            }

            List<MarkerMean> means = new();
            for (int i = 0; i < sums.Length; i++)
            {
                ProfilerRecorderDescription description = recorders[i].Description;
                bool time = description.UnitType == ProfilerMarkerDataUnit.TimeNanoseconds;
                double mean = sums[i] / frames / (time ? 1e6 : 1);
                if (mean > 0.001)
                {
                    means.Add(new MarkerMean { name = description.Name, category = description.Category.Name, time = time, mean = (float)mean });
                }

                recorders[i].Recorder.Dispose();
            }

            done(means.ToArray());
        }

        /// <summary>
        /// Writes a short Profiler capture beside the JSON, for the Editor's Profiler window (Load): it names what the
        /// breakdown can't, each script's own Update among them. Development players only.
        /// </summary>
        private static IEnumerator Capture(string fileName, Action first = null)
        {
            if (!Debug.isDebugBuild || UnityEngine.Application.isEditor || string.IsNullOrEmpty(OutputPath))
            {
                yield break;
            }

            Profiler.logFile = Path.Combine(Path.GetDirectoryName(OutputPath) ?? ".", fileName);
            Profiler.enableBinaryLog = true;
            Profiler.enabled = true;
            yield return null;
            yield return null;
            first?.Invoke();
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < CaptureSeconds)
            {
                HoldCursor();
                yield return null;
            }

            Profiler.enabled = false;
            Profiler.enableBinaryLog = false;
            Profiler.logFile = string.Empty;
        }

        /// <summary>Frees what can be freed, then records what is still there.</summary>
        private static IEnumerator Settle(Recorders recorders, int cycle)
        {
            ClearConsoleLogs();
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            yield return null;
            yield return null;
            Result.churn.Add(new ChurnPoint
            {
                cycle = cycle,
                totalMemoryMb = recorders.TotalMemory.LastValue / (1024f * 1024f),
                managedMb = GC.GetTotalMemory(true) / (1024f * 1024f),
                gameObjects = Resources.FindObjectsOfTypeAll<GameObject>().Length,
                meshes = Resources.FindObjectsOfTypeAll<Mesh>().Length,
                items = UnityEngine.Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Length,
                ropes = Resources.FindObjectsOfTypeAll<GutRope>().Length,
                remains = Resources.FindObjectsOfTypeAll<GibRemains>().Length,
                wetTiles = FloorLiquidView.WetTileCount,
                liquidMeshes = FloorLiquidView.ChunkCount,
            });
            Debug.Log($"[gib-perf] churn {cycle}: {Result.churn[^1].gameObjects} GameObjects, {Result.churn[^1].managedMb:F1} MB managed, errors {Errors}");
        }

        private static void BeginErrors()
        {
            Errors = 0;
            ErrorSamples.Clear();
            UnityEngine.Application.logMessageReceived += CountError;
        }

        private static void EndErrors() => UnityEngine.Application.logMessageReceived -= CountError;

        private static void CountError(string condition, string stackTrace, LogType type)
        {
            if (type is not (LogType.Error or LogType.Exception or LogType.Assert))
            {
                return;
            }

            Errors++;
            string first = $"{type}: {condition}\n{stackTrace}";
            if (ErrorSamples.Count < 8 && !ErrorSamples.Any(sample => sample.StartsWith($"{type}: {condition}", StringComparison.Ordinal)))
            {
                ErrorSamples.Add(first.Length > 1200 ? first[..1200] : first);
            }
        }

        /// <summary>
        /// Empties the in-game console's log list. It keeps every distinct line it is sent, with its stack trace, and a
        /// gib's items each log their spawn, so it grows with any logging; the churn counts what the gib keeps, not that.
        /// Found by name: this assembly doesn't reference the console's.
        /// </summary>
        private static void ClearConsoleLogs()
        {
            Type console = Type.GetType("IngameDebugConsole.DebugLogManager, IngameDebugConsole.Runtime");
            object instance = console?.GetProperty("Instance")?.GetValue(null);
            if (instance is UnityEngine.Object live && live != null)
            {
                console.GetMethod("ClearLogs")?.Invoke(instance, null);
            }
        }

        private static void Save()
        {
            if (!string.IsNullOrEmpty(OutputPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(OutputPath) ?? ".");
                File.WriteAllText(OutputPath, JsonUtility.ToJson(Result, true));
            }
        }

        /// <summary>The Profiler counters a window reads. Custom markers and the allocation counter need a development player.</summary>
        private sealed class Recorders : IDisposable
        {
            public ProfilerRecorder MainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            public ProfilerRecorder Allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            public ProfilerRecorder TotalMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            public readonly ProfilerRecorder[] Markers = MarkerNames.Select(name => ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name)).ToArray();

            public void Dispose()
            {
                MainThread.Dispose();
                Allocated.Dispose();
                TotalMemory.Dispose();
                foreach (ProfilerRecorder marker in Markers)
                {
                    marker.Dispose();
                }
            }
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
            public List<SpikeSample> spikes = new();
            public List<SteadyPoint> steady = new();
            public List<ChurnPoint> churn = new();
            public int churnErrors;
            public string[] churnErrorSamples;
            public List<SpikeSample> explodes = new();
        }

        [Serializable]
        private sealed class Window
        {
            public int frames;
            public float seconds;
            public Stat frameMs;
            public Stat mainThreadMs;
            public Stat allocatedBytes;
            public float allocatedTotalKb;
            public int collections;
            public int framesOver33;
            public int framesOver50;
            public float[] seriesMs;
            public MarkerStat[] markers;
            public float totalMemoryMb;
        }

        [Serializable]
        private struct Stat
        {
            public float mean;
            public float p50;
            public float p95;
            public float p99;
            public float max;

            public static Stat Of(List<float> values)
            {
                if (values.Count == 0)
                {
                    return default;
                }

                float[] sorted = values.OrderBy(value => value).ToArray();
                float At(float share) => sorted[Mathf.Clamp(Mathf.CeilToInt(share * sorted.Length) - 1, 0, sorted.Length - 1)];
                return new Stat { mean = values.Average(), p50 = At(0.5f), p95 = At(0.95f), p99 = At(0.99f), max = sorted[^1] };
            }
        }

        [Serializable]
        private struct MarkerStat
        {
            public string name;
            public float totalMs;
            public Stat ms;
        }

        [Serializable]
        private struct SpikeSample
        {
            public int repeat;
            public int bystanders;
            public int bloodied;
            public Window baseline;
            public Window after;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct SteadyPoint
        {
            public int gibs;
            public int bystanders;
            public int bloodied;
            public int ropes;
            public int wetTiles;
            public int liquidMeshes;
            public Window window;
            public MarkerMean[] breakdown;
            public int errors;
            public string[] errorSamples;
        }

        // time: milliseconds a frame on the main thread, else a counter's value.
        [Serializable]
        private struct MarkerMean
        {
            public string name;
            public string category;
            public bool time;
            public float mean;
        }

        [Serializable]
        private struct ChurnPoint
        {
            public int cycle;
            public float totalMemoryMb;
            public float managedMb;
            public int gameObjects;
            public int meshes;
            public int items;
            public int ropes;
            public int remains;
            public int wetTiles;
            public int liquidMeshes;
        }
    }
}
