using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using FishNet;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Networking;
using SS3D.Systems.Construction;
using SS3D.Systems.Entities;
using SS3D.Systems.Npc;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.PlayerControl;
using SS3D.Systems.Roles;
using SS3D.Systems.Roles.Messages;
using SS3D.Systems.Rounds;
using UnityEngine;
using UnityEngine.TestTools;
using Debug = UnityEngine.Debug;

namespace SS3D.Tests
{
    /// <summary>
    /// Base for tier 2 scenarios (2026-11_testing-philosophy D1–D4). The first scenario of a run boots a Play
    /// Mode host into the test room fixture with a body, and later fixtures reuse that boot; every scenario then gets a fresh body, and whatever
    /// items or entities it spawned are despawned afterwards. Logged errors fail the scenario
    /// (<c>LogAssert</c> stays at its default); declare intended ones with <c>LogAssert.Expect</c>.
    /// A scenario that changes the room sets <see cref="ChangesRoom"/>, and the next scenario reboots it.
    /// Every load checks the rooms hold standard station air (<see cref="ScenarioAtmos"/>); a scenario that
    /// changes the air without declaring it fails, and breathing CO₂ past a threshold triggers a reload.
    /// </summary>
    public abstract class ScenarioFixture : PlayModeTest
    {
        /// <summary>Checked-in station template the scenarios run in, relative to the project root.</summary>
        public const string RoomFixturePath = "Testing/fixtures/stations/testroom.json";

        /// <summary>
        /// A frozen copy of classic-ministation (2026-12-23), for scenarios that need a whole station's pipes, power and
        /// rooms at known tiles. Edits to the shipped map don't reach it.
        /// </summary>
        public const string StationTestFixturePath = "Testing/fixtures/stations/stationtest.json";

        /// <summary>Name the room is copied under for the run; deleted again afterwards.</summary>
        public const string RoomStation = "scenario-testroom";

        private static bool RoomReady;
        /// <summary>The mode the running round was booted in; a fixture that needs another one reboots.</summary>
        private static string BootedMode;
        /// <summary>The job the host asked for in the running round; a fixture that asks for another one reboots.</summary>
        private static string BootedJob;
        /// <summary>The station the running round was booted on; a fixture that needs another one reboots.</summary>
        private static string BootedStation;
        private bool _setUpDone;
        private readonly HashSet<int> _objectsBeforeScenario = new();
        private readonly Stopwatch _scenarioClock = new();
        private readonly ScenarioInputDevices _inputDevices = new();

        /// <summary>The host's current body, fresh for each scenario.</summary>
        protected Entity Body { get; private set; }

        protected Player Host => SubSystems.Get<PlayerSubSystem>().GetPlayer(ServerHelpers.LocalCkey);

        /// <summary>The host's entity right now: <see cref="Body"/>, its ghost after a death, or a respawned body.</summary>
        protected Entity HostEntity => SubSystems.Get<EntitySubSystem>().GetSpawnedEntity(Host);

        /// <summary>Set in a scenario that leaves the room changed (atmos, doors); the next scenario reboots it.</summary>
        protected bool ChangesRoom { get; set; }

        /// <summary>Runs host console commands and returns their answers.</summary>
        protected ScenarioConsole Console { get; } = new();

        protected override bool UseMockUpInputs() => false;

        /// <summary>The round's mode. A fixture that changes it reboots the room on its first scenario.</summary>
        protected virtual string Mode => "Extended";

        /// <summary>Checked-in station template to run in, relative to the project root.</summary>
        protected virtual string StationFixture => RoomFixturePath;

        /// <summary>False skips the checks that the room still holds station air, which only fit the test room.</summary>
        protected virtual bool ChecksRoomAir => true;

        /// <summary>
        /// False keeps the body the round start spawned (role, marker, loadout) instead of a fresh empty-handed
        /// one per scenario; for fixtures whose subject is the round-start spawn.
        /// </summary>
        protected virtual bool FreshBodyPerScenario => true;

        /// <summary>The job the host asks for before the round starts, or null for whichever is drawn. A fixture that asks for another one reboots the room.</summary>
        protected virtual string Job => null;

        /// <summary>Server: runs after the round settings are applied and before the round starts (e.g. opt-ins).</summary>
        protected virtual void BeforeRoundStart()
        {
        }

