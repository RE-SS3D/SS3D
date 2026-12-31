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
        private ViewerWorkbench _bench;
        private ViewerSeatEdit _seats;

        [SetUp]
        public void SetUp()
        {
            _bench = new ViewerWorkbench(Spawn("Viewer").AddComponent<ProceduralAnimationViewer>());
            _seats = _bench.Seats;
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
            Assert.IsTrue(_seats.CanUndo);
            Assert.IsFalse(_seats.CanRedo);

            _seats.Undo();
            AssertHips(Vector3.zero);
            Assert.IsFalse(_seats.CanUndo);
            Assert.AreEqual("Undid hips position.", _bench.Status);

            _seats.Redo();
            AssertHips(Vector3.up);
            Assert.IsFalse(_seats.CanRedo);
            Assert.AreEqual("Redid hips position.", _bench.Status);

            _seats.Redo();
            Assert.AreEqual("Nothing to redo.", _bench.Status);
        }

        [Test]
        public void ARunOfOneKind_IsOneStep_AnotherKindIsItsOwn()
        {
            _seats.SetHipsPosition(Vector3.up);
            _seats.SetHipsPosition(Vector3.up * 2f);
            _seats.SetRotation(Quaternion.Euler(0f, 30f, 0f));

            _seats.Undo();
            AssertHips(Vector3.up * 2f);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, _seats.Current.HipsRotation), 0.01f);

            _seats.Undo();
            AssertHips(Vector3.zero);
            Assert.IsFalse(_seats.CanUndo);
        }

        [Test]
        public void AnEditThatChangesNothing_MakesNoStep_AndKeepsRedo()
        {
            _seats.SetHipsPosition(Vector3.up);
            _seats.Undo();

            _seats.SetHipsPosition(Vector3.zero);
            Assert.IsFalse(_seats.CanUndo);
            Assert.IsTrue(_seats.CanRedo);

            _seats.SetHipsPosition(Vector3.right);
            Assert.IsFalse(_seats.CanRedo, "A new edit kept what could be redone.");
        }

        [Test]
        public void HeldScrub_IsOneStep_AndNoneWhenPutBack()
        {
            _seats.SetHipsPosition(Vector3.up);

            _seats.History.Hold();
            _seats.SetHipsPosition(Vector3.up * 2f);
            _seats.SetRotation(Quaternion.Euler(0f, 30f, 0f));
            _seats.History.Release();
            _seats.Undo();
            AssertHips(Vector3.up);
            Assert.AreEqual(0f, Quaternion.Angle(Quaternion.identity, _seats.Current.HipsRotation), 0.01f);

            _seats.History.Hold();
            _seats.SetHipsPosition(Vector3.up * 3f);
            _seats.SetHipsPosition(Vector3.up);
            _seats.History.Release();
            _seats.Undo();
            AssertHips(Vector3.zero);
            Assert.IsFalse(_seats.CanUndo, "A scrub put back left a step.");
        }

        [Test]
        public void AStepOnAnotherSeat_GoesBackToThatSeat()
        {
            _seats.SetHipsPosition(Vector3.up);
            _seats.Select(_seats.Seats[1]);
            _seats.SetHipsPosition(Vector3.right);

            _seats.Undo();
            Assert.AreEqual("booth", _seats.Selected.PoseId);
            AssertHips(Vector3.zero);

            _seats.Undo();
            Assert.AreEqual("chair", _seats.Selected.PoseId, "Undo did not go back to the seat it changed.");
            AssertHips(Vector3.zero);

            _seats.Redo();
            AssertHips(Vector3.up);
        }

        [Test]
        public void EditsAfterAnUndo_LeaveTheKeptStepsAlone()
        {
            _seats.SetHipsPosition(Vector3.up);
            _seats.Undo();
            _seats.Redo();

            // The pose put back is a copy: writing to it (as a gizmo drag does) must not change what the step holds.
            _seats.Current.HipsPosition = Vector3.forward;
            _seats.Undo();
            _seats.Redo();
            AssertHips(Vector3.up);
        }

        [Test]
        public void AnotherSeatPickedMidDrag_TheMoveIsAStepOfTheFirst()
        {
            _seats.DragStep.Press();
            _seats.DragStep.Track(true);
            _seats.Current.HipsPosition = Vector3.up;

            _seats.Select(_seats.Seats[1]);
            _seats.DragStep.Track(false);
            _seats.Undo();
            Assert.AreEqual("chair", _seats.Selected.PoseId);
            AssertHips(Vector3.zero);

            _seats.Redo();
            Assert.AreEqual("chair", _seats.Selected.PoseId);
            AssertHips(Vector3.up);
        }

        private void AssertHips(Vector3 expected) =>
            Assert.AreEqual(0f, Vector3.Distance(expected, _seats.HipsPosition), Tolerance, $"The hips are at {_seats.HipsPosition}.");

        // A seat with a draft, as opening the tab gives it once the body is there to start the pose from.
        private void AddSeat(string poseId)
        {
            GameObject prefab = Spawn(poseId);
            Field<List<ViewerSeatEdit.Seat>>(_seats, "_seats").Add(new ViewerSeatEdit.Seat(prefab, new TestSeat(prefab.transform, poseId)));
            _seats.Drafts.Put(poseId, new ViewerSeatPose(new[] { "spine" }, new[] { Quaternion.identity }, Vector3.zero, Quaternion.identity));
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

            public Vector3 RootPosition => SitTransform.position;

            public bool ComesAlong => false;

            public Transform Turns => SitTransform;

            public bool Rolls => false;

            public bool Spins => false;

            public string PoseId { get; }

            public Vector3 HipsPosition => SitTransform.position;

            public Quaternion Facing => SitTransform.rotation;

            public Vector3[] ExitSpots(Vector3 spot) => new[] { spot };

            public bool TryGetHandles(out Vector3 pivot, out Quaternion turned)
            {
                pivot = default;
                turned = Quaternion.identity;
                return false;
            }

            public bool TryGetAimArc(out AimArc arc)
            {
                arc = default;
                return false;
            }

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
