using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The seat poses (catalog U23): the library the game's seated body reads by pose id (<see cref="SeatPoseLibrary"/>), and the
    /// viewer's Objects tab draft that saves into it (<see cref="ViewerSeatPose"/>).
    /// </summary>
    public sealed class SeatPoseLibraryTests
    {
        private static readonly string[] Names = { "spine", "thigh_l" };

        [Test]
        public void SavingAPoseIdReplacesItsEntryAndLeavesOthers()
        {
            SeatPoseLibrary library = ScriptableObject.CreateInstance<SeatPoseLibrary>();
            try
            {
                library.SetPose(Pose("Chair", 10f).ToKeyPose("Chair"));
                library.SetPose(Pose("OfficeChair", 20f).ToKeyPose("OfficeChair"));
                library.SetPose(Pose("Chair", 30f).ToKeyPose("Chair"));

                Assert.AreEqual(2, library.Poses.Count);
                Assert.IsTrue(library.TryGet("Chair", out HumanoidKeyPose chair));
                Assert.AreEqual(30f, Quaternion.Angle(Quaternion.identity, chair.GetLocalRotation(1)), 0.01f);
                Assert.IsFalse(library.TryGet("Booth", out _), "an id with nothing saved sits procedurally");
                Assert.IsFalse(library.TryGet(null, out _));

                Assert.IsTrue(library.Remove("Chair"));
                Assert.IsFalse(library.TryGet("Chair", out _));
            }
            finally
            {
                Object.DestroyImmediate(library);
            }
        }

        [Test]
        public void DraftRoundTripsThroughTheSavedPose()
        {
            ViewerSeatPose draft = Pose("Chair", 45f);
            draft.HipsPosition = new Vector3(0.01f, 0.09f, -0.02f);
            ViewerSeatPose back = ViewerSeatPose.From(draft.ToKeyPose("Chair"), Pose("Chair", 0f));

            Assert.IsTrue(back.Same(draft));
        }

        [Test]
        public void SavedPoseMissingABoneKeepsTheStartingPosesRotation()
        {
            HumanoidKeyPose saved = new("Chair", Vector3.zero, Quaternion.identity, new[] { "spine" }, new[] { Quaternion.Euler(10f, 0f, 0f) });
            ViewerSeatPose fallback = Pose("Chair", 60f);
            ViewerSeatPose draft = ViewerSeatPose.From(saved, fallback);

            Assert.AreEqual(10f, Quaternion.Angle(Quaternion.identity, draft.Rotations[0]), 0.01f);
            Assert.AreEqual(60f, Quaternion.Angle(Quaternion.identity, draft.Rotations[1]), 0.01f);
        }

        [Test]
        public void TinyDifferencesAreTheSamePoseAndATurnIsNot()
        {
            ViewerSeatPose pose = Pose("Chair", 20f);
            ViewerSeatPose nudged = pose.Clone();
            nudged.Rotations[0] *= Quaternion.Euler(0.001f, 0f, 0f);
            ViewerSeatPose turned = pose.Clone();
            turned.Rotations[1] *= Quaternion.Euler(1f, 0f, 0f);

            Assert.IsTrue(pose.Same(nudged));
            Assert.IsFalse(pose.Same(turned));
        }

        private static ViewerSeatPose Pose(string poseId, float thighDegrees)
        {
            Assert.IsNotNull(poseId);
            return new ViewerSeatPose((string[])Names.Clone(), new[] { Quaternion.identity, Quaternion.Euler(thighDegrees, 0f, 0f) }, new Vector3(0f, 0.08f, 0f), Quaternion.identity);
        }
    }
}
