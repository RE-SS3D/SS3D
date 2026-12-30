using System.Collections;
using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Combat;
using SS3D.Systems.Furniture;
using SS3D.Systems.Furniture.TrashRoom;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: Ian on the walking mover (npcs.md §8): he runs off from a hit by local steps round a locker dragged into his way,
    // steps out of a doorway he finds himself in, takes a pat (line, heart), dies to pistol rounds into a draggable corpse on the
    // floor, and loses health in a vented room · Not cheaper because: the live tile map, the dragged locker's transform, the
    // airlock, the interaction round trip and the atmos sample only meet on a running server with spawned objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class NpcWalkerScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator Ian_RunsFromAHit_RoundALockerDraggedIntoHisWay()
        {
            ChangesRoom = true;
            RectInt room = ScenarioAtmos.MainRoom;
            int row = room.yMin + 2;
            // The host waits in the side room behind the shut door: Ian runs from where the hit came from.
            Teleport(Body, new Vector3(ScenarioAtmos.SideRoom.center.x, Body.transform.position.y, row));

            TileObjectSo lockerSo = (TileObjectSo)SubSystems.Get<TileSubSystem>().GetAsset("Locker");
            Vector3 home = new(room.xMax - 1, 0f, room.yMin);
            Assert.IsTrue(SubSystems.Get<TileSubSystem>().CurrentMap.PlaceTileObject(lockerSo, home, Direction.North, true, false,
                false, out GameObject locker), "a locker in the room's corner");
            Vector2Int lockerCell = new(room.xMin + 1, row);
            locker.transform.position = new Vector3(lockerCell.x, 0f, lockerCell.y); // Dragged into the row; still registered at home.

            NpcActor ian = Spawn("ian", new Vector3(room.xMin, 0f, row));
            yield return Hold(0.5f);
            Assert.IsTrue(ian.Health.ServerApplyHit(new CreatureHit(1f, 0f, 0f, 0f, new Vector3(room.xMin - 1, 0f, row))));
            yield return WaitFor(() => ian.BrainState == NpcBrainState.Scurry, "a hit sends him running", 1f);
            for (float t = 0f; t < 2.5f; t += Time.deltaTime)
            {
                Assert.AreNotEqual(lockerCell, NpcLocalStep.Cell(ian.transform.position), "he never runs into the locker");
                Assert.AreEqual(0f, ian.transform.position.y, 0.01f, "a walker stays on the floor");
                yield return null;
            }

            Assert.Greater(ian.transform.position.x, lockerCell.x + 0.5f, "he got round it, away from the hit");
            Assert.Greater(ian.Health.ServerHealth, 0f);
        }

        [UnityTest]
        public IEnumerator Ian_HoldsTheAirlock_ButStepsOutOfItsDoorway()
        {
            ChangesRoom = true;
            AirLockOpener door = TheDoor();
            yield return WaitFor(() => door.IsPowered, "the door's APC powers it");
            Assert.IsTrue(door.ServerDebugHoldOpen(), "The door opens");
            Vector3 doorway = door.transform.position;
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMin));

            NpcActor ian = Spawn("ian", new Vector3(doorway.x, 0f, doorway.z));
            NpcNavigator navigator = SubSystems.Get<NpcSubSystem>().Navigator;
            door.ServerCloseFromInteraction();
            yield return Hold(0.1f);
            Assert.IsTrue(door.IsOpen, "he holds the airlock open while he stands in it");

            yield return WaitFor(() => !NpcLocalStep.IsByDoor(navigator.Walkers, NpcLocalStep.Cell(ian.transform.position)),
                "he steps out of the doorway and off the tiles beside it", 3f);
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                Assert.IsFalse(NpcLocalStep.IsByDoor(navigator.Walkers, NpcLocalStep.Cell(ian.transform.position)),
                    "he doesn't settle back by the door");
                yield return null;
            }
        }

        [UnityTest]
        public IEnumerator PettingIan_ShowsTheLineAndAHeart()
        {
            Vector3 spot = new(0f, 0f, ScenarioAtmos.MainRoom.yMin + 1);
            Teleport(Body, new Vector3(spot.x - 0.9f, Body.transform.position.y, spot.z));
            NpcActor ian = Spawn("ian", spot);
            yield return Hold(0.5f);

            bool heart = false;
            ian.Petted += () => heart = true;
            List<string> lines = new();
            void Heard(InteractionNarration narration) => lines.Add(narration.Key);
            InteractionNarration.ServerNarrated += Heard;
            try
            {
                string refused = Body.GetComponent<InteractionController>()
                    .RunInteractionForTesting(ian.gameObject, ian.transform.position, "NpcPetInteraction", IntentType.Help);
                Assert.IsNull(refused, refused);
                yield return WaitFor(() => heart, "a heart pops up", 2f);
                // The actor gets no line of their own.
                Assert.Contains(ActionMessageKeys.PetNamed, lines, "onlookers read \"X pets Ian\"");
                Assert.IsTrue(ian.GetComponentInChildren<SpriteRenderer>(true).enabled, "the heart is drawn");
            }
            finally
            {
                InteractionNarration.ServerNarrated -= Heard;
            }
        }

        [UnityTest]
        public IEnumerator PistolRounds_KillIan_IntoADraggableCorpseOnTheFloor()
        {
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            NpcActor ian = Spawn("ian", new Vector3(1f, 0f, ScenarioAtmos.MainRoom.yMin + 1));
            yield return Hold(0.5f);
            Draggable drag = ian.GetComponent<Draggable>();
            Assert.IsTrue(drag.IsLocked, "a living corgi can't be dragged");

            Vector3 from = Body.transform.position;
            Assert.IsTrue(RangedHitEffects.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, ian.Health, from));
            Assert.IsTrue(RangedHitEffects.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, ian.Health, from));
            Assert.IsFalse(ian.IsDead, "two 15-brute rounds leave 32-health Ian alive");
            Assert.IsTrue(RangedHitEffects.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, ian.Health, from));
            Assert.IsTrue(ian.IsDead, "the third kills him");
            Assert.IsFalse(drag.IsLocked, "his corpse can be dragged");
            yield return Hold(0.5f);
            Assert.AreEqual(0f, ian.transform.position.y, 0.05f, "the corpse lies on the floor");
        }

        [UnityTest]
        public IEnumerator IanInAVentedRoom_LosesHealth()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            NpcActor ian = Spawn("ian", new Vector3(0f, 0f, ScenarioAtmos.MainRoom.yMin + 1));
            yield return Hold(1.5f);
            Assert.AreEqual(ian.Profile.MaxHealth, ian.Health.ServerHealth, "station air does him no harm");

            AtmosSimulation simulation = SubSystems.Get<AtmosSubSystem>().Simulation;
            simulation.ForEachCoord(coord =>
            {
                simulation.TryGetGasMoles(coord, AtmosConstants.Oxygen, out float oxygen);
                simulation.TryGetGasMoles(coord, AtmosConstants.Nitrogen, out float nitrogen);
                simulation.TryRemoveMoles(coord, AtmosConstants.Oxygen, oxygen, out _, out _);
                simulation.TryRemoveMoles(coord, AtmosConstants.Nitrogen, nitrogen, out _, out _);
            });

            yield return WaitFor(() => ian.Health.ServerHealth <= ian.Profile.MaxHealth - (2f * ian.Profile.AtmosDamagePerSecond) + 0.01f,
                "the vacuum takes 1.6 a second", 4f);
            Assert.IsFalse(ian.IsDead, "about 20 s to die, not 3");
            Assert.AreNotEqual(NpcBrainState.Scurry, ian.BrainState, "bad air is nothing to run from");
        }

        [UnityTest]
        public IEnumerator Ian_WalksOnTopOfABelt()
        {
            ChangesRoom = true;
            Vector3 cell = new(0f, 0f, -1f);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Assert.IsTrue(tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("ConveyorBelt"), cell, Direction.East, replaceExisting: false).Success);
            NpcActor ian = Spawn("ian", cell);
            yield return WaitFor(() => ian.transform.position.y > ConveyorBelt.Top - 0.01f, "he is up on it", 1f);
            Assert.IsTrue(ian.Health.ServerApplyHit(new CreatureHit(1f, 0f, 0f, 0f, cell + Vector3.left)));

            // Whichever way, he keeps away from the player too.
            yield return WaitFor(() => Mathf.Max(Mathf.Abs(ian.transform.position.x - cell.x), Mathf.Abs(ian.transform.position.z - cell.z)) > 0.7f,
                "a hit sends him running off it", 5f);
            yield return Hold(0.3f);
            Assert.AreEqual(0f, ian.transform.position.y, 0.01f, "and is back down");
        }

        private static NpcActor Spawn(string id, Vector3 at)
        {
            NpcActor prefab = null;
            Assert.IsTrue(NpcCatalog.Instance != null && NpcCatalog.Instance.TryGet(id, out prefab), $"The catalog has {id}");
            NpcActor npc = SubSystems.Get<NpcSubSystem>().ServerSpawn(prefab, at, Quaternion.identity);
            Assert.IsNotNull(npc, $"{id} spawns");
            return npc;
        }

        private static AirLockOpener TheDoor()
        {
            AirLockOpener door = Object.FindFirstObjectByType<AirLockOpener>();
            Assert.IsNotNull(door, "The test room has one airlock");
            return door;
        }
    }
}
