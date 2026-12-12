using System.Collections;
using System.Linq;
using FishNet.Serializing;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Furniture;
using SS3D.Systems.Inventory.Items;
using SS3D.UI.AdminInspector;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: an admin opens the inspector on the room's airlock, edits its close delay from All fields through the real setter, sees
    // the row marked and logged, and undoes it; on an item, Duplicate spawns a copy and Delete despawns it, which closes the session
    // with "no longer there"; the panel draws what arrives when a screen is there (Documents/architecture/2026-12_admin-inspector.md,
    // AdminInspectorSubSystem, AdminInspectorUiSubSystem) · Not cheaper because: needs the hub's RPCs and TargetRpcs, the 4 Hz push and
    // spawned networked objects in a live round
    [Category(TestCategories.Scenarios)]
    public class AdminInspectorScenarios : ScenarioFixture
    {
        private static AdminInspectorSubSystem Inspector => SubSystems.Get<AdminInspectorSubSystem>();

        [UnityTest]
        public IEnumerator Airlock_EditCloseDelayFromAllFields_ThenUndo()
        {
            AirLockOpener door = Object.FindObjectsByType<AirLockOpener>(FindObjectsSortMode.None).FirstOrDefault();
            Assert.IsNotNull(door, "The scenario room has an airlock");
            InspectTarget target = InspectTarget.ForObject(AdminInspectorSubSystem.RootOf(door.NetworkObject).ObjectId);
            // Other scenarios this round may have changed the same airlock: count only this one's lines.
            int earlier = Inspector.Engine.Log.For(target.LogKey).Count;

            AdminInspectorUiSubSystem panel = SubSystems.GetOrNull<AdminInspectorUiSubSystem>();
            if (panel != null)
            {
                panel.Open(target, new Vector2(Screen.width * 0.4f, Screen.height * 0.6f));
            }
            else
            {
                Inspector.Open(target);
            }

            yield return WaitFor(() => Inspector.HasCurrent && Inspector.Current.Target.Equals(target), "the server sends the airlock");
            Assert.IsNotEmpty(Inspector.Current.Sections, "Overview has sections");

            Inspector.SetTab(InspectTab.Fields);
            yield return WaitFor(() => Inspector.Current.Tab == InspectTab.Fields, "All fields arrives");
            Assert.Greater(Inspector.Current.FieldCount, 0, "All fields counts the fields");
            InspectRow delay = DelayRow();
            Assert.IsTrue((delay.Flags & InspectRowFlags.Editable) != 0, "The close delay is marked [AdminEditable]");
            string before = delay.Value;

            Inspector.Edit(delay.Key, InspectValue.Of(12.5f));
            yield return WaitFor(() => DelayRow().Value == "12.5", "the edit goes through the setter and comes back");
            InspectRow edited = DelayRow();
            Assert.IsTrue((edited.Flags & InspectRowFlags.Edited) != 0, "The row is marked edited");
            Assert.AreNotEqual(0, edited.UndoId, "with the log line its undo reverses");

            Inspector.Edit(delay.Key, InspectValue.Of(9999f));
            yield return WaitFor(() => DelayRow().Value == "60", "a value past the bounds is clamped to them");

            Inspector.Undo(DelayRow().UndoId);
            yield return WaitFor(() => DelayRow().Value == "12.5", "undo puts back the value before the last edit");
            Inspector.Undo(DelayRow().UndoId);
            yield return WaitFor(() => DelayRow().Value == before && (DelayRow().Flags & InspectRowFlags.Edited) == 0,
                "a second undo puts back the first value and clears the mark");

            Inspector.SetTab(InspectTab.Log);
            yield return WaitFor(() => Inspector.Current.Tab == InspectTab.Log, "the Log tab arrives");
            Assert.AreEqual(earlier + 4, Inspector.Current.LogCount, "Two edits and two undos");
            Assert.IsTrue(Inspector.Current.Log.Take(4).Count(line => line.Text.StartsWith("Undid")) == 2, "Both undos are logged");

            if (panel != null)
            {
                yield return WaitFor(() => panel.View.Tab == InspectTab.Log, "the panel follows the tab");
                panel.Close();
                Assert.IsFalse(panel.IsOpen);
            }
            else
            {
                Inspector.Close();
            }
        }

        [UnityTest]
        public IEnumerator Item_DuplicateThenDelete_ClosesTheSession()
        {
            Vector3 spot = Body.transform.position + Body.transform.forward * 1.5f;
            Item crowbar = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.Crowbar, spot, 0f);
            yield return WaitFor(() => crowbar.NetworkObject.IsClientInitialized, "the crowbar spawns");
            InspectTarget target = InspectTarget.ForObject(crowbar.NetworkObject.ObjectId);

            Inspector.Open(target);
            yield return WaitFor(() => Inspector.HasCurrent && Inspector.Current.Target.Equals(target), "the server sends the crowbar");
            Assert.AreEqual(crowbar.Name, Inspector.Current.Name);

            int crowbars = Crowbars();
            Inspector.Edit(ItemInspectorKind.DuplicateKey, default);
            yield return WaitFor(() => Crowbars() == crowbars + 1, "Duplicate spawns a copy beside it");

            string closed = null;
            void OnClosed(string reason) => closed = reason;
            Inspector.SessionClosed += OnClosed;
            try
            {
                Inspector.Edit(ItemInspectorKind.DeleteKey, default);
                yield return WaitFor(() => crowbar == null || !crowbar.NetworkObject.IsSpawned, "Delete despawns it");
                yield return WaitFor(() => closed != null, "the session ends");
                StringAssert.EndsWith("is no longer there", closed);
                Assert.IsFalse(Inspector.HasCurrent);
            }
            finally
            {
                Inspector.SessionClosed -= OnClosed;
            }
        }

        // The plan's payload risk: a body has the most components, so its All fields tab is the largest snapshot. The caps
        // (60 rows a component, 400 a target) keep it under 16 KB; if this fails, lower them (InspectorFieldReader).
        [UnityTest]
        public IEnumerator Body_AllFieldsSnapshot_StaysUnderSixteenKilobytes()
        {
            InspectTarget target = InspectTarget.ForObject(AdminInspectorSubSystem.RootOf(HostEntity.NetworkObject).ObjectId);
            foreach (InspectTab tab in new[] { InspectTab.Overview, InspectTab.Fields })
            {
                Assert.IsTrue(Inspector.TryDescribe(target, tab, "scenario", out InspectSnapshot snapshot), "The body resolves");
                PooledWriter writer = WriterPool.Retrieve();
                writer.Write(snapshot);
                int bytes = writer.Length;
                writer.Store();
                int rows = snapshot.Sections.Sum(section => section.Rows?.Length ?? 0);
                Debug.Log($"[AdminInspector] body {tab}: {bytes} bytes, {snapshot.Sections.Length} sections, {rows} rows, {snapshot.FieldCount} fields");
                Assert.Less(bytes, 16 * 1024, $"The body's {tab} snapshot is {bytes} bytes");
            }

            yield break;
        }

        private static InspectRow DelayRow() =>
            Inspector.Current.Sections.SelectMany(s => s.Rows ?? new InspectRow[0]).FirstOrDefault(r => r.Label == "_autoCloseDelay");

        private static int Crowbars() =>
            Object.FindObjectsByType<Item>(FindObjectsSortMode.None).Count(item => item.Asset != null && item.Asset.Id == Items.Crowbar && item.NetworkObject.IsSpawned);
    }
}
