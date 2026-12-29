using System;
using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: one C4 bursts the person beside it, spares the one in a Syndicate hardsuit just as close but holes the suit, and hurts every zone of one two tiles off; godmode keeps a body whole and a missing arm takes no damage (explosives-destruction §5, armor §2) · Not cheaper because: crosses the blast's crew pass, worn containers, item SyncVars and the gib's spawns on a live host
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Explosives)]
    public class BlastInjuryScenarios : ScenarioFixture
    {
        private const string Hardsuit = "e5e035169e67c766b8bc119007b84634";
        private static readonly Vector3 Epicenter = new(0f, 0f, -1f);
        private static readonly Vector3 WestWindow = new(-3f, 0f, -1f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator C4_BurstsTheOneBesideIt_ButNotInAHardsuit_AndHurtsEveryZoneFurtherOff()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(5f, Body.transform.position.y, 1f));
            HoldWestWindow();
            HumanHealthController bare = Dummy(Epicenter + Vector3.right);
            HumanHealthController suited = Dummy(Epicenter + Vector3.forward);
            HumanHealthController far = Dummy(Epicenter + (Vector3.left * 2f));
            yield return Hold(0.5f);
            AttachedContainer slot = suited.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == ContainerType.ExoSuit);
            Item suit = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Hardsuit, slot);
            yield return WaitFor(() => suit != null && suit.GetComponent<ArmorItemExtension>().Integrity > 0f, "the suit is worn");

            SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(Coord(Epicenter), 180f, 45f);

            Assert.IsTrue(HumanGibbing.HasBurst(bare.NetworkObject), "Force 135 bursts the one with no bomb armor");
            Assert.IsFalse(HumanGibbing.HasBurst(suited.NetworkObject), "The hardsuit saves the one as close");
            Assert.AreNotEqual(HealthState.Dead, suited.Snapshot.State);
            Assert.Greater(suited.DebugDetail.GetZone(BodyZone.Chest).Brute, 0f, "who is still hurt");
            float hurt = Enum.GetValues(typeof(BodyZone)).Cast<BodyZone>().Sum(zone => suited.DebugDetail.GetZone(zone).Brute);
            Assert.Greater(hurt, 60f, "badly: the suit's flat absorption counts once over the body, not in full for each zone");
            Assert.IsTrue(suit.GetComponent<SealedGearItemExtension>().IsBreached, "and whose suit is holed");
            Assert.IsFalse(HumanGibbing.HasBurst(far.NetworkObject), "Force 90 doesn't burst anyone");
            foreach (BodyZone zone in Enum.GetValues(typeof(BodyZone)))
                Assert.Greater(far.DebugDetail.GetZone(zone).Brute, 0f, $"The blast hurts the {zone}");
            yield return WaitFor(() => bare == null, "the burst body is taken away", 3f);
        }

        [UnityTest]
        public IEnumerator Godmode_KeepsABodyWhole()
        {
            ChangesRoom = true;
            Teleport(Body, new Vector3(5f, Body.transform.position.y, 1f));
            HoldWestWindow();
            HumanHealthController dummy = Dummy(Epicenter + Vector3.right);
            yield return Hold(0.5f);
            EntityInvincibility.SetServerBody(dummy.NetworkObject, true);

            SubSystems.Get<StructuralDamageSubSystem>().ResolveBlast(Coord(Epicenter), 180f, 45f);

            Assert.IsFalse(HumanGibbing.HasBurst(dummy.NetworkObject));
            Assert.AreEqual(0f, dummy.DebugDetail.GetZone(BodyZone.Chest).Brute);
        }

        [UnityTest]
        public IEnumerator ABlast_LeavesAMissingArmAlone()
        {
            ChangesRoom = true;
            HumanHealthController dummy = Dummy(Epicenter);
            yield return Hold(0.3f);
            Assert.IsTrue(dummy.TrySeverZone(BodyZone.LeftArm, force: true));
            float stump = dummy.DebugDetail.GetZone(BodyZone.LeftArm).Brute;

            dummy.ServerApplyBlast(90f);

            Assert.AreEqual(stump, dummy.DebugDetail.GetZone(BodyZone.LeftArm).Brute, "The arm that is gone takes nothing");
            Assert.Greater(dummy.DebugDetail.GetZone(BodyZone.RightArm).Brute, 0f, "The other one does");
        }

        private static HumanHealthController Dummy(Vector3 at) =>
            SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(at, Quaternion.identity).GetComponent<HumanHealthController>();

        // Glass breaks at 32; a breach's wind would carry the bodies off.
        private static void HoldWestWindow()
        {
            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Coord(WestWindow), TileLayer.Turf, Direction.North, out ITileOccupant window));
            ((PlacedTileObject)window).ServerSetIntegrity(1000f, StructuralIntegrityStage.Intact);
        }

        private static TileCoord Coord(Vector3 position) => Tiles.QueryService.WorldToTile(position, Tiles.CurrentMap.MapId);
    }
}