        [UnitySetUp]
        public IEnumerator ScenarioSetUp()
        {
            ChangesRoom = false;
            Body = null;
            _setUpDone = false;
            _inputDevices.Take();
            // Opening the Map Editor makes the builder invincible for the rest of the session; a scenario that
            // follows one must still take damage, and the next opening must protect its builder again.
            EntityInvincibility.ResetAll();
            if (!RoomReady || !RoundRunning() || BootedMode != Mode || BootedStation != StationFixture
                || (Job != null && BootedJob != Job)
                || !ServerHelpers.IsOnline(ServerHelpers.LocalCkey))
            {
                Stopwatch boot = Stopwatch.StartNew();
                yield return BootIntoRoom();
                Debug.Log($"[Scenario] booted into {RoomStation} in {boot.Elapsed.TotalSeconds:F1}s");
                if (ChecksRoomAir)
                    ScenarioAtmos.AssertStationAir("after loading the room");
                RoomReady = true;
            }

            Stopwatch setUp = Stopwatch.StartNew();
            if (FreshBodyPerScenario)
                yield return GiveFreshBody();
            else
                yield return KeepRoundBody();
            Debug.Log($"[Scenario] fresh body in {setUp.Elapsed.TotalSeconds:F1}s");
            SnapshotSpawnedObjects();
            _setUpDone = true;
            _scenarioClock.Restart();
        }

        [UnityTearDown]
        public IEnumerator ScenarioTearDown()
        {
            // First, before any early exit: a scenario whose own set-up failed left its fake mouse in charge.
            _inputDevices.Restore();
            if (!_setUpDone)
            {
                RoomReady = false; // set-up failed part-way; boot again next time
                yield break;
            }

            if (InstanceFinder.ServerManager == null || !InstanceFinder.ServerManager.Started)
            {
                RoomReady = false; // the scenario ended the session (e.g. left to the main menu); boot again next time
                yield break;
            }

            Debug.Log($"[Scenario] {TestContext.CurrentContext.Test.Name} took {_scenarioClock.Elapsed.TotalSeconds:F1}s");
            DespawnScenarioObjects();
            if (ChecksRoomAir && !ChangesRoom)
            {
                // Should the check fail, the next scenario boots a fresh room instead of failing on this one's air.
                RoomReady = false;
                Debug.Log($"[Scenario] air after it: {ScenarioAtmos.Read()}");
                if (ScenarioAtmos.CheckUnchanged(TestContext.CurrentContext.Test.Name))
                {
                    Debug.Log($"[Scenario] breathing or warm blood changed the air a little; reloading the room: {ScenarioAtmos.Read()}");
                    ChangesRoom = true;
                }

                RoomReady = true;
            }

            if (ChangesRoom)
            {
                yield return ServerHelpers.StopRound();
                RoomReady = false;
            }

            yield return null;
        }

        /// <summary>
        /// Leaves the host and round running, so the next scenario fixture in the run reuses the boot.
        /// The loaded round no longer needs the copied template; a reload copies it again.
        /// </summary>
        [OneTimeTearDown]
        public void ScenarioOneTimeTearDown() => DeleteRoomStation();

        /// <summary>
        /// Mid-scenario: stops the round, loads the room again in a new round and hands out a fresh body,
        /// as the next scenario would after <see cref="ChangesRoom"/>. Fails unless the air is back to station air.
        /// </summary>
        protected IEnumerator ReloadRoom()
        {
            DespawnScenarioObjects();
            yield return ServerHelpers.StopRound();
            yield return BootIntoRoom();
            ScenarioAtmos.AssertStationAir("after reloading the room");
            if (FreshBodyPerScenario)
                yield return GiveFreshBody();
            else
                yield return KeepRoundBody();
            SnapshotSpawnedObjects();
        }

        private static bool RoundRunning() =>
            SubSystems.TryGet(out RoundSubSystem rounds) && rounds.CurrentRoundState == RoundState.Ongoing;

