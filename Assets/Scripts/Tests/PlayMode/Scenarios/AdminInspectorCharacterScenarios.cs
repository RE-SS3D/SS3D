using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Roles;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the admin inspector's Character kind edits a body through its domain calls: brute and burn totals (a rise is a
    // chest hit, a fall heals every zone by the same share), toxin and blood, Heal all, godmode making the health rows read
    // only, State Dead killing it for good; on the host, Job reassigns the role, Dress as puts on a job's clothes, Strip
    // empties every slot; Bring here moves a standing body beside the admin (Documents/architecture/2026-12_admin-inspector.md
    // Phase 3, CharacterInspectorKind, HealthAdmin) · Not cheaper because: needs spawned bodies with health, inventory, roles
    // and the server's body mover in a live round
    [Category(TestCategories.Scenarios)]
    public class AdminInspectorCharacterScenarios : ScenarioFixture
    {
        private const string Admin = "scenario";

        private static AdminInspectorSubSystem Inspector => SubSystems.Get<AdminInspectorSubSystem>();

        [UnityTest]
        public IEnumerator Dummy_HealthRows_SetTotalsPoolsAndHeal()
        {
            Entity dummy = SpawnDummy();
            yield return WaitFor(() => dummy.NetworkObject.IsClientInitialized, "the dummy spawns");
            HumanHealthController health = dummy.GetComponent<HumanHealthController>();
            InspectSubject subject = Resolve(dummy);

            Assert.AreEqual("Alive", Describe(subject).Status, "The header shows the body alive");
            Edit(subject, CharacterInspectorKind.StripKey, default);
            Assert.IsTrue(dummy.GetComponent<HumanInventory>().Containers.All(container => container.Empty), "Strip empties every slot");

            Edit(subject, CharacterInspectorKind.BruteKey, InspectValue.Of(40f));
            Assert.AreEqual(40f, HealthAdmin.Total(health, burn: false), 0.01f, "Raising brute on a bare body adds it all");
            Assert.AreEqual(40f, health.DebugDetail.Chest.Brute, 0.01f, "to the chest");
            Edit(subject, CharacterInspectorKind.BruteKey, InspectValue.Of(10f));
            Assert.AreEqual(10f, HealthAdmin.Total(health, burn: false), 0.01f, "Lowering brute heals down to the total");

            Edit(subject, CharacterInspectorKind.BurnKey, InspectValue.Of(25f));
            Assert.AreEqual(25f, HealthAdmin.Total(health, burn: true), 0.01f, "Burn is set the same way");
            Edit(subject, CharacterInspectorKind.ToxinKey, InspectValue.Of(50f));
            Assert.AreEqual(0.5f, health.Snapshot.Pools.ToxinConcentration, 0.001f, "Toxin is a percent of the level a body dies of");
            Edit(subject, CharacterInspectorKind.BloodKey, InspectValue.Of(80f));
            Assert.AreEqual(0.8f, health.Snapshot.Pools.BloodVolumeRatio, 0.001f, "Blood is a percent of a full volume");

            Edit(subject, CharacterInspectorKind.HealKey, default);
            Assert.AreEqual(0f, HealthAdmin.Total(health, burn: false) + HealthAdmin.Total(health, burn: true), 0.01f, "Heal all clears the damage");
            Assert.AreEqual(1f, health.Snapshot.Pools.BloodVolumeRatio, 0.001f, "and refills the blood");

            Edit(subject, CharacterInspectorKind.GodmodeKey, InspectValue.Of(true));
            InspectRow brute = Row(Describe(subject), "Brute");
            Assert.AreEqual(InspectRowType.Text, brute.Type, "Under godmode the damage rows only read");
            Assert.AreEqual("Godmode is on", brute.Hint);
            Assert.IsFalse(Inspector.Engine.TryEdit(subject, CharacterInspectorKind.BruteKey, InspectValue.Of(40f), out InspectRefusal refusal, out _),
                "and an edit of them is refused");
            Assert.AreEqual(InspectRefusal.NoSuchRow, refusal);
            Edit(subject, CharacterInspectorKind.GodmodeKey, InspectValue.Of(false));
            Assert.AreEqual(InspectRowType.Number, Row(Describe(subject), "Brute").Type, "Godmode off makes them editable again");
        }

        [UnityTest]
        public IEnumerator Dummy_StateDead_KillsAndReadsOnly()
        {
            Entity dummy = SpawnDummy();
            yield return WaitFor(() => dummy.NetworkObject.IsClientInitialized, "the dummy spawns");
            InspectSubject subject = Resolve(dummy);

            Edit(subject, CharacterInspectorKind.StateKey, InspectValue.Of(1));
            Assert.AreEqual(HealthState.Dead, dummy.GetComponent<HumanHealthController>().Snapshot.State, "State Dead kills the body");

            InspectSnapshot snapshot = Describe(subject);
            Assert.AreEqual("Dead", snapshot.Status);
            InspectRow state = Row(snapshot, "State");
            Assert.AreEqual(InspectRowType.Text, state.Type, "A dead body's state only reads: it can't be revived yet");
            Assert.IsTrue((Row(snapshot, "Heal all").Flags & InspectRowFlags.Disabled) != 0, "Heal all is off for the dead");
            Assert.AreEqual(0, Inspector.ActionLog.EditedEntryId(subject.Target.LogKey, CharacterInspectorKind.StateKey),
                "A kill can't be undone from the panel");
        }

        [UnityTest]
        public IEnumerator Host_JobDressAsAndOwnBody()
        {
            RoleSubSystem roles = SubSystems.Get<RoleSubSystem>();
            Assert.IsTrue(roles.TryGetRole(Host, out RoleData before), "The host has a job");
            string[] jobs = roles.Jobs.Select(job => job.Name).ToArray();
            int other = System.Array.FindIndex(jobs, job => job != before.Name);
            Assert.GreaterOrEqual(other, 0, "There is another job to move to");

            InspectSubject subject = Resolve(Body, Body.Owner);
            InspectSnapshot snapshot = Describe(subject);
            Assert.AreEqual(before.Name, Row(snapshot, "Job").Options[int.Parse(Row(snapshot, "Job").Value)], "Job shows the host's job");
            Assert.IsTrue((Row(snapshot, "Take control").Flags & InspectRowFlags.Disabled) != 0, "An admin can't take their own body");
            Assert.AreEqual("That's you", Row(snapshot, "Bring here").Hint);

            Edit(subject, CharacterInspectorKind.JobKey, InspectValue.Of(other));
            Assert.IsTrue(roles.TryGetRole(Host, out RoleData after) && after.Name == jobs[other], "Job reassigns the role");
            Assert.IsTrue(roles.Manifest.Any(entry => entry.Job == jobs[other]), "and the crew manifest");

            Edit(subject, CharacterInspectorKind.DressKey, InspectValue.Of(other));
            yield return null;
            HumanInventory inventory = Body.GetComponent<HumanInventory>();
            Assert.IsTrue(inventory.Containers.Any(container => container.ContainerType == ContainerType.Jumpsuit && !container.Empty),
                "Dress as puts on the job's jumpsuit");
        }

        [UnityTest]
        public IEnumerator Dummy_BringHere_MovesItBesideTheAdmin()
        {
            Entity dummy = SpawnDummy();
            yield return WaitFor(() => dummy.NetworkObject.IsClientInitialized, "the dummy spawns");
            yield return Hold(0.5f);
            float before = Vector3.Distance(dummy.transform.position, Body.transform.position);

            Edit(Resolve(dummy, Body.Owner), CharacterInspectorKind.BringKey, default);
            yield return Hold(0.3f);
            float after = Vector3.Distance(dummy.transform.position, Body.transform.position);
            Assert.Less(after, Mathf.Min(before, 2f), $"Bring here puts the dummy beside the admin (was {before:0.0} m away, now {after:0.0} m)");
        }

        /// <summary>A combat dummy in the main room's corner farthest from the host's body.</summary>
        private Entity SpawnDummy()
        {
            RectInt room = ScenarioAtmos.MainRoom;
            Vector3 body = Body.transform.position;
            Vector3 spawn = new[]
                {
                    new Vector3(room.xMin, body.y, room.yMin), new Vector3(room.xMax - 1, body.y, room.yMin),
                    new Vector3(room.xMin, body.y, room.yMax - 1), new Vector3(room.xMax - 1, body.y, room.yMax - 1),
                }
                .OrderByDescending(corner => Vector3.Distance(corner, body)).First();
            return SubSystems.Get<EntitySubSystem>().ServerSpawnCombatDummy(spawn, Quaternion.identity);
        }

        private static InspectSubject Resolve(Entity body, FishNet.Connection.NetworkConnection connection = null)
        {
            InspectTarget target = InspectTarget.ForObject(AdminInspectorSubSystem.RootOf(body.NetworkObject).ObjectId);
            Assert.IsTrue(Inspector.TryResolve(target, Admin, out InspectSubject subject, connection), "The body resolves");
            return subject;
        }

        private static InspectSnapshot Describe(InspectSubject subject) => Inspector.Engine.Snapshot(subject, InspectTab.Overview);

        private static void Edit(InspectSubject subject, string key, InspectValue value)
        {
            Assert.IsTrue(Inspector.Engine.TryEdit(subject, key, value, out InspectRefusal refusal, out string detail),
                $"{key} goes through ({refusal}: {detail})");
        }

        private static InspectRow Row(InspectSnapshot snapshot, string label)
        {
            // The footer's buttons (Bring here) count too.
            InspectRow row = snapshot.Sections.SelectMany(section => section.Rows).Concat(snapshot.Foot ?? new InspectRow[0]).FirstOrDefault(r => r.Label == label);
            Assert.IsNotNull(row.Label, $"The snapshot has a {label} row");
            return row;
        }
    }
}
