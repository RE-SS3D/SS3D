#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Coimbra;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using Unity.Profiling;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The procedural humanoid's performance and stability run, for the server of a host or of a headless server
    /// (Testing/performance/README.md). <c>perf_bodies</c> crowds the scene with moving test bodies and measures frames
    /// with the procedural body on and off; <c>perf_churn</c> spawns and removes crowds over and over, to find errors and
    /// what is left behind. Both write JSON for Testing/performance/procedural_perf.py after every step, so a run that
    /// dies keeps what it measured.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Test automation, not gameplay; tech-debt P8.1 moves Systems/Testing out of SS3D.Systems (TECH_DEBT 1.12).")]
    internal static class ProceduralPerfAutomation
    {
        private const float WalkRadius = 0.8f;
        private const float WalkSpeed = 1.4f;
        private const float AimInterval = 0.1f;
        private const float SpotSpacing = 1f;
        private const int WallMask = 1 << 0;

        private static readonly Role[] RoleCycle =
        {
            Role.Walk, Role.Carry, Role.Aim, Role.Walk, Role.Idle, Role.Walk, Role.Aim, Role.Carry, Role.Walk, Role.Aim,
            Role.Walk, Role.Carry, Role.Dead, Role.Walk, Role.Aim, Role.Walk, Role.Carry, Role.Idle, Role.Walk, Role.Aim,
        };

        private static readonly string[] CarriedItems = { Items.KitchenKnife, Items.ToolboxBlue, Items.WoodPlank };

        private static readonly Report Result = new();
        private static readonly List<Member> Crowd = new();
        private static readonly List<string> ErrorSamples = new();
        private static string OutputPath;
        private static Vector3 Centre;
        private static bool CentreFound;
        private static int Errors;
        private static float AimDue;

        private enum Role
        {
            Walk,
            Carry,
            Aim,
            Idle,
            Dead,
        }

        public static bool Handles(string opcode) => opcode is "perf_output" or "perf_bodies" or "perf_churn";

        /// <summary>Runs one of the test script's performance opcodes, and signals a measurement done.</summary>
        public static IEnumerator Run(object sender, AutomationInstruction instruction)
        {
            string[] args = instruction.Args;
            switch (instruction.Opcode)
            {
                // Where the other two write their JSON.
                case "perf_output":
                    OutputPath = instruction.ArgsJoined;
                    break;

                // <warmup s> <sample s> <repeats> <bodies>...: frame cost of crowds, procedural body on and off.
                case "perf_bodies":
                    yield return Bodies(Number(args[0]), Number(args[1]), int.Parse(args[2]), Array.ConvertAll(args[3..], int.Parse));
                    TestSignal.Emit(sender, "PerfBodiesDone");
                    break;

                // <cycles> <bodies>: spawns, changes and removes crowds, recording what stays behind.
                case "perf_churn":
                    yield return Churn(int.Parse(args[0]), int.Parse(args[1]));
                    TestSignal.Emit(sender, "PerfChurnDone");
                    break;
            }
        }

        /// <summary>Every object of a type in memory, inactive and unreferenced ones too: what a leak leaves behind.</summary>
        internal static int CountLoaded<T>() where T : UnityEngine.Object => Resources.FindObjectsOfTypeAll<T>().Length;

        private static float Number(string text) => float.Parse(text, System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>
        /// For each count of bodies: a crowd of that many humanoids (players included), then <paramref name="repeats"/>
        /// rounds of measuring it with the procedural body on and off, the order swapping each round.
        /// </summary>
        private static IEnumerator Bodies(float warmupSeconds, float seconds, int repeats, int[] counts)
        {
            Prepare();
            yield return FindCentre();

            using Recorders recorders = new();
            foreach (int count in counts)
            {
                int players = UnityEngine.Object.FindObjectsByType<HumanoidBodyStateMachine>(FindObjectsSortMode.None)
                    .Count(body => !body.TryGetComponent(out CombatDummyBootstrap _));
                yield return Spawn(Mathf.Max(0, count - players));
                yield return Walk(2f);
                for (int repeat = 0; repeat < repeats; repeat++)
                {
                    for (int half = 0; half < 2; half++)
                    {
                        bool procedural = (repeat + half) % 2 == 0;
                        SetProcedural(procedural);
                        yield return Walk(warmupSeconds);
                        yield return Measure(recorders, count, procedural, repeat, seconds);
                        Save();
                    }
                }

                SetProcedural(true);
                yield return Despawn();
            }
        }

        /// <summary>
        /// <paramref name="cycles"/> times: a crowd of <paramref name="count"/> spawns, walks, changes stance and items,
        /// drags a body, falls and is removed, and what stays in memory afterwards is recorded. The odd cycles' crowds
        /// are procedural bodies, which also swap to the Animator and back; the even cycles' are the Animator alone, so
        /// growth can be told apart.
        /// </summary>
        private static IEnumerator Churn(int cycles, int count)
        {
            Prepare();
            yield return FindCentre();

            using Recorders recorders = new();
            ProceduralAnimationSettings settings = ScriptableSettings.GetOrFind<ProceduralAnimationSettings>();
            bool byDefault = settings.OnByDefault;
            BeginErrors();
            yield return Settle(recorders, 0, false);
            for (int cycle = 1; cycle <= cycles; cycle++)
            {
                bool procedural = cycle % 2 == 1;
                // New bodies read it as they start on the server.
                settings.OnByDefault = procedural;
                yield return Spawn(count);
                yield return Walk(1f);

                if (procedural)
                {
                    SetProcedural(false, half: true);
                    yield return Walk(0.4f);
                    SetProcedural(true);
                    yield return Walk(0.4f);
                }
                else
                {
                    yield return Walk(0.8f);
                }

                foreach (Member member in Crowd)
                {
                    if (member.Role == Role.Aim)
                    {
                        member.Body.ServerSetCombat(HumanoidCombatMode.Peaceful, 0f, 0f);
                    }
                    else if (member.Role == Role.Carry)
                    {
                        EmptyHands(member);
                        Give(member, CarriedItems[(cycle + member.Index) % CarriedItems.Length]);
                    }
                }

                yield return Walk(0.6f);
                foreach (Member member in Crowd.Where(m => m.Role == Role.Aim))
                {
                    Aim(member);
                }

                yield return DragOne();

                foreach (Member member in Crowd.Where(m => m.Role == Role.Walk).Take(3).ToList())
                {
                    member.Fallen = true;
                    member.Entity.Kill();
                }

                yield return Walk(1f);
                yield return Despawn();
                yield return Settle(recorders, cycle, procedural);
                Result.churnErrors = Errors;
                Result.churnErrorSamples = ErrorSamples.ToArray();
                Save();
            }

            EndErrors();
            settings.OnByDefault = byDefault;
        }

        private static void Prepare()
        {
            if (!InstanceFinder.IsServerStarted)
            {
                throw new InvalidOperationException("The performance run spawns bodies, so it runs on a host or a server.");
            }

            UnityEngine.Application.runInBackground = true;
            bool client = InstanceFinder.IsClientStarted;
            if (client)
            {
                // Uncapped, so frame times show the work. A headless server keeps its own frame cap.
                QualitySettings.vSyncCount = 0;
                UnityEngine.Application.targetFrameRate = -1;
            }

            Result.role = client ? "host" : "server";
            Result.development = Debug.isDebugBuild;
            Result.editor = UnityEngine.Application.isEditor;
            Result.unity = UnityEngine.Application.unityVersion;
            Result.cpu = $"{SystemInfo.processorType} ({SystemInfo.processorCount} threads)";
            Result.gpu = SystemInfo.graphicsDeviceName;
            Result.screen = client ? $"{Screen.width}x{Screen.height}" : "headless";
        }

        /// <summary>Where the crowd stands: round the host's own body, or on a floor put down for a server with no station.</summary>
        private static IEnumerator FindCentre()
        {
            if (CentreFound)
            {
                yield break;
            }

            if (InstanceFinder.IsClientStarted
                && SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
            {
                Centre = own.transform.position;
            }
            else
            {
                GameObject floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
                floor.name = "Performance floor";
                Centre = new Vector3(500f, 0f, 500f);
                floor.transform.position = Centre + (Vector3.down * 0.5f);
                floor.transform.localScale = new Vector3(60f, 1f, 60f);
                Physics.SyncTransforms();
            }

            CentreFound = true;
            yield return null;
        }

        private static IEnumerator Spawn(int count)
        {
            List<Vector3> spots = FindSpots(count);
            EntitySubSystem entities = SubSystems.Get<EntitySubSystem>();
            for (int i = 0; i < count; i++)
            {
                Entity entity = entities.ServerSpawnCombatDummy(spots[i], Quaternion.identity);
                if (entity.TryGetComponent(out CharacterController controller))
                {
                    controller.enabled = false;
                }

                Crowd.Add(new Member
                {
                    Index = i,
                    Entity = entity,
                    Body = entity.GetComponent<HumanoidBodyStateMachine>(),
                    Role = RoleCycle[i % RoleCycle.Length],
                    Centre = spots[i],
                    Angle = i * 0.7f,
                });
            }

            // The bodies' network objects and containers start over the next frames.
            yield return null;
            yield return null;
            foreach (Member member in Crowd)
            {
                switch (member.Role)
                {
                    case Role.Carry:
                        Give(member, CarriedItems[member.Index % CarriedItems.Length]);
                        break;
                    case Role.Aim:
                        Give(member, Items.M4);
                        Aim(member);
                        break;
                    case Role.Dead:
                        member.Entity.Kill();
                        break;
                }

                bool moving = member.Role is Role.Walk or Role.Carry or Role.Aim;
                member.Body.SetLocomotionVelocity(0f, moving ? 1f : 0f);
            }
        }

        /// <summary>Floor spots round the centre, nearest first, clear of walls; reused when there are too few.</summary>
        private static List<Vector3> FindSpots(int count)
        {
            List<Vector3> spots = new();
            const int reach = 24;
            IEnumerable<Vector2Int> cells = from x in Enumerable.Range(-reach, (reach * 2) + 1)
                from z in Enumerable.Range(-reach, (reach * 2) + 1)
                let cell = new Vector2Int(x, z)
                where cell.sqrMagnitude > 1
                orderby cell.sqrMagnitude
                select cell;
            foreach (Vector2Int cell in cells)
            {
                if (spots.Count >= count)
                {
                    break;
                }

                Vector3 at = Centre + (new Vector3(cell.x, 0f, cell.y) * SpotSpacing);
                if (Physics.Raycast(at + Vector3.up, Vector3.down, out RaycastHit floor, 2f, WallMask, QueryTriggerInteraction.Ignore)
                    && Mathf.Abs(floor.point.y - Centre.y) < 0.4f
                    && !Physics.CheckSphere(floor.point + Vector3.up, 0.25f, WallMask, QueryTriggerInteraction.Ignore))
                {
                    spots.Add(floor.point);
                }
            }

            if (spots.Count == 0)
            {
                spots.Add(Centre);
            }

            for (int i = 0; spots.Count < count; i++)
            {
                spots.Add(spots[i] + new Vector3(0.3f, 0f, 0.3f));
            }

            return spots;
        }

        private static void Give(Member member, string itemId)
        {
            Hands hands = member.Entity.GetComponent<Hands>();
            Hand hand = hands.PlayerHands.First(h => h.Side == HandSide.Right);
            hands.ServerSelectHand(hand);
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(itemId, hand.Container);
        }

        private static void Aim(Member member) =>
            member.Body.ServerSetCombat(HumanoidCombatMode.Ranged, member.Entity.transform.eulerAngles.y, 0f);

        private static void EmptyHands(Member member)
        {
            foreach (Hand hand in member.Entity.GetComponent<Hands>().PlayerHands)
            {
                Item item = hand.ItemInHand;
                if (item != null)
                {
                    // Delete takes it out of the container first; a bare despawn would leave the hand holding nothing real.
                    item.Delete();
                }
            }
        }

        /// <summary>Walks the crowd for <paramref name="seconds"/>.</summary>
        private static IEnumerator Walk(float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (Time.realtimeSinceStartup < end)
            {
                Drive(Time.deltaTime);
                yield return null;
            }
        }

        /// <summary>Moves the walking bodies round their circles; the procedural body reads the movement off the root.</summary>
        private static void Drive(float deltaTime)
        {
            AimDue -= deltaTime;
            bool aim = AimDue <= 0f;
            if (aim)
            {
                // A player's aim reaches the server a few times a second, not every frame.
                AimDue = AimInterval;
            }

            foreach (Member member in Crowd)
            {
                if (member.Fallen || member.Role is Role.Idle or Role.Dead)
                {
                    continue;
                }

                member.Angle += WalkSpeed / WalkRadius * deltaTime;
                Vector3 position = member.Centre + (new Vector3(Mathf.Cos(member.Angle), 0f, Mathf.Sin(member.Angle)) * WalkRadius);
                Vector3 tangent = new(-Mathf.Sin(member.Angle), 0f, Mathf.Cos(member.Angle));
                member.Entity.transform.SetPositionAndRotation(position, Quaternion.LookRotation(tangent));
                if (aim && member.Role == Role.Aim)
                {
                    Aim(member);
                }
            }
        }

        /// <summary>A walking body drags a fallen one for a moment.</summary>
        private static IEnumerator DragOne()
        {
            Member dead = Crowd.FirstOrDefault(m => m.Role == Role.Dead);
            Member dragger = Crowd.FirstOrDefault(m => m.Role == Role.Walk);
            if (dead == null || dragger == null || !dead.Entity.TryGetComponent(out BodyDraggable draggable))
            {
                yield break;
            }

            dragger.Centre = draggable.BodyPosition + new Vector3(0.9f, 0f, 0f);
            dragger.Centre.y = Centre.y;
            dragger.Angle = Mathf.PI;
            Drive(0f);
            Physics.SyncTransforms();
            draggable.ServerSetDrag(true, dragger.Entity.transform);
            yield return Walk(1.5f);
            draggable.ServerSetDrag(false, dragger.Entity.transform);
        }

        private static void SetProcedural(bool on, bool half = false)
        {
            HumanoidBodyStateMachine[] bodies = UnityEngine.Object.FindObjectsByType<HumanoidBodyStateMachine>(FindObjectsSortMode.None);
            for (int i = 0; i < bodies.Length; i++)
            {
                if (!half || i % 2 == 0)
                {
                    bodies[i].ServerSetProceduralBody(on);
                }
            }
        }

        private static IEnumerator Despawn()
        {
            List<Entity> removed = Crowd.Select(member => member.Entity).ToList();
            foreach (Member member in Crowd)
            {
                foreach (AttachedContainer container in member.Entity.GetComponentsInChildren<AttachedContainer>(true))
                {
                    foreach (Item item in container.Items.ToList())
                    {
                        if (item != null && item.IsSpawned)
                        {
                            item.Delete();
                        }
                    }
                }

                InstanceFinder.ServerManager.Despawn(member.Entity.gameObject);
            }

            Crowd.Clear();
            // A large crowd can take more than a moment to go: nothing is counted or spawned until it has.
            float asked = Time.realtimeSinceStartup;
            while (removed.Any(entity => entity != null && entity.gameObject.activeInHierarchy)
                   && Time.realtimeSinceStartup - asked < 20f)
            {
                yield return null;
            }

            Debug.Log($"[perf] {removed.Count} bodies removed in {Time.realtimeSinceStartup - asked:F2} s");
            yield return new WaitForSecondsRealtime(0.5f);
        }

        private static IEnumerator Measure(Recorders recorders, int requested, bool procedural, int repeat, float seconds)
        {
            List<float> frame = new();
            List<float> main = new();
            List<float> scripts = new();
            List<float> allocated = new();
            List<float>[] markers = recorders.Markers.Select(_ => new List<float>()).ToArray();
            int over33 = 0;
            int over50 = 0;

            BeginErrors();
            // The recorders read the frame before: skip the one that began before this window.
            Drive(Time.deltaTime);
            yield return null;
            int collections = GC.CollectionCount(0);
            float start = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - start < seconds)
            {
                Drive(Time.deltaTime);
                yield return null;
                float milliseconds = Time.unscaledDeltaTime * 1000f;
                frame.Add(milliseconds);
                over33 += milliseconds > 33.4f ? 1 : 0;
                over50 += milliseconds > 50f ? 1 : 0;
                main.Add(recorders.MainThread.LastValue / 1e6f);
                allocated.Add(recorders.Allocated.LastValue);
                float total = 0f;
                for (int i = 0; i < markers.Length; i++)
                {
                    float spent = recorders.Markers[i].LastValue / 1e6f;
                    markers[i].Add(spent);
                    total += spent;
                }

                scripts.Add(total);
            }

            float elapsed = Time.realtimeSinceStartup - start;
            EndErrors();
            ProceduralHumanoidAnimator[] animators = UnityEngine.Object.FindObjectsByType<ProceduralHumanoidAnimator>(FindObjectsSortMode.None);
            Result.samples.Add(new Sample
            {
                requested = requested,
                bodies = UnityEngine.Object.FindObjectsByType<HumanoidBodyStateMachine>(FindObjectsSortMode.None).Length,
                procedural = procedural,
                repeat = repeat,
                frames = frame.Count,
                seconds = elapsed,
                frameMs = Stat.Of(frame),
                mainThreadMs = Stat.Of(main),
                scriptsMs = Stat.Of(scripts),
                markers = markers.Select((values, i) => new MarkerStat { name = recorders.MarkerNames[i], ms = Stat.Of(values) }).ToArray(),
                allocatedBytes = Stat.Of(allocated),
                collections = GC.CollectionCount(0) - collections,
                framesOver33 = over33,
                framesOver50 = over50,
                proceduralBodies = animators.Length,
                posedEveryFrame = animators.Count(a => a.UpdateInterval <= 0f),
                withFingers = animators.Count(a => a.Fingers),
                totalMemoryMb = recorders.TotalMemory.LastValue / (1024f * 1024f),
                errors = Errors,
                errorSamples = ErrorSamples.ToArray(),
            });
            Debug.Log($"[perf] {Result.role} bodies={Result.samples[^1].bodies} procedural={procedural} "
                + $"frame p50={Result.samples[^1].frameMs.p50} scripts mean={Result.samples[^1].scriptsMs.mean} errors={Errors}");
        }

        /// <summary>Frees what can be freed, then records what is still there.</summary>
        private static IEnumerator Settle(Recorders recorders, int cycle, bool procedural)
        {
            yield return Resources.UnloadUnusedAssets();
            GC.Collect();
            yield return null;
            yield return null;
            Result.churn.Add(new ChurnPoint
            {
                cycle = cycle,
                procedural = procedural,
                totalMemoryMb = recorders.TotalMemory.LastValue / (1024f * 1024f),
                managedMb = GC.GetTotalMemory(true) / (1024f * 1024f),
                gameObjects = Resources.FindObjectsOfTypeAll<GameObject>().Length,
                items = UnityEngine.Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Length,
                bodies = UnityEngine.Object.FindObjectsByType<HumanoidBodyStateMachine>(FindObjectsSortMode.None).Length,
                proceduralAnimators = Resources.FindObjectsOfTypeAll<ProceduralHumanoidAnimator>().Length,
            });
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

        private static void Save()
        {
            if (!string.IsNullOrEmpty(OutputPath))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(OutputPath) ?? ".");
                File.WriteAllText(OutputPath, JsonUtility.ToJson(Result, true));
            }
        }

        /// <summary>The Profiler counters a sample reads. Custom markers and the allocation counter need a development player.</summary>
        private sealed class Recorders : IDisposable
        {
            public readonly string[] MarkerNames =
            {
                ProceduralProfiling.PoseName, ProceduralProfiling.BridgeName, ProceduralProfiling.HoldPosesName, ProceduralProfiling.OverlaysName,
            };

            public ProfilerRecorder MainThread = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread");
            public ProfilerRecorder Allocated = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame");
            public ProfilerRecorder TotalMemory = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Total Used Memory");
            public readonly ProfilerRecorder[] Markers;

            public Recorders()
            {
                Markers = MarkerNames.Select(name => ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name)).ToArray();
            }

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

        private sealed class Member
        {
            public int Index;
            public Entity Entity;
            public HumanoidBodyStateMachine Body;
            public Role Role;
            public Vector3 Centre;
            public float Angle;
            public bool Fallen;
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
            public List<Sample> samples = new();
            public List<ChurnPoint> churn = new();
            public int churnErrors;
            public string[] churnErrorSamples;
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
            public Stat ms;
        }

        [Serializable]
        private struct Sample
        {
            public int requested;
            public int bodies;
            public bool procedural;
            public int repeat;
            public int frames;
            public float seconds;
            public Stat frameMs;
            public Stat mainThreadMs;
            public Stat scriptsMs;
            public MarkerStat[] markers;
            public Stat allocatedBytes;
            public int collections;
            public int framesOver33;
            public int framesOver50;
            public int proceduralBodies;
            public int posedEveryFrame;
            public int withFingers;
            public float totalMemoryMb;
            public int errors;
            public string[] errorSamples;
        }

        [Serializable]
        private struct ChurnPoint
        {
            public int cycle;
            public bool procedural;
            public float totalMemoryMb;
            public float managedMb;
            public int gameObjects;
            public int items;
            public int bodies;
            public int proceduralAnimators;
        }
    }
}