        private IEnumerator BootIntoRoom()
        {
            // A session whose host lost its own client (kicked, or dropped) can't run a scenario: boot a new one rather than
            // fail every scenario after it.
            if (!SubSystems.TryGet(out RoundSubSystem _) || InstanceFinder.NetworkManager == null
                || !InstanceFinder.ServerManager.Started || !ServerHelpers.IsOnline(ServerHelpers.LocalCkey))
            {
                yield return LoadAndSetInLobby(NetworkType.Host);
            }
            else
            {
                // The session may come from a fixture that booted without the short end beat; a full beat
                // outlasts every StopRound in the scenarios that follow.
                ServerHelpers.UseTestEndBeat();
                if (ServerHelpers.CurrentRoundState != RoundState.Stopped)
                    yield return ServerHelpers.StopRound();
            }

            CopyRoomStation(StationFixture);
            RoundSubSystem rounds = SubSystems.Get<RoundSubSystem>();
            ServerSettingsService service = SubSystems.Get<ServerSettingsService>();
            ServerSettings settings = service.Current;
            settings.Map = RoomStation;
            settings.Mode = Mode;
            settings.RoundLengthMinutes = 120;
            settings.AutoStart = false;
            settings.AllowLateJoin = true;
            // No station event may break into a scenario; those that want one start it themselves.
            settings.EventDirector = EventDirectorSettings.Default;
            settings.EventDirector.Mode = DirectorMode.Shadow;
            service.ApplyServerSettingsForTesting(settings);

            BeforeRoundStart();
            // The lobby scene loads before the host's login reaches the server; on a busy runner by more than a second.
            yield return WaitFor(() => ServerHelpers.IsOnline(ServerHelpers.LocalCkey), "the host's player is online", 30f);
            if (Job != null)
            {
                InstanceFinder.ClientManager.Broadcast(new JobPreferencesMessage { Jobs = new[] { Job }, Priorities = new[] { (byte)JobPriority.High } });
                yield return WaitFor(() => SubSystems.Get<RoleSubSystem>().PriorityOf(ServerHelpers.LocalCkey, Job) == JobPriority.High,
                    $"the host asks to be the {Job}");
            }

            ServerHelpers.SetPlayerReadiness(ServerHelpers.LocalCkey, true);
            BootedMode = Mode;
            BootedJob = Job;
            BootedStation = StationFixture;
            ServerHelpers.ChangeRoundState(true);
            yield return ServerHelpers.WaitForRoundState(RoundState.WarmingUp, 60f);
            rounds.CmdRoundAdminAction(RoundAdminAction.ForceStart);
            yield return ServerHelpers.EmbarkPlayer(ServerHelpers.LocalCkey, 20f);
        }

        /// <summary>Waits until <paramref name="condition"/> holds; fails after <paramref name="timeout"/> seconds.</summary>
        protected static IEnumerator WaitFor(System.Func<bool> condition, string what, float timeout = 5f) =>
            TestHelpers.WaitFor(condition, what, timeout);

        /// <summary>Waits <paramref name="seconds"/> of game time, for checks that something does not happen.</summary>
        protected static IEnumerator Hold(float seconds) => TestHelpers.Hold(seconds);

        /// <summary>
        /// Puts the body into critical state at once with one toxin-loaded health tick. No console command
        /// does this; scenarios that guard the atmos → health path use real gas instead.
        /// </summary>
        protected static void MakeCritical(Entity body)
        {
            HumanHealthController health = body.GetComponent<HumanHealthController>();
            health.TickHealth(toxinIntake: HealthConstants.CriticalToxinConcentration + 5f);
            Assert.AreEqual(HealthState.Critical, health.Snapshot.State, "A toxin overdose makes the body critical");
        }

        /// <summary>Fully heals the host's body through the <c>heal</c> console command.</summary>
        protected IEnumerator HealFully() =>
            Console.Expect($"heal {ServerHelpers.LocalCkey}", "Player fully healed");

        /// <summary>Deletes whatever the body holds; the job loadout fills a hand (Security's Taser, the Assistant's toolbox).</summary>
        protected static void EmptyHands(Entity body)
        {
            foreach (Hand hand in body.GetComponentInParent<HumanInventory>().Hands.PlayerHands)
                hand.ItemInHand?.Delete();
        }

        /// <summary>Lights a welder, as its holder's Use would; does nothing to any other item.</summary>
        protected static void LightIfWelder(Item item)
        {
            if (item.TryGetComponent(out WeldingTool welder) && !welder.IsSwitchedOn)
            {
                welder.Toggle();
            }
        }

