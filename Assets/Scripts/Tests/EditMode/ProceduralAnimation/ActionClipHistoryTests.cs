using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The clip editor's history and key ids (Documents/plans/action-clip-editor.plan.md, Editor rework 1): an edit is one undo
    /// step only when it changed the clip, a click never empties redo, undo brings the view back with the clip, a cancelled drag
    /// leaves nothing, and a key keeps its id through edits and undo.
    /// </summary>
    public class ActionClipHistoryTests
    {
        [Test]
        public void Edit_ThatChangesNothing_MakesNoStep_AndKeepsRedo()
        {
            ActionClip clip = MakeClip();
            ViewerClipHistory history = new(Json(clip));
            Change(history, clip, 0.2f, () => Keys(clip)[1].Point = Vector3.one);
            Assert.IsTrue(history.TryUndo(State(clip, 0.5f), out ViewerClipState restore));
            JsonUtility.FromJsonOverwrite(restore.Clip, clip);
            Assert.IsTrue(history.CanRedo);

            // A click on a key: an edit opened and closed with the clip as it was.
            history.Begin(State(clip, 0.2f), "a key's move");
            Assert.IsFalse(history.End(() => Json(clip)), "A click made an undo step.");
            Assert.IsTrue(history.CanRedo, "A click emptied the redo.");
            Assert.AreEqual(0, history.UndoCount);
        }

        [Test]
        public void Undo_PutsBackTheClipAndTheView_RedoTheEdit()
        {
            ActionClip clip = MakeClip();
            ViewerClipHistory history = new(Json(clip));
            string before = Json(clip);
            Change(history, clip, 0.2f, () => clip.MoveKey(Path(clip), 1, 0.3f, 0.01f));
            string after = Json(clip);

            Assert.IsTrue(history.TryUndo(State(clip, 0.3f), out ViewerClipState undo));
            Assert.AreEqual(before, undo.Clip);
            Assert.AreEqual(0.2f, undo.View.Time, 1e-6f, "Undo did not bring the playhead back to where the edit began.");
            Assert.AreEqual("a key's time", undo.Label);

            Assert.IsTrue(history.TryRedo(State(clip, 0.2f), out ViewerClipState redo));
            Assert.AreEqual(after, redo.Clip);
            Assert.AreEqual(0.3f, redo.View.Time, 1e-6f);
        }

        [Test]
        public void EditsInsideAnOpenEdit_AreOneStep()
        {
            ActionClip clip = MakeClip();
            ViewerClipHistory history = new(Json(clip));
            history.Begin(State(clip, 0f), "a drag");
            history.Begin(State(clip, 0f), "inner");
            Keys(clip)[1].Point = Vector3.up;
            Assert.IsFalse(history.End(() => Json(clip)), "The inner edit closed the outer one.");
            Assert.IsTrue(history.Open);
            Assert.IsFalse(history.CanUndo, "Undo is offered while an edit is open.");
            Keys(clip)[2].Point = Vector3.up;
            Assert.IsTrue(history.End(() => Json(clip)));
            Assert.AreEqual(1, history.UndoCount);
        }

        [Test]
        public void Cancel_GivesTheStateBefore_AndMakesNoStep()
        {
            ActionClip clip = MakeClip();
            string before = Json(clip);
            ViewerClipHistory history = new(before);
            history.Begin(State(clip, 0.4f), "a move");
            Keys(clip)[1].Point = Vector3.one * 3f;
            ViewerClipState restore = history.Cancel();
            Assert.AreEqual(before, restore.Clip);
            Assert.AreEqual(0.4f, restore.View.Time, 1e-6f);
            Assert.IsFalse(history.Open);
            Assert.AreEqual(0, history.UndoCount);
        }

        [Test]
        public void UndoBackToTheSavedClip_IsSavedAgain()
        {
            ActionClip clip = MakeClip();
            ViewerClipHistory history = new(Json(clip));
            Change(history, clip, 0f, () => Keys(clip)[1].Point = Vector3.one);
            Assert.IsFalse(history.IsSaved(Json(clip)));
            Assert.IsTrue(history.TryUndo(State(clip, 0f), out ViewerClipState restore));
            Assert.IsTrue(history.IsSaved(restore.Clip), "Undoing to the saved clip still reads as unsaved.");
        }

        [Test]
        public void Json_RoundTrip_KeepsTheClip_AndItsKeyIds()
        {
            ActionClip clip = MakeClip();
            clip.AddSpeedPoint(0.2f, 2f);
            string json = Json(clip);
            ActionClip read = new("Test", null);
            JsonUtility.FromJsonOverwrite(json, read);
            Assert.AreEqual(json, Json(read), "A clip read back from JSON writes different JSON.");
            for (int i = 0; i < Keys(clip).Count; i++)
            {
                Assert.AreEqual(Keys(clip)[i].Id, Keys(read)[i].Id);
            }
        }

        [Test]
        public void KeyIds_AreUnique_KeptByEdits_AndNeverGivenTwice()
        {
            ActionClip clip = MakeClip();
            HashSet<int> ids = new();
            foreach (ActionClipKey key in clip.AllKeys())
            {
                Assert.Greater(key.Id, 0);
                Assert.IsTrue(ids.Add(key.Id), "Two keys share an id.");
            }

            int movedId = Keys(clip)[1].Id;
            clip.MoveKey(Path(clip), 1, 0.15f, 0.01f);
            Assert.AreEqual(1, Path(clip).IndexOfKey(movedId), "Moving a key changed its id.");

            int lastId = Keys(clip)[Keys(clip).Count - 1].Id;
            Assert.IsTrue(clip.RemoveKey(Path(clip), Keys(clip).Count - 1));
            ActionClipKey added = new() { Time = 0.6f };
            added.Id = movedId;
            clip.InsertKey(Path(clip), added);
            Assert.AreNotEqual(movedId, added.Id, "An inserted key kept an id another key has.");
            Assert.AreNotEqual(lastId, added.Id, "A removed key's id was given again.");
            Assert.AreEqual(Keys(clip)[1].Id, Keys(clip.Clone())[1].Id, "A clone changed the ids.");
        }

        [Test]
        public void EnsureKeyIds_GivesKeysWithoutIds_OrSharingOne_NewOnes()
        {
            ActionClip clip = MakeClip();
            Keys(clip)[0].Id = 0;
            Keys(clip)[2].Id = Keys(clip)[1].Id;
            clip.EnsureKeyIds();
            HashSet<int> ids = new();
            foreach (ActionClipKey key in clip.AllKeys())
            {
                Assert.Greater(key.Id, 0);
                Assert.IsTrue(ids.Add(key.Id), "Two keys still share an id.");
            }
        }

        private static void Change(ViewerClipHistory history, ActionClip clip, float time, System.Action edit)
        {
            history.Begin(State(clip, time), "a key's time");
            edit();
            clip.Touch();
            Assert.IsTrue(history.End(() => Json(clip)), "An edit that changed the clip made no step.");
        }

        private static ViewerClipState State(ActionClip clip, float time) =>
            new(Json(clip), new ViewerClipView { Time = time });

        private static string Json(ActionClip clip) => JsonUtility.ToJson(clip);

        private static ActionClip MakeClip() => new("Test", new[]
        {
            ActionClipArm.FromPoses(false, new[] { "hand_r" }, new[] { Pose(0f), Pose(0.1f), Pose(0.4f), Pose(1f) }, Vector3.zero, Vector3.forward),
        });

        private static ActionClipPose Pose(float time) => new() { Time = time, Rotations = new[] { Quaternion.identity } };

        private static ActionClipTrack Path(ActionClip clip) => clip.Arm.Track(ActionClipChannel.Path);

        private static List<ActionClipKey> Keys(ActionClip clip) => Path(clip).Keys;
    }
}
