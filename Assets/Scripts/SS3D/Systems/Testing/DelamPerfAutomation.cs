#pragma warning disable SS3D0013 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Supermatter;
using SS3D.Systems.Tile;
using UnityEngine;
using static SS3D.Systems.Testing.PerfWindows;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The supermatter delamination's performance run, on a host playing a round on a station with an engine
    /// (Testing/performance/README.md, Delamination). <c>delam_run</c> stands the host's body away from the crystal,
    /// measures the frames with the engine quiet and then running hot (arcs), pushes it past the explosion point and
    /// records every frame from the countdown through the blast and the demolition after it, then the aftermath.
    /// Writes JSON for Testing/performance/delam_perf.py after every step, so a run that dies keeps what it measured.
    /// </summary>
    internal static class DelamPerfAutomation
    {
        private static readonly string[] MarkerNames =
        {
            "SS3D.Supermatter.Arcs", "SS3D.Blast.Spread", "SS3D.Blast.Crew", "SS3D.Blast.Floors", "SS3D.Blast.Demolition",
            "SS3D.Atmos.Sim", "SS3D.Electricity.Tick",
        };

        // Each window is measured after this long, so what the last step started has settled.
        private const float SettleSeconds = 3f;

        // Kept in the timeline before the blast, to compare its frames with.
        private const float BeforeBlastSeconds = 3f;

        // The countdown is 15 s; a delamination that hasn't come by this is a failed run.
        private const float CountdownTimeoutSeconds = 40f;

        // The demolition queue must drain by this long after the blast, or the run says so and goes on.
        private const float DrainTimeoutSeconds = 30f;

        private static readonly Report Result = new();
        private static readonly PerfErrors Errors = new();
        private static string OutputPath;

        public static bool Handles(string opcode) => opcode is "delam_output" or "delam_run";

        /// <summary>Runs one of the test script's delamination performance opcodes, and signals the run done.</summary>
        public static IEnumerator Run(object sender, AutomationInstruction instruction)
        {
            string[] args = instruction.Args;
            switch (instruction.Opcode)
            {
                // Where the run writes its JSON.
                case "delam_output":
                    OutputPath = instruction.ArgsJoined;
                    break;

                // <tiles from the crystal> <hot MeV> <seconds measured quiet and hot> <seconds after the drain> <capture 0|1>
                case "delam_run":
                    yield return Delaminate(Number(args[0]), Number(args[1]), Number(args[2]), Number(args[3]), args[4] == "1");
                    TestSignal.Emit(sender, "DelamRunDone");
                    break;
            }
        }

        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        private static IEnumerator Delaminate(float distance, float hotMeV, float seconds, float afterSeconds, bool capture)
        {
            SupermatterCrystal crystal = Prepare();
            yield return StandAway(crystal, distance);
            using PerfRecorders recorders = new(MarkerNames);
            Errors.Begin();

            // The engine as the map left it.
            yield return new WaitForSecondsRealtime(SettleSeconds);
            yield return Measure(recorders, seconds, null, window => Result.quiet = window);
            Save();

            // Running hot: the energy held up, so it arcs every step.
            void HoldHot()
            {
                if (crystal != null && crystal.Model.InternalEnergy < hotMeV)
                {
                    crystal.Model.AddExternalPower(hotMeV - crystal.Model.InternalEnergy);
                }
            }

            float until = Time.realtimeSinceStartup + SettleSeconds;
            while (Time.realtimeSinceStartup < until)
            {
                HoldHot();
                yield return null;
            }

            yield return MeasureWhile(recorders, seconds, HoldHot, window => Result.hot = window);
            Save();

            // Past the explosion point: the countdown runs out and the crystal delaminates on its own atmos tick.
            yield return Timeline(recorders, crystal, HoldHot, capture);
            Save();

            yield return new WaitForSecondsRealtime(SettleSeconds);
            yield return Measure(recorders, afterSeconds, null, window => Result.aftermath = window);
            Errors.End();
            Result.errors = Errors.Count;
            Result.errorSamples = Errors.Samples;
            Debug.Log($"[delam-perf] blast frame {Result.blastFrameMs:F1} ms, drained in {Result.drainSeconds:F2} s, errors {Errors.Count}");
            Save();
        }

        private static SupermatterCrystal Prepare()
        {
            if (!InstanceFinder.IsServerStarted || !InstanceFinder.IsClientStarted)
            {
                throw new InvalidOperationException("The delamination run drives the crystal and measures the look, so it runs on a host.");
            }

            if (!SubSystems.TryGet(out TileSubSystem tiles) || tiles.CurrentMap == null || tiles.QueryService == null)
            {
                throw new InvalidOperationException("The delamination run needs a station.");
            }

            SupermatterCrystal crystal = SceneRegistry<SupermatterCrystal>.All.FirstOrDefault();
            if (crystal == null)
            {
                throw new InvalidOperationException("The delamination run needs a station with a supermatter crystal on it.");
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
            Result.spawnedObjects = InstanceFinder.ServerManager.Objects.Spawned.Count;
            return crystal;
        }

        /// <summary>
        /// Stands the host's body on open floor <paramref name="distance"/> tiles or a little more from the crystal, facing
        /// it: outside the blast, with the camera on the station round it.
        /// </summary>
        private static IEnumerator StandAway(SupermatterCrystal crystal, float distance)
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
            {
                throw new InvalidOperationException("The delamination run moves the host's own body: embark first.");
            }

            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            ITileQueryService query = tiles.QueryService;
            TileCoord centre = crystal.Coord;
            int reach = Mathf.CeilToInt(distance) + 8;
            TileCoord best = default;
            float bestError = float.MaxValue;
            for (int x = -reach; x <= reach; x++)
            {
                for (int y = -reach; y <= reach; y++)
                {
                    float away = new Vector2(x, y).magnitude;
                    TileCoord coord = new(centre.MapId, centre.Grid + new Vector2Int(x, y));
                    if (away < distance || away - distance >= bestError || !IsOpenFloor(query, coord))
                    {
                        continue;
                    }

                    best = coord;
                    bestError = away - distance;
                }
            }

            if (bestError == float.MaxValue)
            {
                throw new InvalidOperationException($"No open floor {distance} tiles from the crystal at {centre.Grid}.");
            }

            Vector3 at = query.TileToWorld(best);
            at.y = own.transform.position.y;
            Vector3 towards = crystal.transform.position - at;
            towards.y = 0f;
            CharacterController controller = own.GetComponent<CharacterController>();
            bool wasEnabled = controller != null && controller.enabled;
            if (controller != null)
            {
                controller.enabled = false;
            }

            own.transform.SetPositionAndRotation(at, Quaternion.LookRotation(towards == Vector3.zero ? Vector3.forward : towards));
            if (controller != null)
            {
                controller.enabled = wasEnabled;
            }

            Result.hostTilesFromCrystal = (best.Grid - centre.Grid).magnitude;
            yield return null;
        }

        private static bool IsOpenFloor(ITileQueryService query, TileCoord coord)
        {
            return query.TryGetOccupancy(coord, out TileOccupancy occupancy) && occupancy.HasPlenum && !occupancy.HasWall
                && !occupancy.IsDoor && !query.TryGetOccupant(coord, TileLayer.FurnitureBase, Direction.North, out ITileOccupant _);
        }

        /// <summary>Like <see cref="PerfWindows.Measure"/>, with <paramref name="everyFrame"/> run each frame of the window.</summary>
        private static IEnumerator MeasureWhile(PerfRecorders recorders, float seconds, Action everyFrame, Action<PerfWindow> done)
        {
            bool finished = false;
            IEnumerator measure = Measure(recorders, seconds, null, window =>
            {
                finished = true;
                done(window);
            });
            while (!finished && measure.MoveNext())
            {
                everyFrame();
                yield return measure.Current;
            }
        }

        /// <summary>
        /// Every frame from the countdown through the blast until the demolition queue has drained: frame and main-thread
        /// time, allocations, the markers, and the pieces still queued. Each frame reads the one before it, as the
        /// Profiler's recorders do; the blast frame is the one the crystal raised <c>Delaminated</c> in.
        /// </summary>
        private static IEnumerator Timeline(PerfRecorders recorders, SupermatterCrystal crystal, Action holdHot, bool capture)
        {
            int blastFrame = -1;
            float blastAt = 0f;
            void OnDelaminated(SupermatterCrystal _)
            {
                blastFrame = Time.frameCount;
                blastAt = Time.realtimeSinceStartup;
                Result.blastYield = SupermatterDelamination.BlastYield(crystal.Model.Gas.HeatPowerGeneration);
            }

            crystal.Delaminated += OnDelaminated;
            List<int> frames = new();
            List<float> frame = new();
            List<float> main = new();
            List<float> allocated = new();
            List<int> pending = new();
            List<float>[] markers = recorders.Markers.Select(_ => new List<float>()).ToArray();
            bool capturing = false;
            float started = Time.realtimeSinceStartup;
            float drainedAt = -1f;
            yield return null;

            // Read after each frame's updates, so it goes with the row the next frame writes for this one.
            int queuedAtEnd = TileRemovalSchedule.Count;
            while (true)
            {
                if (blastFrame < 0)
                {
                    holdHot();
                    if (crystal != null && crystal.Model.Damage <= SupermatterConstants.ExplosionPoint + 5f)
                    {
                        crystal.Model.Damage = SupermatterConstants.ExplosionPoint + 5f;
                    }

                    if (capture && !capturing && crystal != null && crystal.CountdownRemainingSeconds is > 0f and < 2f)
                    {
                        capturing = BeginCapture(OutputPath, "delam.raw");
                    }

                    if (Time.realtimeSinceStartup - started > CountdownTimeoutSeconds)
                    {
                        crystal.Delaminated -= OnDelaminated;
                        throw new InvalidOperationException($"The crystal didn't delaminate within {CountdownTimeoutSeconds} s of passing the explosion point.");
                    }
                }

                HoldCursor();
                yield return null;
                frames.Add(Time.frameCount - 1);
                frame.Add(Time.unscaledDeltaTime * 1000f);
                main.Add(recorders.MainThread.LastValue / 1e6f);
                allocated.Add(recorders.Allocated.LastValue);
                pending.Add(queuedAtEnd);
                queuedAtEnd = TileRemovalSchedule.Count;
                for (int i = 0; i < markers.Length; i++)
                {
                    markers[i].Add(recorders.Markers[i].LastValue / 1e6f);
                }

                if (blastFrame < 0 || Time.frameCount - 1 <= blastFrame)
                {
                    continue;
                }

                if (drainedAt < 0f && TileRemovalSchedule.Count == 0)
                {
                    drainedAt = Time.realtimeSinceStartup;
                }

                float since = Time.realtimeSinceStartup - blastAt;
                bool drainedLongEnough = drainedAt >= 0f && Time.realtimeSinceStartup - drainedAt >= 1f;
                if (drainedLongEnough || since > DrainTimeoutSeconds)
                {
                    break;
                }
            }

            crystal = null;
            if (capturing)
            {
                EndCapture();
            }

            // Keep the frames from a little before the blast; the countdown's are the hot window's again.
            int blastIndex = frames.IndexOf(blastFrame);
            int from = Mathf.Max(0, blastIndex);
            while (from > 0 && frame.Skip(from - 1).Take(blastIndex - from + 1).Sum() < BeforeBlastSeconds * 1000f)
            {
                from--;
            }

            Result.timelineFrames = frames.Count - from;
            Result.blastIndex = blastIndex - from;
            Result.frameMs = frame.Skip(from).ToArray();
            Result.mainThreadMs = main.Skip(from).ToArray();
            Result.allocatedKb = allocated.Skip(from).Select(bytes => bytes / 1024f).ToArray();
            Result.queued = pending.Skip(from).ToArray();
            Result.markers = markers.Select((values, i) => new MarkerSeries { name = MarkerNames[i], ms = values.Skip(from).ToArray() }).ToArray();
            Result.blastFrameMs = blastIndex >= 0 ? frame[blastIndex] : 0f;
            Result.drainSeconds = drainedAt >= 0f ? drainedAt - blastAt : -1f;
            Result.captured = capturing;
        }

        private static void Save() => PerfWindows.Save(OutputPath, Result);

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
            public int spawnedObjects;
            public float hostTilesFromCrystal;
            public PerfWindow quiet;
            public PerfWindow hot;
            public float blastYield;
            public float blastFrameMs;
            public float drainSeconds;
            public bool captured;
            public int timelineFrames;
            public int blastIndex;
            public float[] frameMs;
            public float[] mainThreadMs;
            public float[] allocatedKb;
            public int[] queued;
            public MarkerSeries[] markers;
            public PerfWindow aftermath;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct MarkerSeries
        {
            public string name;
            public float[] ms;
        }
    }
}
