using System.Collections;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: deposited fuel hurts a real body and reaches the observer after firing stops, then expires; and the resist key rolls a body's fire out.
    // Not cheaper because: the world-owned clock, health authority and buffered observer RPC need a spawned hub.
    [Category(TestCategories.Scenarios)]
    [Category("Napalm")]
    public sealed class NapalmScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator DepositedFuel_BurnsWithoutAShooter_ThenExpires()
        {
            ChangesRoom = true; // The burned body bleeds onto the fire, and the blood boils into the room's air.
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            EntityInvincibility.ClearServer(InstanceFinder.ClientManager.Connection.ClientId);
            EntityInvincibility.LocalPlayerInvincible = false;
            Vector3 feet = Body.transform.position;
            Assert.IsTrue(Physics.Raycast(feet + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 1f,
                LayerMask.GetMask("Default", "Walls"), QueryTriggerInteraction.Ignore));
            float before = health.Snapshot.WorstZoneBurn;
            try
            {
                napalm.Deposit(floor);
                yield return WaitFor(() => health.Snapshot.WorstZoneBurn > before, "surface fuel burns after firing stops", 3f);
                yield return WaitFor(() => Object.FindObjectsByType<NapalmSurfaceVfx>(FindObjectsSortMode.None).Length > 0,
                    "the observer sees the persistent patch", 3f);
                Teleport(Body, feet + Vector3.right * 3f);
                yield return Hold(NapalmPatchSet.BurnSeconds + 1f);
                float after = health.Snapshot.WorstZoneBurn;
                yield return Hold(1f);
                Assert.AreEqual(after, health.Snapshot.WorstZoneBurn, 0.01f, "Expired fuel stops dealing damage.");
                NapalmSurfaceVfx[] scars = Object.FindObjectsByType<NapalmSurfaceVfx>(FindObjectsSortMode.None);
                Assert.IsNotEmpty(scars, "Extinguished surface fire leaves a black scorch.");
                foreach (NapalmSurfaceVfx view in scars)
                {
                    Assert.IsFalse(view.IsBurning);
                    Assert.IsFalse(view.IsBodyFire);
                    Assert.IsTrue(view.HasScorch, "Surface scorches are URP decals.");
                    Assert.AreEqual(1f, view.ScorchReveal, 0.001f, "The char is complete once the flames are out.");
                }
            }
            finally { napalm.ClearFuel(); }
        }

        [UnityTest]
        public IEnumerator ResistKey_WhileBurning_DropsAndRollsItOut_ThenGetsUp()
        {
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            BodyRestraint resist = Body.GetComponent<BodyRestraint>();
            EntityInvincibility.ClearServer(InstanceFinder.ClientManager.Connection.ClientId);
            EntityInvincibility.LocalPlayerInvincible = false;
            Vector3 stood = Body.transform.position;
            try
            {
                Assert.IsFalse(resist.RequestResist(), "Nothing to put out");
                napalm.IgniteNearest(health, stood + (Vector3.up * 1.2f));
                yield return WaitFor(() => NapalmSubSystem.IsAlight(health.NetworkObject), "the player's own game knows they burn", 1f);
                float began = Time.time;
                Assert.IsTrue(resist.RequestResist());
                yield return WaitFor(() => ragdoll.IsKnockedDown, "they drop", 1f);
                Transform hips = Body.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Hips);
                float turned = 0f;
                Quaternion last = hips.rotation;
                while (NapalmSubSystem.IsAlight(health.NetworkObject) && Time.time - began < NapalmPatchSet.BurnSeconds)
                {
                    yield return null;
                    turned += Quaternion.Angle(last, hips.rotation);
                    last = hips.rotation;
                }

                float took = Time.time - began;
                Debug.Log($"[NapalmScenarios] rolled the fire out in {took:F2}s, the hips turned {turned:F0} degrees, "
                    + $"{Vector3.Distance(stood, Body.transform.position):F2} m from where they stood");
                Assert.Less(took, 3.5f, "Rolling puts it out well before it burns out by itself");
                Assert.Greater(turned, 360f, "They roll rather than lie there");
                yield return WaitFor(() => !ragdoll.IsKnockedDown && !ragdoll.IsGettingUp, "they get up by themselves", 6f);
            }
            finally { napalm.ClearFuel(); }
        }

        [UnityTest]
        public IEnumerator DousedFuel_GoesOut_OnlyWhereTheWaterLands()
        {
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            Vector3 feet = Body.transform.position;
            Assert.IsTrue(Physics.Raycast(feet + Vector3.right * 2f + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 1f,
                LayerMask.GetMask("Default", "Walls"), QueryTriggerInteraction.Ignore));
            try
            {
                napalm.Deposit(floor);
                yield return WaitFor(() => AnyPatchBurning(), "the fuel burns", 3f);
                napalm.ServerDouse(point => Vector3.Distance(point, floor.point) > 2f);
                yield return Hold(0.5f);
                Assert.IsTrue(AnyPatchBurning(), "Water elsewhere does nothing");
                napalm.ServerDouse(point => Vector3.Distance(point, floor.point) < 1f);
                yield return WaitFor(() => !AnyPatchBurning(), "the water puts it out, well before it burns out", 2f);
            }
            finally { napalm.ClearFuel(); }
        }

        private static bool AnyPatchBurning()
        {
            foreach (NapalmSurfaceVfx view in Object.FindObjectsByType<NapalmSurfaceVfx>(FindObjectsSortMode.None))
                if (view.IsBurning) return true;
            return false;
        }

        [UnityTest]
        public IEnumerator WalkingIntoFire_IgnitesTheBody_AndKeepsBurningAfterLeaving()
        {
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            EntityInvincibility.ClearServer(InstanceFinder.ClientManager.Connection.ClientId);
            EntityInvincibility.LocalPlayerInvincible = false;
            Vector3 origin = Body.transform.position;
            Assert.IsTrue(Physics.Raycast(origin + Vector3.up * 0.3f, Vector3.down, out RaycastHit floor, 1f,
                LayerMask.GetMask("Default", "Walls"), QueryTriggerInteraction.Ignore));
            float before = health.Snapshot.WorstZoneBurn;
            try
            {
                Teleport(Body, origin + Vector3.right * 2f);
                napalm.Deposit(floor);
                yield return Hold(0.5f);
                Assert.AreEqual(before, health.Snapshot.WorstZoneBurn, "Standing clear of the pool is safe.");
                Teleport(Body, origin + Vector3.right * 0.8f);
                yield return WaitFor(() => health.Snapshot.WorstZoneBurn > before, "walking into flame ignites the body", 4f);
                NapalmSurfaceVfx bodyFire = null;
                yield return WaitFor(() =>
                {
                    foreach (NapalmSurfaceVfx view in Object.FindObjectsByType<NapalmSurfaceVfx>(FindObjectsSortMode.None))
                        if (view.IsBodyFire) { bodyFire = view; return true; }
                    return false;
                }, "a coating follows the burning body", 3f);
                Assert.IsTrue(bodyFire.transform.IsChildOf(Body.transform));
                float onExit = health.Snapshot.WorstZoneBurn;
                Teleport(Body, origin + Vector3.right * 3f);
                yield return WaitFor(() => health.Snapshot.WorstZoneBurn > onExit, "napalm keeps burning away from the pool", 3f);
                yield return Hold(NapalmPatchSet.BurnSeconds + 1f);
                float after = health.Snapshot.WorstZoneBurn;
                yield return Hold(1f);
                Assert.AreEqual(after, health.Snapshot.WorstZoneBurn, 0.01f, "The coating eventually burns out.");
                foreach (NapalmSurfaceVfx view in Object.FindObjectsByType<NapalmSurfaceVfx>(FindObjectsSortMode.None))
                    Assert.IsFalse(view.IsBodyFire, "Body flames disappear; surface scorch remains.");
            }
            finally { napalm.ClearFuel(); }
        }

        // Guards: whoever stands in burning fuel catches fire, and a flooded room burns on instead of choking within seconds.
        // Not cheaper because: the floor's fire, the room's air, the ledger and the body's health only meet in a running round.
        [UnityTest]
        public IEnumerator BurningFuel_SetsWhoeverStandsInItAlight([Values(2f, 12f)] float litres)
        {
            ChangesRoom = true;
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            EntityInvincibility.ClearServer(InstanceFinder.ClientManager.Connection.ClientId);
            EntityInvincibility.LocalPlayerInvincible = false;
            Vector3 feet = Body.transform.position;
            float before = health.Snapshot.WorstZoneBurn;
            try
            {
                foreach (Vector2Int cell in ScenarioAtmos.MainRoom.allPositionsWithin)
                {
                    liquids.Moves.Pour(new Vector3(cell.x, 0.05f, cell.y), MatterSite.External(MatterAccount.Admin),
                        SubstancesSubSystem.IndexOf(ReagentIds.WeldingFuel), litres);
                }

                yield return Hold(0.5f);
                Assert.IsTrue(SubSystems.Get<AtmosSubSystem>().ServerExposeHeat(feet, 1500f) || FloorLiquidFlames.ServerIsInFire(feet),
                    "the fuel at the body's feet burns");
                yield return WaitFor(() => health.Snapshot.WorstZoneBurn > before, "standing in burning fuel burns the body", 4f);
                yield return WaitFor(() =>
                {
                    foreach (NapalmSurfaceVfx view in Object.FindObjectsByType<NapalmSurfaceVfx>(FindObjectsSortMode.None))
                        if (view.IsBodyFire && view.transform.position.y > Body.transform.position.y + 0.2f) return true;
                    return false;
                }, "flames climb the body, off the floor's own", 3f);
                yield return Hold(8f);
                Assert.IsTrue(FloorLiquidFlames.ServerIsInFire(feet), "the pool still burns after eight seconds");
            }
            finally
            {
                liquids.ServerClear();
                napalm.ClearFuel();
            }
        }
    }
}
