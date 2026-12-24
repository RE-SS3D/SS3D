using System.Collections.Generic;
using System.Reflection;
using FishNet.Object;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Undo and redo of the seat poses the viewer's Objects mode edits (<see cref="ViewerSeatEdit"/>): an edit is one step, a run of
    /// the same kind or a held scrub is one, and a step of another seat goes back to that seat.
    /// </summary>
    public class ViewerSeatUndoTests
    {
        private const float Tolerance = 1e-5f;

        private readonly List<GameObject> _spawned = new();
        private ViewerHoldSetup _setup;
        private ViewerSeatEdit _seats;

        [SetUp]
        public void SetUp()
        {
            _setup = new ViewerHoldSetup(Spawn("Viewer").AddComponent<ProceduralAnimationViewer>());
            _seats = _setup.Seats;
            // Set on the picks themselves: opening the tab wakes a body, and there is none here.
            Field<ViewerHoldTarget>(_setup, "_target").Tab = ViewerHoldTab.Objects;
            AddSeat("chair");
            AddSeat("booth");
            _seats.Select(_seats.Seats[0]);
        }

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
        public void Undo_PutsBackThePoseBefore_RedoTheEdit()
        {
            _seats.SetHipsPosition(Vector3.up);
            Assert.IsTrue(_setup.CanUndo);
            Assert.IsFalse(_setup.CanRedo);

            _setup.Undo();
            AssertHips(Vector3.zero);
            Assert.IsFalse(_setup.CanUndo);
            Assert.AreEqual("Undid hips position.", _setup.Status);

            _setup.Redo();
            AssertHips(Vector3.up);
            Assert.IsFalse(_setup.CanRedo);
            Assert.AreEqual("Redid hips position.", _setup.Status);

            _setup.Redo();
            Assert.AreEqual("Nothing to redo.", _setup.Status);
        }

        [Test]
        public void ARunOfOneKind_IsOneStep_AnotherKindIsItsOwn()
        {
            _seats.SetHipsPosition(Vector3.up);
            _seats.SetHipsPosition(Vector3.up * 2f);
            _seats.SetRotation(Quaternion.Euler(0f, 30f, 0f));

            _setup.Undo();
            AssertHips(Vector3.up * 2f);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, _seats.Current.HipsRotation), 0.01f);

            _setup.Undo();
            AssertHips(Vector3.zero);
            Assert.IsFalse(_setup.CanUndo);
        }

        [Test]
        public void AnEditThatChangesNothing_MakesNoStep_AndKeepsRedo()
        {
            _seats.SetHipsPosition(Vector3.up);
            _setup.Undo();

            _seats.SetHipsPosition(Vector3.zero);
            Assert.IsFalse(_setup.CanUndo);
            Assert.IsTrue(_setup.CanRedo);

            _seats.SetHipsPosition(Vector3.right);
            Assert.IsFalse(_setup.CanRedo, "A new edit kept what could be redone.");
        }

        [Test]
        public void HeldScrub_IsOneStep_AndNoneWhenPutBack()
        {
            _seats.SetHipsPosition(Vector3.up);

            _seats.History.Hold();
            _seats.SetHipsPosition(Vector3.up * 2f);
            _seats.SetRotation(Quaternion.Euler(0f, 30f, 0f));
            _seats.History.Release();
            _setup.Undo();
            AssertHips(Vector3.up);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, _seats.Current.HipsRotation), 0.01f);

            _seats.History.Hold();
            _seats.SetHipsPosition(Vector3.up * 3f);
            _seats.SetHipsPosition(Vector3.up);
            _seats.History.Release();
            _setup.Undo();
            AssertHips(Vector3.zero);
            Assert.IsFalse(_setup.CanUndo, "A scrub put back left a step.");
        }

        [Test]
        public void AStepOnAnotherSeat_GoesBackToThatSeat()
        {
            _seats.SetHipsPosition(Vector3.up);
            _seats.Select(_seats.Seats[1]);
            _seats.SetHipsPosition(Vector3.right);

            _setup.Undo();
            Assert.AreEqual("booth", _seats.Selected.PoseId);
            AssertHips(Vector3.zero);

            _setup.Undo();
            Assert.AreEqual("chair", _seats.Selected.PoseId, "Undo did not go back to the seat it changed.");
            AssertHips(Vector3.zero);

            _setup.Redo();
            AssertHips(Vector3.up);
        }

        [Test]
        public void EditsAfterAnUndo_LeaveTheKeptStepsAlone()
        {
            _seats.SetHipsPosition(Vector3.up);
            _setup.Undo();
            _setup.Redo();

            // The pose put back is a copy: writing to it (as a gizmo drag does) must not change what the step holds.
            _seats.Current.HipsPosition = Vector3.forward;
            _setup.Undo();
            _setup.Redo();
            AssertHips(Vector3.up);
        }

        private void AssertHips(Vector3 expected) =>
            Assert.AreEqual(0f, Vector3.Distance(expected, _seats.HipsPosition), Tolerance, $"The hips are at {_seats.HipsPosition}.");

        // A seat with a draft, as opening the tab gives it once the body is there to start the pose from.
        private void AddSeat(string poseId)
        {
            GameObject prefab = Spawn(poseId);
            Field<List<ViewerSeatEdit.Seat>>(_seats, "_seats").Add(new ViewerSeatEdit.Seat(prefab, new TestSeat(prefab.transform, poseId)));
            Field<Dictionary<string, ViewerSeatPose>>(_seats, "_drafts")[poseId] =
                new ViewerSeatPose(new[] { "spine" }, new[] { Quaternion.identity }, Vector3.zero, Quaternion.identity);
        }

        private static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(owner);

        private GameObject Spawn(string name)
        {
            GameObject go = new(name);
            _spawned.Add(go);
            return go;
        }

        private sealed class TestSeat : ISeat
        {
            internal TestSeat(Transform spot, string poseId)
            {
                SitTransform = spot;
                PoseId = poseId;
            }

            public bool Exists => true;

            public SeatPhase Phase => default;

            public GameObject Sitter => null;

            public Transform SitTransform { get; }

            public Transform Turns => SitTransform;

            public bool Rolls => false;

            public bool Spins => false;

            public string PoseId { get; }

            public Vector3 HipsPosition => SitTransform.position;

            public Quaternion Facing => SitTransform.rotation;

            public void ServerOccupy(NetworkObject body)
            {
            }

            public void ServerSetPhase(SeatPhase phase)
            {
            }

            public void ServerRelease()
            {
            }
        }
    }
}
