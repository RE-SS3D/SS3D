using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Interactions;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using SS3D.Systems.Tile.SpawnPoints;
using SS3D.UI.MainHud;
using SS3D.UI.MainHud.Components;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: a spawned space carp notices, chases through an open airlock and bites a body; a shut airlock keeps it out;
    // knife and pistol hits kill it and the corpse blocks nothing; a shot hits the carp in the way, not the person behind; a taser stuns it and it resumes; spawnnpc/clearnpcs
    // (npcs.md) · Not cheaper because: the brain, the live tile map's doors, the mover's physics,
    // the server tick loop and the bite through ServerApplyLivingHit only meet on a running server with spawned objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class CarpScenarios : ScenarioFixture
    {
        /// <summary>A failed wait inside a test skips the test's own finally, and a pause left on would fail the next one.</summary>
        [TearDown]
        public void LiftPause()
        {
            if (SubSystems.TryGet(out MapEditorSubSystem editor))
            {
                editor.SimulationPause.ResumeAll();
            }
        }

        [UnityTest]
        public IEnumerator Carp_ChasesThroughTheOpenAirlock_AndBitesADummy()
        {
            AirLockOpener door = TheDoor();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsTrue(door.ServerDebugHoldOpen(), "The door opens");
            ChangesRoom = true;

            Vector3 doorway = door.transform.position;
            float east = Mathf.Sign(ScenarioAtmos.SideRoom.center.x - doorway.x);
            Entity dummy = SpawnDummy(new Vector3(doorway.x - (east * 2f), Body.transform.position.y, doorway.z));
            yield return Undress(dummy);
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            HumanHealthController health = dummy.GetComponentInChildren<HumanHealthController>();

            NpcActor carp = SpawnCarp(new Vector3(doorway.x + (east * 2f), 0f, doorway.z));
            bool lunged = false;
            carp.BiteStarted += () => lunged = true;
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp sees someone through the doorway", 3f);
            yield return WaitFor(() => lunged, "the carp reaches the dummy", 10f);
            yield return WaitFor(() => Plays(carp, "Attack"), "its model lunges", 0.3f);
            yield return WaitFor(() => health.Snapshot.WorstZoneBrute > 0f, "the carp flies through the door and bites", 10f);
            Assert.Less((carp.transform.position.x - doorway.x) * east, 0.5f, "It came through the doorway to bite");
        }

        [UnityTest]
        public IEnumerator ClosedAirlock_KeepsTheCarpOut()
        {
            AirLockOpener door = TheDoor();
            Assert.IsFalse(door.IsOpen, "The test room's airlock starts shut");
            Vector3 doorway = door.transform.position;
            float east = Mathf.Sign(ScenarioAtmos.SideRoom.center.x - doorway.x);
            // Far enough from the door that it doesn't open for the host.
            Teleport(Body, new Vector3(doorway.x - (east * 4f), Body.transform.position.y, doorway.z));

            NpcActor carp = SpawnCarp(new Vector3(doorway.x + (east * 2f), 0f, doorway.z));
            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                Assert.Greater((carp.transform.position.x - doorway.x) * east, 0.4f, "The carp never gets past the shut door");
                yield return null;
            }

            Assert.AreNotEqual(NpcBrainState.Chase, carp.BrainState, "It can't see through the door, so it isn't hunting");
        }

        [UnityTest]
        public IEnumerator KnifeAndPistol_KillTheCarp_AndTheCorpseBlocksNothing()
        {
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            NpcActor carp = SpawnCarp(new Vector3(0f, 0f, ScenarioAtmos.MainRoom.yMin + 1f));
            yield return Hold(0.5f);
            Vector3 from = carp.transform.position + (Vector3.forward * 1f);

            // A ray from in front of the carp toward it reaches the carp, not the floor or anyone behind.
            Assert.IsTrue(ZoneTargetResolver.TryResolveLivingTarget(new Ray(from, carp.transform.position - from), null, 3f,
                out LivingTarget target), "A swing or shot along the ray finds the carp");
            Assert.AreSame(carp.Health, target.Creature);

            for (int i = 0; i < 3; i++)
            {
                Assert.IsTrue(MeleeHitInteraction.ServerApplyCreatureHit(MeleeWeaponProfile.KitchenKnife, carp.Health, from));
            }

            yield return WaitFor(() => Plays(carp, "Hit"), "its model flinches", 0.3f);
            Assert.IsFalse(carp.IsDead, "Three stabs (36) leave a 40 HP carp alive");
            Assert.AreEqual(NpcHealthBand.BadlyHurt, carp.Health.Band);
            Assert.IsTrue(RangedHitEffects.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, carp.Health, from));
            Assert.IsTrue(carp.IsDead, "A pistol round finishes it");
            Assert.IsFalse(RangedHitEffects.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, carp.Health, from),
                "A corpse takes nothing");

            Assert.IsTrue(carp.GetComponentsInChildren<Collider>().All(c => c.gameObject.layer == LayerMask.NameToLayer("Ignore Raycast")),
                "The corpse blocks no one, no shot and no sight");
            Assert.IsFalse(ZoneTargetResolver.TryResolveLivingTarget(new Ray(from, carp.transform.position - from), null, 3f, out _),
                "A shot goes past a corpse");
            yield return WaitFor(() => Plays(carp, "Death"), "its model rolls belly-up", 0.3f);
            yield return WaitFor(() => carp.transform.position.y < 0.4f, "the corpse sinks to the floor", 3f);
        }

        [UnityTest]
        public IEnumerator ABlast_BurstsACarp_AliveOrDead()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(ScenarioAtmos.SideRoom.center.x, Body.transform.position.y, ScenarioAtmos.SideRoom.center.y));
            StructuralDamageSubSystem blasts = SubSystems.Get<StructuralDamageSubSystem>();
            Vector3 at = new(0f, 0f, 0f);

            NpcActor carp = SpawnCarp(at);
            yield return Hold(0.3f);
            blasts.ResolveBlast(TileCoord.At(carp.transform.position, TileMapRegistry.StationId), 20f, 20f);
            Assert.IsFalse(carp.IsDead, "Force 20 leaves a 40 HP carp alive");
            blasts.ResolveBlast(TileCoord.At(carp.transform.position, TileMapRegistry.StationId), 120f, 120f);
            yield return WaitFor(() => carp == null, "a strong blast bursts it", 2f);

            NpcActor corpse = SpawnCarp(at);
            yield return Hold(0.3f);
            corpse.Health.ServerApplyHit(new CreatureHit(1000f, 0f, 0f, 0f, at));
            Assert.IsTrue(corpse.IsDead);
            blasts.ResolveBlast(TileCoord.At(corpse.transform.position, TileMapRegistry.StationId), 120f, 120f);
            yield return WaitFor(() => corpse == null, "and a corpse too", 2f);
        }

        [UnityTest]
        public IEnumerator Napalm_AndABurningRoom_BurnACarp()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(ScenarioAtmos.SideRoom.center.x, Body.transform.position.y, ScenarioAtmos.SideRoom.center.y));
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            NpcActor carp = SpawnCarp(Vector3.zero);
            carp.enabled = false; // It stays put; its health and the napalm tick on the server's own clocks.
            yield return Hold(0.3f);
            float before = carp.Health.ServerHealth;
            try
            {
                Assert.IsTrue(Physics.Raycast(carp.transform.position + (Vector3.down * 0.5f), Vector3.down, out RaycastHit floor, 2f,
                    LayerMask.GetMask("Default", "Walls"), QueryTriggerInteraction.Ignore));
                napalm.Deposit(floor);
                yield return WaitFor(() => carp.Health.ServerHealth < before, "a burning pool sets a carp over it alight", 3f);
                yield return WaitFor(() => carp.IsDead, "and the napalm burns it to death", 12f);
            }
            finally
            {
                napalm.ClearFuel();
            }

            NpcActor second = SpawnCarp(new Vector3(-1f, 0f, 1f));
            yield return Hold(0.3f);
            before = second.Health.ServerHealth;
            for (float t = 0f; t < 10f && second.Health.ServerHealth >= before; t += Time.deltaTime)
            {
                TileCoord tile = TileCoord.At(second.transform.position, TileMapRegistry.StationId);
                AtmosSubSystem atmos = SubSystems.Get<AtmosSubSystem>();
                if (!atmos.TryGetCellDebugInfo(tile, out AtmosCellDebugInfo info) || info.BurnIntensity <= 0f)
                {
                    atmos.DebugAddGas(tile, AtmosConstants.Plasma, 5f);
                    Sparks.ServerEmit(tile.Grid.x * Vector3.right + (tile.Grid.y * Vector3.forward) + Vector3.up, null);
                }

                yield return null;
            }

            Assert.Less(second.Health.ServerHealth, before, "A gas fire burns a carp");
        }

        /// <summary>
        /// A shot through the real hitscan resolver (<see cref="RangedHitscanResolver"/>, the path a fired gun takes) hits
        /// the dummy it is aimed at, and a carp put on the line takes it instead (npcs.md §6).
        /// </summary>
        [UnityTest]
        public IEnumerator AShot_HitsTheDummy_OrACarpInTheWay()
        {
            SystemsViewSimulationControl pause = SubSystems.Get<MapEditorSubSystem>().SimulationPause;
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            float lineZ = ScenarioAtmos.MainRoom.yMin + 2f;
            Entity dummy = SpawnDummy(new Vector3(ScenarioAtmos.MainRoom.xMax - 1, Body.transform.position.y, lineZ));
            HumanHealthController dummyHealth = dummy.GetComponentInChildren<HumanHealthController>();
            NpcActor carp = SpawnCarp(new Vector3(ScenarioAtmos.MainRoom.xMax - 1, 0f, ScenarioAtmos.MainRoom.yMax - 1));
            yield return Hold(0.3f);
            try
            {
                Assert.AreEqual(SystemsViewSimulationResult.Paused, pause.Apply(0, true, SystemsViewSimulationAction.Pause));
                yield return Hold(0.2f);

                // The line runs at the carp's height, so it can be put on it; the dummy stands tall enough to be hit there.
                Vector3 carpOffset = carp.GetComponentInChildren<Collider>().bounds.center - carp.transform.position;
                Vector3 from = new(ScenarioAtmos.MainRoom.xMin, carp.transform.position.y + carpOffset.y, lineZ);
                Ray aim = new(from, Vector3.right);

                Assert.IsTrue(Shoot(aim, out HumanHealthController hitPerson, out ICreatureHealth hitCreature), "The shot lands");
                Assert.AreSame(dummyHealth, hitPerson, "With nothing in the way, the dummy takes it");
                Assert.IsNull(hitCreature);

                carp.transform.position = new Vector3((from.x + dummy.transform.position.x) / 2f, from.y, lineZ) - carpOffset;
                yield return new WaitForFixedUpdate();
                Assert.IsTrue(Shoot(aim, out hitPerson, out hitCreature), "The shot lands");
                Assert.AreSame(carp.Health, hitCreature, "The carp in between takes it");
                Assert.IsNull(hitPerson, "and the dummy behind it doesn't");
            }
            finally
            {
                pause.ResumeAll();
            }
        }

        [UnityTest]
        public IEnumerator Taser_StunsTheCarp_ThenItChasesAgain()
        {
            Vector3 spot = new(0f, 0f, ScenarioAtmos.MainRoom.yMin + 1f);
            Teleport(Body, new Vector3(0f, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            NpcActor carp = SpawnCarp(spot);
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp goes for the host", 3f);

            Assert.IsTrue(RangedHitEffects.ServerApplyCreatureHit(RangedWeaponProfile.Taser, carp.Health, Body.transform.position));
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Stunned, "the taser stuns it", 1f);
            Assert.IsFalse(carp.IsDead, "A taser doesn't kill");
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "it resumes the chase",
                RangedWeaponProfile.TaserKnockdownSeconds + 1f);
        }

        [UnityTest]
        public IEnumerator SpawnNpcAndClearNpcs_Commands()
        {
            Assert.AreEqual(0, NpcSubSystem.CountLiving(), "No carp left over from another scenario");
            yield return Console.Expect("spawnnpc carp 2", "spawned 2 Space Carp");
            Assert.AreEqual(2, NpcSubSystem.CountLiving());
            yield return Console.Expect("spawnnpc nothing", "no NPC called");
            yield return Console.Expect("clearnpcs", "removed 2 NPCs");
            yield return WaitFor(() => NpcSubSystem.CountLiving() == 0, "every carp is gone");
        }

        [UnityTest]
        public IEnumerator CirclingAVictim_TheCarpTurnsSmoothly_AndStaysOutOfTheWalls()
        {
            Rect room = new(ScenarioAtmos.MainRoom.xMin, ScenarioAtmos.MainRoom.yMin, ScenarioAtmos.MainRoom.width, ScenarioAtmos.MainRoom.height);
            Vector3 middle = new(room.center.x, Body.transform.position.y, room.center.y);
            Teleport(Body, middle + (Vector3.forward * 1.5f));
            NpcActor carp = SpawnCarp(middle);
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp goes for the host", 3f);
            DrawnTurn drawn = carp.GetComponentInChildren<Animator>().gameObject.AddComponent<DrawnTurn>();
            NpcNavigator navigator = SubSystems.Get<NpcSubSystem>().Navigator;

            for (float t = 0f; t < 6f; t += Time.deltaTime)
            {
                float angle = t * 1.2f;
                Teleport(Body, middle + (new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle)) * 1.5f));
                yield return null;
                Assert.IsTrue(navigator.IsPassableNow(carp.Profile.NavMode, navigator.ToCell(carp.transform.position)), "It's never in a wall");
            }

            Assert.Greater(drawn.Turned, 180f, "It follows its victim round");
            Assert.Less(drawn.FastestTurn, 400f, $"It never snaps round ({drawn.Fastest})");
        }

        /// <summary>At 8 frames a second several ticks pass between two physics steps, as on a server that falls behind.</summary>
        [UnityTest]
        public IEnumerator ThreeCarp_GoForOnePerson_WithoutPilingUp([Values(-1, 8)] int framesPerSecond)
        {
            int before = UnityEngine.Application.targetFrameRate;
            int vSync = QualitySettings.vSyncCount;
            QualitySettings.vSyncCount = 0;
            UnityEngine.Application.targetFrameRate = framesPerSecond;
            try
            {
                Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
                Entity dummy = SpawnDummy(new Vector3(0f, Body.transform.position.y, 0f));
                NpcActor[] carp = new NpcActor[3];
                int[] bites = new int[3];
                for (int i = 0; i < carp.Length; i++)
                {
                    int mine = i;
                    carp[i] = SpawnCarp(new Vector3(0f, 0f, ScenarioAtmos.MainRoom.yMin));
                    carp[i].BiteStarted += () => bites[mine]++;
                }

                yield return Hold(2f);
                float closest = float.PositiveInfinity;
                for (float t = 0f; t < 4f; t += Time.deltaTime)
                {
                    for (int i = 0; i < carp.Length; i++)
                    {
                        for (int j = i + 1; j < carp.Length; j++)
                        {
                            closest = Mathf.Min(closest, Vector3.Distance(carp[i].transform.position, carp[j].transform.position));
                        }
                    }

                    yield return null;
                }

                Assert.Greater(closest, 0.8f, "Spawned on one spot, they spread out and stay apart");
                Assert.GreaterOrEqual(bites.Count(b => b > 0), 2, $"They go round each other to bite ({string.Join(", ", bites)})");
            }
            finally
            {
                UnityEngine.Application.targetFrameRate = before;
                QualitySettings.vSyncCount = vSync;
            }
        }

        [UnityTest]
        public IEnumerator ALivingCarp_IsSolid_AndADeadOneIsnt()
        {
            SystemsViewSimulationControl pause = SubSystems.Get<MapEditorSubSystem>().SimulationPause;
            Vector3 middle = new(0f, Body.transform.position.y, 0f);
            Teleport(Body, middle);
            NpcActor carp = SpawnCarp(middle + (Vector3.right * 2f));
            try
            {
                pause.Apply(0, true, SystemsViewSimulationAction.Pause); // It holds still and doesn't bite.
                yield return Hold(0.3f);
                Teleport(Body, new Vector3(carp.transform.position.x - 0.3f, middle.y, carp.transform.position.z));
                yield return WaitFor(() => Planar(Body, carp) > 0.55f, "a body inside a living carp is pushed out", 2f);

                carp.Health.ServerApplyHit(new CreatureHit(carp.Profile.MaxHealth, 0f, 0f, 0f, middle));
                pause.ResumeAll();
                yield return WaitFor(() => carp.transform.position.y < 0.4f, "it sinks to the floor", 3f);
                Teleport(Body, new Vector3(carp.transform.position.x - 0.9f, middle.y, carp.transform.position.z));
                yield return Hold(0.2f);
                Body.GetComponent<CharacterController>().Move(Vector3.right * 1.2f);
                Assert.Greater(Body.transform.position.x, carp.transform.position.x + 0.2f, "A body walks over a dead one");
            }
            finally
            {
                pause.ResumeAll();
            }
        }

        [UnityTest]
        public IEnumerator ADeadCarp_CanBeDragged_ALivingOneCant()
        {
            SystemsViewSimulationControl pause = SubSystems.Get<MapEditorSubSystem>().SimulationPause;
            InteractionController hands = Body.GetComponent<InteractionController>();
            NpcActor carp = SpawnCarp(new Vector3(1f, 0f, 0f));
            Draggable drag = carp.GetComponent<Draggable>();
            try
            {
                pause.Apply(0, true, SystemsViewSimulationAction.Pause);
                Teleport(Body, new Vector3(0f, Body.transform.position.y, 0f));
                Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
                yield return Hold(0.3f);
                Assert.IsNotNull(hands.RunInteractionForTesting(carp.gameObject, carp.transform.position, "DragInteraction", IntentType.Help),
                    "A living carp can't be dragged");
            }
            finally
            {
                pause.ResumeAll();
            }

            carp.Health.ServerApplyHit(new CreatureHit(carp.Profile.MaxHealth, 0f, 0f, 0f, Vector3.zero));
            yield return WaitFor(() => carp.transform.position.y < 0.4f, "it sinks to the floor", 3f);
            Body.transform.rotation = Quaternion.LookRotation(Vector3.right, Vector3.up);
            Assert.IsNull(hands.RunInteractionForTesting(carp.gameObject, carp.transform.position, "DragInteraction", IntentType.Help),
                "A dead carp can be");
            yield return WaitFor(() => drag.Dragged, "the drag starts");

            Vector3 start = carp.transform.position;
            Vector3 from = Body.transform.position;
            for (float walked = 0f; walked < 1.6f; walked += 1.4f * Time.deltaTime)
            {
                Teleport(Body, from + (Vector3.left * walked));
                yield return null;
            }

            yield return Hold(0.5f);
            Assert.IsTrue(drag.Dragged, "Still held");
            Assert.Less(carp.transform.position.x, start.x - 0.8f, "The corpse follows on the rope");
            Body.GetComponent<HumanoidLivingController>().CmdReleaseDrag();
            yield return WaitFor(() => !drag.Dragged, "letting go leaves it there");
        }

        private static float Planar(Entity body, NpcActor carp)
        {
            Vector3 between = body.transform.position - carp.transform.position;
            return new Vector2(between.x, between.z).magnitude;
        }

        [UnityTest]
        public IEnumerator ABite_ShowsTheBittenChip_ForAMoment()
        {
            VisualElement chip = SubSystems.Get<MainHudSubSystem>().GetComponent<UIDocument>().rootVisualElement.Q(BittenChip.ElementName);
            Assert.IsNotNull(chip, "The HUD has the chip");
            Assert.AreEqual(DisplayStyle.None, chip.resolvedStyle.display, "Hidden until a bite");

            NpcActor carp = SpawnCarp(Body.transform.position + Vector3.right);
            yield return WaitFor(() => chip.resolvedStyle.display == DisplayStyle.Flex, "a bite shows the chip", 8f);
            Assert.AreEqual("You were bitten by a space carp", chip.Q<Label>().text);

            FishNet.InstanceFinder.ServerManager.Despawn(carp.NetworkObject);
            yield return WaitFor(() => chip.resolvedStyle.display == DisplayStyle.None, "then it fades out", 6f);
        }

        [UnityTest]
        public IEnumerator MapEditorPause_HoldsTheCarp_AndResumeLetsItGo()
        {
            SystemsViewSimulationControl pause = SubSystems.Get<MapEditorSubSystem>().SimulationPause;
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            HumanHealthController health = Body.GetComponentInChildren<HumanHealthController>();
            NpcActor carp = SpawnCarp(new Vector3(ScenarioAtmos.MainRoom.xMax - 1, 0f, ScenarioAtmos.MainRoom.yMin));
            bool lunged = false;
            carp.BiteStarted += () => lunged = true;
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp goes for the host", 3f);
            try
            {
                Assert.AreEqual(SystemsViewSimulationResult.Paused, pause.Apply(0, true, SystemsViewSimulationAction.Pause));
                yield return Hold(0.3f);
                Vector3 held = carp.transform.position;
                float clock = SubSystems.Get<NpcSubSystem>().Now;
                Teleport(Body, new Vector3(held.x - 0.8f, Body.transform.position.y, held.z));
                lunged = false;
                yield return Hold(2.5f);
                Assert.IsTrue(pause.IsPaused, "Nothing lifted the pause");
                Assert.Less(Vector3.Distance(held, carp.transform.position), 0.01f, "Paused, it holds still");
                Assert.IsFalse(lunged, "Paused, it doesn't bite someone right beside it");
                Assert.AreEqual(0f, health.Snapshot.WorstZoneBrute, "Nobody was bitten");
                Assert.AreEqual(clock, SubSystems.Get<NpcSubSystem>().Now, 0.01f, "Its clock stands still");
            }
            finally
            {
                pause.ResumeAll();
            }

            yield return WaitFor(() => lunged, "resumed, it bites", 5f);
        }

        [UnityTest]
        public IEnumerator MapMarker_BringsACarp_OnceARound_AndTakesItAwayAgain()
        {
            SpawnPointRegistry markers = SubSystems.Get<TileSubSystem>().SpawnPoints;
            Vector3 spot = new(0f, 0f, ScenarioAtmos.MainRoom.yMin + 1f);
            Assert.IsFalse(markers.HasAt(spot), "The test needs a tile with no marker");
            Teleport(Body, new Vector3(0f, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            try
            {
                markers.TryPlace(SpawnPointRecord.ForCreature("carp", spot, Direction.East));
                yield return WaitFor(() => NpcSubSystem.CountLiving() == 1, "a marker placed mid-round brings a carp", 2f);

                yield return Console.Expect("clearnpcs", "removed 1 NPC");
                Vector3 other = spot + Vector3.right;
                markers.TryPlace(SpawnPointRecord.ForCreature("carp", other, Direction.North));
                yield return WaitFor(() => NpcSubSystem.CountLiving() == 1, "a second marker brings its own", 2f);
                yield return Hold(0.5f);
                Assert.AreEqual(1, NpcSubSystem.CountLiving(), "A cleared carp stays gone, however often the markers change");

                markers.TryClearAt(other, out _);
                yield return WaitFor(() => NpcSubSystem.CountLiving() == 0, "removing the marker removes its carp", 2f);
            }
            finally
            {
                markers.TryClearAt(spot, out _);
                markers.TryClearAt(spot + Vector3.right, out _);
            }
        }

        [UnityTest]
        public IEnumerator ACarpInSpace_BitesThroughTheWindow_ToReachSomeoneInside()
        {
            ChangesRoom = true;
            Vector3 window = new(-3f, 0f, -1f);
            ITileQueryService query = SubSystems.Get<TileSubSystem>().QueryService;
            TileCoord cell = TileCoord.At(window, SubSystems.Get<TileSubSystem>().CurrentMap.MapId);
            Assert.IsTrue(query.TryGetOccupancy(cell, out TileOccupancy before) && before.IsWindow, "The room has its west window");

            Teleport(Body, new Vector3(ScenarioAtmos.SideRoom.xMax - 1, Body.transform.position.y, ScenarioAtmos.SideRoom.yMax - 1));
            Entity dummy = SpawnDummy(new Vector3(-1f, Body.transform.position.y, -1f));
            yield return Undress(dummy);
            NpcActor carp = SpawnCarp(window + (Vector3.left * 2f));
            bool lunged = false;
            carp.BiteStarted += () => lunged = true;

            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp sees the dummy through the glass", 3f);
            yield return WaitFor(() => lunged, "it bites at the window", 6f);
            yield return WaitFor(() => query.TryGetOccupancy(cell, out TileOccupancy now) && !now.IsAirtight,
                "two bites break the glass (/tg/: 50 a bite against 50 integrity, half armour)", 10f);
            // The test room's window is a single-piece SteelWindow, so nothing stands once the glass goes. A dual-grid
            // window leaves its empty frame, which a carp swims through (GridPathfinderTests).
            yield return WaitFor(() => carp.transform.position.x > window.x + 0.5f, "it swims in through the broken window", 6f);
        }

        [UnityTest]
        public IEnumerator AHurtCarp_FleesAndHeals_ThenComesBack()
        {
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, -1f));
            NpcActor carp = SpawnCarp(Body.transform.position + (Vector3.right * 1.5f));
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp goes for the host", 3f);

            Vector3 from = Body.transform.position;
            for (int i = 0; i < 2; i++)
            {
                Assert.IsTrue(MeleeHitInteraction.ServerApplyCreatureHit(MeleeWeaponProfile.KitchenKnife, carp.Health, from));
            }

            NpcSubSystem npcs = SubSystems.Get<NpcSubSystem>();
            float hurtAt = npcs.Now;
            Assert.AreEqual(16f, carp.Health.ServerHealth, 0.01f, "Two stabs leave it at 40%");
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Flee, "below half, it breaks off", 1f);
            yield return WaitFor(() => Planar(Body, carp) > 3f, "and swims off", 4f);

            while (npcs.Now - hurtAt < carp.Profile.RegenDelay - 0.3f)
            {
                Assert.AreEqual(16f, carp.Health.ServerHealth, 0.01f, "Nothing heals for six seconds after a wound");
                yield return null;
            }

            yield return WaitFor(() => carp.Health.ServerHealth > 16f, "then it starts to heal", 2f);
            Assert.AreEqual(NpcBrainState.Flee, carp.BrainState, "It keeps away while it heals");
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "whole again, it comes back for the host", 12f);
            Assert.AreEqual(carp.Profile.MaxHealth, carp.Health.ServerHealth, 0.01f);
        }

        private static AirLockOpener TheDoor()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).SingleOrDefault();
            Assert.IsNotNull(door, "The test room has one airlock");
            return door;
        }

        private static NpcActor SpawnCarp(Vector3 at)
        {
            NpcActor carpPrefab = null;
            Assert.IsTrue(NpcCatalog.Instance != null && NpcCatalog.Instance.TryGet("carp", out carpPrefab), "The catalog has the carp");
            NpcActor carp = SubSystems.Get<NpcSubSystem>().ServerSpawn(carpPrefab,
                new Vector3(at.x, carpPrefab.Profile.HoverHeight, at.z), Quaternion.identity);
            Assert.IsNotNull(carp, "The carp spawns");
            return carp;
        }

        private static bool Shoot(Ray aim, out HumanHealthController person, out ICreatureHealth creature) =>
            RangedHitscanResolver.TryResolveShot(aim, RangedWeaponProfile.SecurityPistol, 0f, new System.Random(1), null,
                out person, out creature, out _, out _, out bool hitLiving, out _, out _, out _, out _, out _) && hitLiving;

        private static bool Plays(NpcActor carp, string state) =>
            carp.GetComponentInChildren<Animator>().GetCurrentAnimatorStateInfo(0).IsName(state);

        private Entity SpawnDummy(Vector3 at) => SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.identity);

        /// <summary>Takes off the dummy's security jumpsuit, which is armour.</summary>
        private static IEnumerator Undress(Entity dummy)
        {
            yield return Hold(0.5f);
            foreach (Item worn in dummy.GetComponent<HumanInventory>().Containers
                .Where(container => container.ContainerType == ContainerType.Jumpsuit)
                .SelectMany(container => container.Items).ToList())
            {
                worn.Delete();
            }

            yield return Hold(0.3f);
        }

        /// <summary>
        /// How the model turns as drawn. A child moves with its parent in Update and is corrected in LateUpdate, so only a
        /// read after that sees what reaches the screen.
        /// </summary>
        [DefaultExecutionOrder(10000)]
        private sealed class DrawnTurn : MonoBehaviour
        {
            private float _lastYaw;
            private bool _started;

            public float Turned { get; private set; }

            /// <summary>Degrees per second, over one frame.</summary>
            public float FastestTurn { get; private set; }

            public string Fastest { get; private set; } = "never turned";

            private void LateUpdate()
            {
                float yaw = transform.eulerAngles.y;
                float step = _started ? Mathf.Abs(Mathf.DeltaAngle(_lastYaw, yaw)) : 0f;
                _lastYaw = yaw;
                _started = true;
                Turned += step;
                float speed = Time.deltaTime > 0f ? step / Time.deltaTime : 0f;
                if (speed > FastestTurn)
                {
                    FastestTurn = speed;
                    Fastest = $"{step:F2} degrees in {Time.deltaTime * 1000f:F2} ms";
                }
            }
        }
    }
}
