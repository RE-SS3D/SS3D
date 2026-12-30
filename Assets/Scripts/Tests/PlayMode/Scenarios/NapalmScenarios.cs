using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Gravity;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Restraints;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.UI.MainHud;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: deposited fuel hurts a real body and reaches the observer after firing stops, then expires; and the resist key rolls a body's fire out, keeps it down when shaken, says so only when the roll did it, and is named by the alert only while it would roll.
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
            List<string> lines = new();
            System.Action<InteractionNarration> heard = narration => lines.Add(narration.Key);
            InteractionNarration.ServerNarrated += heard;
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
                Assert.Contains(ActionMessageKeys.FireRolledOut, lines, "Everyone reads that they put themselves out");
                yield return WaitFor(() => !ragdoll.IsKnockedDown && !ragdoll.IsGettingUp, "they get up by themselves", 6f);
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
                napalm.ClearFuel();
            }
        }

        // Guards: someone hosed down in the middle of a roll isn't said to put themselves out, and the key works again at once (PR 2083's review)
        [UnityTest]
        public IEnumerator PutOutBySomeoneElseMidRoll_NobodyIsCredited_AndTheKeyWorksAgainAtOnce()
        {
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            BodyRestraint resist = Body.GetComponent<BodyRestraint>();
            EntityInvincibility.ClearServer(InstanceFinder.ClientManager.Connection.ClientId);
            EntityInvincibility.LocalPlayerInvincible = false;
            List<string> lines = new();
            System.Action<InteractionNarration> heard = narration => lines.Add(narration.Key);
            InteractionNarration.ServerNarrated += heard;
            try
            {
                napalm.IgniteNearest(health, Body.transform.position + (Vector3.up * 1.2f));
                yield return WaitFor(() => NapalmSubSystem.IsAlight(health.NetworkObject), "they burn", 1f);
                Assert.IsTrue(resist.RequestResist());
                yield return WaitFor(() => IsRolling(health), "they roll", 1f);
                yield return Hold(0.4f);
                napalm.ServerDouse(_ => true);
                yield return WaitFor(() => !IsRolling(health), "the water ends the roll", 1f);
                CollectionAssert.DoesNotContain(lines, ActionMessageKeys.FireRolledOut, "Someone else put it out");

                napalm.IgniteNearest(health, Body.transform.position + (Vector3.up * 0.3f));
                yield return WaitFor(() => NapalmSubSystem.IsAlight(health.NetworkObject), "they burn again", 1f);
                Assert.IsTrue(resist.RequestResist(), "The last fire doesn't hold the key");
                yield return WaitFor(() => IsRolling(health), "they roll again", 1f);
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
                napalm.ClearFuel();
            }
        }

        // Guards: a shake takes six seconds off a knockdown, which stood a rolling body up in the middle of a roll (PR 2087's review)
        [UnityTest]
        public IEnumerator ShakenWhileRolling_TheyStayDownUntilTheRollEnds()
        {
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            Entity dummy = SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(
                Body.transform.position + (Body.transform.forward * 0.8f), Quaternion.identity);
            yield return Hold(0.5f);
            EmptyHands(Body);
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            Ragdoll ragdoll = dummy.GetComponent<Ragdoll>();
            bool shaken = false;
            System.Action<InteractionNarration> heard = narration => shaken |= narration.Key == HelpTouchRules.ShakeLine;
            InteractionNarration.ServerNarrated += heard;
            try
            {
                napalm.IgniteNearest(health, dummy.transform.position + (Vector3.up * 1.2f));
                yield return WaitFor(() => NapalmSubSystem.IsAlight(health.NetworkObject), "the dummy burns", 1f);
                Assert.IsTrue(FireRoll.ServerBegin(health), "it rolls");
                yield return Hold(0.3f);
                Assert.IsNull(Body.GetComponent<InteractionController>().RunInteractionForTesting(dummy.gameObject,
                    ragdoll.transform.position + (Vector3.up * 0.2f), "HelpTouchInteraction", IntentType.Help));
                bool stayed = true;
                while (IsRolling(health))
                {
                    stayed &= ragdoll.IsKnockedDown;
                    yield return null;
                }

                Assert.IsTrue(shaken, "It was shaken meanwhile");
                Assert.IsTrue(stayed, "and stayed down until the fire was out");
                yield return WaitFor(() => !ragdoll.IsKnockedDown, "then it gets up", 2f);
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
                napalm.ClearFuel();
            }
        }

        // Guards: the alert told a floating player to press C, which does nothing there (PR 2083's review)
        [UnityTest]
        public IEnumerator OnFire_TheAlertNamesTheKey_OnlyWhileItWouldRoll()
        {
            ChangesRoom = true;
            NapalmSubSystem napalm = SubSystems.Get<NapalmSubSystem>();
            GravitySubSystem gravity = SubSystems.Get<GravitySubSystem>();
            HumanHealthController health = Body.GetComponent<HumanHealthController>();
            EntityInvincibility.ClearServer(InstanceFinder.ClientManager.Connection.ClientId);
            EntityInvincibility.LocalPlayerInvincible = false;
            try
            {
                napalm.IgniteNearest(health, Body.transform.position + (Vector3.up * 1.2f));
                yield return WaitFor(() => FireAlert() is { } label && label.StartsWith("On fire - ") && label.EndsWith(" to roll"), "the alert names the key", 2f);
                gravity.ServerSetGravity(false);
                yield return WaitFor(() => FireAlert() == "On fire", "afloat it doesn't", 3f);
                Assert.IsFalse(Body.GetComponent<BodyRestraint>().RequestResist(), "as the key does nothing");
            }
            finally
            {
                gravity.ServerSetGravity(true);
                napalm.ClearFuel();
            }
        }

        private static bool IsRolling(HumanHealthController health) => health.TryGetComponent(out FireRoll roll) && roll.IsRolling;

        /// <summary>What the On fire alert reads while it shows, or null.</summary>
        private static string FireAlert() => SubSystems.Get<MainHudSubSystem>().GetComponent<UIDocument>().rootVisualElement
            .Query<Label>(className: "alert-chip__label").ToList()
            .FirstOrDefault(label => label.text.StartsWith("On fire") && label.parent.resolvedStyle.display == DisplayStyle.Flex)?.text;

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
