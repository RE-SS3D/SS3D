using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Furniture.Editor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The airlock doorway clip (systems/furniture.md, <c>DoorwayClip</c>): the box rows keep a shut leaf and drop one slid
    /// open into the wall, and the recipe's audit rejects a sliding box that covers the wall beside the door.
    /// </summary>
    public sealed class DoorwayClipTests
    {
        // The recipe's box for a one-tile sliding door, in the door's space.
        private static readonly Vector3 BoxCenter = new(0f, 1f, 0f);
        private static readonly Vector3 BoxSize = new(1f, 3f, 1f);

        // A shut leaf of a one-tile door: half the doorway, floor to lintel, a thin slab.
        private static readonly Bounds ShutLeaves = new(new Vector3(0f, 1f, 0f), new Vector3(0.96f, 2f, 0.12f));

        [Test]
        public void BoxRows_KeepAShutLeaf_AndDropOneSlidIntoTheWall()
        {
            // A door off the origin and turned, as on a station.
            Matrix4x4 door = Matrix4x4.TRS(new Vector3(12f, 0f, -7f), Quaternion.Euler(0f, 90f, 0f), Vector3.one);
            DoorwayClipShader.BoxRows(door, BoxCenter, BoxSize, out Vector4 row0, out Vector4 row1, out Vector4 row2);

            Vector3 shut = door.MultiplyPoint3x4(new Vector3(0.24f, 1.2f, 0f));
            Vector3 open = door.MultiplyPoint3x4(new Vector3(0.24f + 0.95f, 1.2f, 0f));
            Assert.IsTrue(DoorwayClipShader.Keeps(row0, row1, row2, shut), "a shut leaf is drawn");
            Assert.IsFalse(DoorwayClipShader.Keeps(row0, row1, row2, open), "a leaf slid 0.95 m into the wall is not");
        }

        [Test]
        public void ZeroRows_KeepEverything()
        {
            Assert.IsTrue(DoorwayClipShader.Keeps(Vector4.zero, Vector4.zero, Vector4.zero, new Vector3(500f, -3f, 80f)));
        }

        [Test]
        public void SlidingBox_FromTheRecipe_Fits()
        {
            Assert.IsNull(AirlockDoorwayClipRecipe.SlidingBoxProblem(BoxCenter, BoxSize, 1, ShutLeaves));

            // A double door covers its anchor tile and the one toward local -X.
            Bounds doubleLeaves = new(new Vector3(-0.5f, 1f, 0f), new Vector3(1.9f, 2f, 0.12f));
            Assert.IsNull(AirlockDoorwayClipRecipe.SlidingBoxProblem(new Vector3(-0.5f, 1f, 0f), new Vector3(2f, 3f, 1f), 2, doubleLeaves));
        }

        [Test]
        public void SlidingBox_WiderThanTheDoor_IsReported()
        {
            string problem = AirlockDoorwayClipRecipe.SlidingBoxProblem(BoxCenter, new Vector3(3f, 3f, 1f), 1, ShutLeaves);
            Assert.That(problem, Does.Contain("reaches past"));
        }

        [Test]
        public void SlidingBox_CuttingTheShutLeaves_IsReported()
        {
            string problem = AirlockDoorwayClipRecipe.SlidingBoxProblem(BoxCenter, new Vector3(0.5f, 3f, 1f), 1, ShutLeaves);
            Assert.That(problem, Does.Contain("cuts into"));
        }
    }
}