        /// <summary>Moves a body to <paramref name="position"/> past its CharacterController, as an admin teleport would.</summary>
        protected static void Teleport(Entity body, Vector3 position)
        {
            CharacterController controller = body.GetComponent<CharacterController>();
            if (controller != null)
                controller.enabled = false;
            body.transform.position = position;
            if (controller != null)
                controller.enabled = true;
        }

        private IEnumerator GiveFreshBody()
        {
            // On a host, server-side lookups see a body at once, but the host's client spawns it a few
            // ticks later. Despawning it before then leaves the client processing a spawn (with nested
            // objects) for an object that is already gone, which FishNet logs as errors.
            Entity current = SubSystems.Get<EntitySubSystem>().GetSpawnedEntity(Host);
            Assert.IsNotNull(current, "The host has a body to replace");
            yield return WaitForClientSpawn(current, "The host's client spawned its current body");

            Mind mind = SubSystems.Get<EntitySubSystem>().DespawnBodyForTesting(Host);
            Entity body = SubSystems.Get<EntitySubSystem>().SpawnBodyForTesting(Host, mind);
            Assert.IsNotNull(body, "The host got a fresh body");
            yield return WaitForClientSpawn(body, "The host's client spawned the fresh body");

            EmptyHands(body);
            yield return null;

            Body = body;
        }

        private IEnumerator KeepRoundBody()
        {
            Entity current = HostEntity;
            Assert.IsNotNull(current, "The round start gave the host a body");
            yield return WaitForClientSpawn(current, "The host's client spawned its round-start body");
            Body = current;
        }

        private static IEnumerator WaitForClientSpawn(Entity entity, string what)
        {
            float start = Time.time;
            while (!entity.NetworkObject.IsClientInitialized)
            {
                Assert.Less(Time.time - start, 10f, what);
                yield return null;
            }
        }

        private void SnapshotSpawnedObjects()
        {
            _objectsBeforeScenario.Clear();
            foreach (int id in InstanceFinder.ServerManager.Objects.Spawned.Keys)
                _objectsBeforeScenario.Add(id);
        }

        /// <summary>
        /// Despawns items, entities and NPCs that appeared during the scenario (D3). The host's current entity (body,
        /// ghost or respawned body) stays for the next swap; a corpse the scenario left behind goes.
        /// </summary>
        private void DespawnScenarioObjects()
        {
            Entity current = HostEntity;
            List<NetworkObject> spawned = InstanceFinder.ServerManager.Objects.Spawned
                .Where(pair => !_objectsBeforeScenario.Contains(pair.Key)).Select(pair => pair.Value).ToList();
            foreach (NetworkObject networkObject in spawned)
            {
                if (networkObject == null || !networkObject.IsSpawned)
                    continue;
                // A respawned body's loadout counts as spawned by the scenario too; some of it sits outside any container.
                // Through ItemLifecycle like the game, so its dev-build check for raw despawns stays quiet.
                if (networkObject.TryGetComponent(out Item item))
                    item.Delete();
                else if (networkObject.TryGetComponent(out Entity entity) && entity != Body && entity != current)
                    InstanceFinder.ServerManager.Despawn(networkObject);
                // A creature left alive would hunt the next scenario's body (npcs.md). With the host in it, they get a ghost.
                else if (networkObject.TryGetComponent(out NpcActor npc))
                    NpcSubSystem.ServerDespawn(npc);
                // Of someone the scenario dusted.
                else if (networkObject.TryGetComponent(out HumanSkeleton _))
                    InstanceFinder.ServerManager.Despawn(networkObject);
            }

            if (Body != null && Body != current && Body.IsSpawned)
                InstanceFinder.ServerManager.Despawn(Body.NetworkObject);
        }

        private static string RoomStationFile() =>
            Paths.GetPath(GamePaths.Data, true) + PersistencePaths.StationTemplates + "/" + RoomStation + ".json";

        private static void CopyRoomStation(string fixture)
        {
            string source = Path.GetFullPath(fixture);
            Assert.IsTrue(File.Exists(source), $"Station fixture exists at {fixture}");
            string target = RoomStationFile();
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(source, target, overwrite: true);
        }

        private static void DeleteRoomStation()
        {
            string target = RoomStationFile();
            if (File.Exists(target))
                File.Delete(target);
        }
    }
}
