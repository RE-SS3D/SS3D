using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Npc;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.SystemsView;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: rats on the walking mover (npcs.md §8): a rat runs from the host under a row of tables, dies to one punch and
    // turns into a dead rat item, takes a pistol shot aimed down at it on the floor, and a hostile rat bites a standing
    // dummy's leg · Not cheaper because: the live tile map with placed tables, the hit capsule against the real hitscan
    // resolver, the corpse-to-item swap through FishNet spawn and despawn, and the bite on a spawned body only meet on a
    // running server
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Combat)]
    public class NpcRatScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator ARat_RunsFromTheHost_UnderTheTables()
        {
            ChangesRoom = true;
            RectInt room = ScenarioAtmos.MainRoom;
            int row = room.yMin + 2;
            TileObjectSo table = (TileObjectSo)SubSystems.Get<TileSubSystem>().GetAsset("TableSteel");
            int tablesX = room.xMin + 2;
            for (int y = room.yMin; y < room.yMax; y++)
            {
                Assert.IsTrue(SubSystems.Get<TileSubSystem>().CurrentMap.PlaceTileObject(table, new Vector3(tablesX, 0f, y),
                    Direction.North, true, false, false, out _), $"a table at {tablesX},{y}");
            }

            NpcActor rat = Spawn("rat", new Vector3(room.xMin + 1, 0f, row));
            yield return Hold(0.3f);
            Teleport(Body, new Vector3(room.xMin, Body.transform.position.y, row));

            yield return WaitFor(() => rat.BrainState == NpcBrainState.Scurry, "the host comes close: it runs", 1f);
            bool underTable = false;
            yield return WaitFor(() =>
            {
                underTable |= NpcLocalStep.Cell(rat.transform.position).x == tablesX;
                Assert.AreEqual(0f, rat.transform.position.y, 0.01f, "a walker stays on the floor");
                return Flat(rat.transform.position - Body.transform.position) > NpcBrainSettings.TimidFleeDistance;
            }, "it gets three tiles away", 2f);
            Assert.IsTrue(underTable, "the way out ran under the tables");
            yield return WaitFor(() => rat.BrainState != NpcBrainState.Scurry, "it settles a second after it's clear", 2f);
        }

        [UnityTest]
        public IEnumerator OnePunch_KillsARat_IntoADeadRat()
        {
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            Vector3 spot = new(1f, 0f, ScenarioAtmos.MainRoom.yMin);
            NpcActor rat = Spawn("rat", spot);
            yield return Hold(0.3f);
            Assert.IsFalse(rat.Health.IsSolid, "people walk over a rat");

            Assert.IsTrue(MeleeHitInteraction.ServerApplyCreatureHit(MeleeWeaponProfile.Fists, rat.Health, spot + Vector3.left));
            Assert.IsTrue(rat.IsDead, "one punch");
            Animator animator = rat.GetComponentInChildren<Animator>();
            yield return Hold(NpcActor.DeathClipSeconds * 0.5f);
            AnimatorStateInfo death = animator.GetCurrentAnimatorStateInfo(0);
            Assert.IsTrue(death.IsName("Death"), "its model plays the death");
            Assert.That(death.normalizedTime, Is.InRange(0.3f, 0.7f), "slowly enough to see it roll over, not a snap");
            Assert.IsTrue(rat != null && rat.IsSpawned, "the death plays out first");
            yield return WaitFor(() => rat == null || !rat.IsSpawned, "then the corpse goes", NpcActor.CorpseItemSeconds);

            Item deadRat = SceneRegistry<Item>.All
                .FirstOrDefault(item => item.name.StartsWith("DeadRat") && Flat(item.transform.position - spot) < 0.6f);
            Assert.IsNotNull(deadRat, "a dead rat lies where it died");
            Assert.AreEqual(SizeClass.Tiny, deadRat.SizeClass);
            Assert.AreEqual(0, NpcSubSystem.CountLiving(), "rats never counted toward the cap");
        }

        /// <summary>A shot from a standing person's gun, aimed down at a rat 2 m off on the floor, hits it (decision 13).</summary>
        [UnityTest]
        public IEnumerator APistolShot_DownAtARatOnTheFloor_KillsIt()
        {
            SystemsViewSimulationControl pause = SubSystems.Get<MapEditorSubSystem>().SimulationPause;
            Teleport(Body, new Vector3(ScenarioAtmos.MainRoom.xMin, Body.transform.position.y, ScenarioAtmos.MainRoom.yMax - 1));
            NpcActor rat = Spawn("rat", new Vector3(1f, 0f, ScenarioAtmos.MainRoom.yMin));
            yield return Hold(0.3f);
            try
            {
                Assert.AreEqual(SystemsViewSimulationResult.Paused, pause.Apply(0, true, SystemsViewSimulationAction.Pause));
                yield return Hold(0.2f);
                Vector3 target = rat.GetComponentInChildren<Collider>().bounds.center;
                Vector3 gun = target + new Vector3(-2f, 1.3f, 0f);
                Assert.IsTrue(RangedHitscanResolver.TryResolveShot(new Ray(gun, target - gun), RangedWeaponProfile.SecurityPistol, 0f,
                    new System.Random(1), null, out _, out ICreatureHealth creature, out _, out _, out bool hitLiving, out _, out _,
                    out _, out _, out _) && hitLiving, "the shot lands on something living");
                Assert.AreSame(rat.Health, creature, "the rat, not the floor");
                Assert.IsTrue(RangedHitEffects.ServerApplyCreatureHit(RangedWeaponProfile.SecurityPistol, creature, gun));
                Assert.IsTrue(rat.IsDead);
            }
            finally
            {
                pause.ResumeAll();
            }
        }

        [UnityTest]
        public IEnumerator AHostileRat_BitesAStandingDummysLeg()
        {
            ChangesRoom = true;
            // The host waits in the side room behind the shut door, so the dummy is all it can see.
            Teleport(Body, new Vector3(ScenarioAtmos.SideRoom.center.x, Body.transform.position.y, ScenarioAtmos.SideRoom.center.y));
            RectInt room = ScenarioAtmos.MainRoom;
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                new Vector3(room.xMin, Body.transform.position.y, room.yMin + 2), Quaternion.identity);
            yield return Undress(dummy);
            HumanHealthController health = dummy.GetComponentInChildren<HumanHealthController>();

            NpcActor rat = Spawn("hostilerat", new Vector3(room.xMax - 1, 0f, room.yMin + 2));
            bool lunged = false;
            rat.BiteStarted += () => lunged = true;
            yield return WaitFor(() => rat.BrainState == NpcBrainState.Chase, "it sees the dummy", 3f);
            yield return WaitFor(() => lunged, "it runs up and lunges", 6f);
            yield return WaitFor(() => health.Snapshot.WorstZoneBrute > 0f, "the bite lands", 2f);
            Assert.Greater(health.GetZoneBruteFraction(BodyZone.LeftLeg) + health.GetZoneBruteFraction(BodyZone.RightLeg), 0f,
                "on a leg");
            Assert.AreEqual(0f, health.GetZoneBruteFraction(BodyZone.Chest) + health.GetZoneBruteFraction(BodyZone.Head)
                + health.GetZoneBruteFraction(BodyZone.LeftArm) + health.GetZoneBruteFraction(BodyZone.RightArm), 0.0001f,
                "and nowhere else on someone standing");
            Assert.AreEqual(1, NpcSubSystem.CountLiving(), "a hostile rat counts toward the cap");
        }

        private static NpcActor Spawn(string id, Vector3 at)
        {
            NpcActor prefab = null;
            Assert.IsTrue(NpcCatalog.Instance != null && NpcCatalog.Instance.TryGet(id, out prefab), $"The catalog has {id}");
            NpcActor npc = SubSystems.Get<NpcSubSystem>().ServerSpawn(prefab, at, Quaternion.identity);
            Assert.IsNotNull(npc, $"{id} spawns");
            return npc;
        }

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

        private static float Flat(Vector3 v) => new Vector2(v.x, v.z).magnitude;
    }
}
