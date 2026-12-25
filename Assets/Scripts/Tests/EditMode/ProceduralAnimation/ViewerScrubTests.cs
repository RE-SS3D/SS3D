using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// A number's scrub (<see cref="ViewerScrub"/>): a pixel of drag is one step of the precision the number is shown at, and a
    /// scrub held on the Item holds history (<see cref="ViewerUndo{T}.Hold"/>) is one undo step, none when it was put back or
    /// cancelled.
    /// </summary>
    public class ViewerScrubTests
    {
        private const float Tolerance = 1e-5f;

        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                Object.DestroyImmediate(go);
            }

            _spawned.Clear();
        }

        [Test]
        public void Scrub_MovesAStepAPixel_AtThePrecisionShown()
        {
            Assert.AreEqual(0.001f, ViewerScrub.StepOf("0.000"), Tolerance);
            Assert.AreEqual(0.1f, ViewerScrub.StepOf("0.0"), Tolerance);
            Assert.AreEqual(1f, ViewerScrub.StepOf("0"), Tolerance);
            Assert.AreEqual(1f, ViewerScrub.StepOf(null), Tolerance);

            Assert.AreEqual(0.325f, ViewerScrub.Scrubbed(0.3f, 25f, 0.001f), Tolerance, "25 pixels did not move 25 steps.");
            Assert.AreEqual(0.28f, ViewerScrub.Scrubbed(0.3f, -2.4f, 0.01f), Tolerance, "A part of a step was not rounded to the nearest.");
            Assert.AreEqual(0.3f, ViewerScrub.Scrubbed(0.3001f, 0f, 0.01f), Tolerance, "The number was not shown at its precision.");
        }

        [Test]
        public void HeldScrub_IsOneUndoStep_AndNoneWhenPutBack()
        {
            ViewerHoldEdit edit = CreateEdit();
            ViewerUndo<ViewerHoldSnapshot> history = new();
            Grip(edit, history, 0.1f, "grip", 0f, false);
            Assert.AreEqual(1, history.UndoCount);

            // Steps of any kind and pace while held are one, and never join the step before the scrub.
            history.Hold();
            Grip(edit, history, 0.2f, "grip", 0.1f, true);
            Grip(edit, history, 0.3f, "nudge", 5f, false);
            history.Release();
            Assert.AreEqual(2, history.UndoCount, "A held scrub was not one step of its own.");
            Assert.IsTrue(history.TryUndo(out ViewerHoldSnapshot restore, out _));
            edit.Restore(restore.State);
            Assert.AreEqual(0.1f, edit.GripOf(false).Position.x, Tolerance, "Undoing the scrub did not put back where it began.");
            Assert.IsTrue(history.TryRedo(out restore, out _));
            edit.Restore(restore.State);

            // A scrub put back where it began (Esc) leaves no step.
            history.Hold();
            Grip(edit, history, 0.6f, "grip", 6f, false);
            Grip(edit, history, 0.3f, "grip", 6.1f, false);
            history.Release();
            Assert.AreEqual(2, history.UndoCount, "A scrub put back left a step.");

            // Esc on a scrub gives the state it began from and leaves no step.
            history.Hold();
            Assert.IsTrue(history.TryCancelHold(out ViewerHoldSnapshot nothing), "A held scrub could not be cancelled.");
            Assert.IsNull(nothing, "A scrub that changed nothing had something to put back.");
            Grip(edit, history, 0.7f, "grip", 7f, false);
            Grip(edit, history, 0.8f, "grip", 7.1f, false);
            Assert.IsTrue(history.TryCancelHold(out ViewerHoldSnapshot start));
            edit.Restore(start.State);
            history.Release();
            Assert.AreEqual(0.3f, edit.GripOf(false).Position.x, Tolerance, "Cancelling did not give where the scrub began.");
            Assert.AreEqual(2, history.UndoCount, "A cancelled scrub left a step.");
            Assert.IsFalse(history.TryCancelHold(out _), "Steps no longer held could be cancelled.");
        }

        private static void Grip(ViewerHoldEdit edit, ViewerUndo<ViewerHoldSnapshot> history, float x, string label, float now, bool join)
        {
            ViewerHoldSnapshot before = Snap(edit);
            edit.SetGrip(false, new ItemGrip(new Vector3(x, 0f, 0f), Quaternion.identity));
            history.Push(label, before, Snap(edit), now, join);
        }

        private static ViewerHoldSnapshot Snap(ViewerHoldEdit edit) => new(edit, edit.Capture(), HoldStyle.None, null);

        private ViewerHoldEdit CreateEdit()
        {
            GameObject go = new("ScrubItem");
            _spawned.Add(go);
            Item item = go.AddComponent<Item>();
            item.Init("ScrubItem", 1f, new List<Trait>());
            return new ViewerHoldEdit(go);
        }
    }
}
