using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Furniture;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: a spawned space carp notices, chases through an open airlock and bites a body; a shut airlock keeps it out;
    // knife and pistol hits kill it and the corpse blocks nothing; a taser stuns it and it resumes; spawnnpc/clearnpcs
    // (npcs.md, npc-foundation-carp plan) · Not cheaper because: the brain, the live tile map's doors, the mover's physics,
    // the server tick loop and the bite through ServerApplyLivingHit only meet on a running server with spawned objects
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class CarpScenarios : ScenarioFixture
    {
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
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp sees someone through the doorway", 3f);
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

            Assert.IsFalse(carp.IsDead, "Three stabs (36) leave a 40 HP carp alive");
            Assert.AreEqual(NpcHealthBand.BadlyHurt, carp.Health.Band);
            Assert.IsTrue(CombatInteractionNetwork.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, carp.Health, from));
            Assert.IsTrue(carp.IsDead, "A pistol round finishes it");
            Assert.IsFalse(CombatInteractionNetwork.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, carp.Health, from),
                "A corpse takes nothing");

            Assert.IsTrue(carp.GetComponentsInChildren<Collider>().All(c => c.gameObject.layer == LayerMask.NameToLayer("Ignore Raycast")),
                "The corpse blocks no one, no shot and no sight");
            Assert.IsFalse(ZoneTargetResolver.TryResolveLivingTarget(new Ray(from, carp.transform.position - from), null, 3f, out _),
                "A shot goes past a corpse");
            yield return WaitFor(() => carp.transform.position.y < 0.4f, "the corpse sinks to the floor", 3f);
        }

        [UnityTest]
        public IEnumerator Taser_StunsTheCarp_ThenItChasesAgain()
        {
            Vector3 spot = new(0f, 0f, ScenarioAtmos.MainRoom.yMin + 1f);
            Teleport(Body, new Vector3(0f, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            NpcActor carp = SpawnCarp(spot);
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "the carp goes for the host", 3f);

            Assert.IsTrue(CombatInteractionNetwork.ServerApplyCreatureHit(RangedWeaponProfile.Taser, carp.Health, Body.transform.position));
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Stunned, "the taser stuns it", 1f);
            Assert.IsFalse(carp.IsDead, "A taser doesn't kill");
            yield return WaitFor(() => carp.BrainState == NpcBrainState.Chase, "it resumes the chase",
                RangedWeaponProfile.TaserKnockdownSeconds + 1f);
        }

        [UnityTest]
        public IEnumerator SpawnNpcAndClearNpcs_Commands()
        {
            Assert.AreEqual(0, NpcSubSystem.CountLiving(), "No carp left over from another scenario");
            yield return Console.Expect("spawnnpc carp 2", "spawned 2 space carp");
            Assert.AreEqual(2, NpcSubSystem.CountLiving());
            yield return Console.Expect("spawnnpc nothing", "no NPC called");
            yield return Console.Expect("clearnpcs", "removed 2 NPCs");
            yield return WaitFor(() => NpcSubSystem.CountLiving() == 0, "every carp is gone");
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
    }
}
