using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: 400 blunt bursts a corpse and never a living body, bullets don't count, 1500 heat leaves ash and what the body wore, cuffs too, hot air goes on burning a corpse, and a dead player's suit still covers it (health §4) · Not cheaper because: needs death, the health tick, the gib and dust paths and atmos on a live host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Respawn)]
    public class CorpseRuinScenarios : ScenarioFixture
    {
        private const string AtmosHardsuit = "8ffba0d8394f5e04a904f293d5be1c76";
        private static readonly Vector3 Spot = new(0f, 0f, -1f);

        [UnityTest]
        public IEnumerator BluntDamage_BurstsOnlyTheDead()
        {
            ChangesRoom = true; // The blood is warm, and warms the room.
            HumanHealthController living = Dummy(Spot + Vector3.left);
            HumanHealthController dead = Dummy(Spot + Vector3.right);
            yield return Hold(0.3f);

            living.ApplyDamage(BodyZone.Chest, 450f, 0f);
            Assert.IsFalse(HumanGibbing.HasBurst(living.NetworkObject), "A living body never bursts from blows");

            dead.ForceBrainDeath();
            dead.ApplyDamage(BodyZone.Chest, 600f, 0f, HitSide.Center, BruteType.Piercing);
            dead.ApplyDamage(BodyZone.LeftLeg, 200f, 0f);
            dead.ApplyDamage(BodyZone.Groin, 180f, 0f);
            Assert.IsFalse(HumanGibbing.HasBurst(dead.NetworkObject), "Under 400 blunt it holds, whatever the bullets did");
            dead.ApplyDamage(BodyZone.RightLeg, 60f, 0f);
            Assert.IsTrue(HumanGibbing.HasBurst(dead.NetworkObject), "The blow that takes it past 400 bursts it");
            Assert.IsFalse(dead.TrySeverZone(BodyZone.LeftArm, force: true), "Its limbs already flew: the same shot takes off no second one");
            yield return WaitFor(() => dead == null, "the burst body is taken away", 3f);
        }

        [UnityTest]
        public IEnumerator Heat_BurnsTheDeadToAsh_AndLeavesWhatTheyWore()
        {
            HumanHealthController body = Dummy(Spot);
            yield return Hold(0.3f);
            Item worn = body.GetComponent<HumanInventory>().Containers.SelectMany(container => container.Items).First();
            Assert.IsTrue(body.GetComponent<BodyRestraint>().ServerCuff(), "The cuffs go on");
            body.ForceBrainDeath();
            body.ApplyDamage(BodyZone.Chest, 0f, 1400f);
            yield return Hold(2.2f);
            Assert.IsTrue(body != null, "1400 isn't enough");

            body.ApplyDamage(BodyZone.Chest, 0f, 120f);
            yield return WaitFor(() => body == null, "the body is ash", 3f);
            Assert.IsTrue(Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Any(item => item.name.StartsWith("AshPile")), "Ash lies there");
            Assert.IsTrue(worn != null && worn.Container == null, "What it wore lies loose");
            Assert.IsTrue(Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Any(item => item.name.StartsWith("Handcuffs")), "and so do the cuffs");
        }

        [UnityTest]
        public IEnumerator HotAir_GoesOnBurningACorpse_AndRoomAirDoesNot()
        {
            ChangesRoom = true;
            HumanHealthController body = Dummy(Spot);
            yield return Hold(0.3f);
            body.ForceBrainDeath();
            yield return Hold(2.2f);
            Assert.AreEqual(0f, body.DebugDetail.GetZone(BodyZone.LeftLeg).Burn, "Room air does it nothing");

            TileCoord tile = Tiles.QueryService.WorldToTile(body.transform.position, Tiles.CurrentMap.MapId);
            Air.SetTemperature(tile, 2000f);
            yield return WaitFor(() => body.DebugDetail.GetZone(BodyZone.LeftLeg).Burn > 0f, "hot air burns it", 3f);
        }

        // A dead player's body loses its HumanInventory (Human.RpcDestroyComponents), which a dummy's keeps.
        [UnityTest]
        public IEnumerator ADeadPlayersSuit_StillKeepsOutFireAndBlasts()
        {
            ChangesRoom = true;
            HumanHealthController body = Body.GetComponent<HumanHealthController>();
            Teleport(Body, new Vector3(Spot.x, Body.transform.position.y, Spot.z));
            foreach (ContainerType slot in new[] { ContainerType.Head, ContainerType.ExoSuit })
                foreach (Item item in Slot(slot).Items.ToList())
                    item.Delete();
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(AtmosHardsuit, Slot(ContainerType.ExoSuit));
            Assert.IsTrue(Body.GetComponent<EvaGearController>().ServerSetHelmet(true), "The helmet comes up");
            yield return WaitFor(() => body.Snapshot.Environment.IsSealed, "the suit seals");

            body.ForceBrainDeath();
            yield return WaitFor(() => HostEntity != null && HostEntity.IsGhost && body.GetComponent<HumanInventory>() == null,
                "the player is a ghost, and the body has lost its inventory");
            TileCoord tile = Tiles.QueryService.WorldToTile(body.transform.position, Tiles.CurrentMap.MapId);
            float until = Time.time + 2.5f;
            while (Time.time < until)
            {
                Air.SetTemperature(tile, 2000f);
                yield return null;
            }

            Assert.AreEqual(0f, body.DebugDetail.GetZone(BodyZone.LeftLeg).Burn, "No fire gets through a sealed Atmospherics hardsuit");
            body.ServerApplyBlast(BlastInjury.GibForce + 5f);
            Assert.IsFalse(HumanGibbing.HasBurst(body.NetworkObject), "and its bomb armor still counts");

            AttachedContainer Slot(ContainerType type) => Body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == type);
        }

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        private static AtmosSimulation Air => SubSystems.Get<AtmosSubSystem>().Simulation;

        private static HumanHealthController Dummy(Vector3 at) =>
            SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.identity).GetComponent<HumanHealthController>();
    }
}
