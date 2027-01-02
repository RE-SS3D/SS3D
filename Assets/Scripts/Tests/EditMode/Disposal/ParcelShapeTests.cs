using NUnit.Framework;
using SS3D.Systems.Furniture.Disposal;
using UnityEngine;

namespace EditorTests.Disposal
{
    /// <summary>What is stuck on a parcel keeps its own size, however far the parcel is stretched over what it holds.</summary>
    public class ParcelShapeTests
    {
        private static readonly Bounds Paper = new(Vector3.zero, new Vector3(0.68f, 0.4f, 0.52f));
        private static readonly Bounds Look = new(new Vector3(0.07f, 0f, 0.119f), new Vector3(0.134f, 0.109f, 0.001f));

        private Transform _paper;
        private Transform _sticker;

        [SetUp]
        public void SetUp()
        {
            _paper = new GameObject("Paper").transform;
            _sticker = new GameObject("Sticker").transform;
            _sticker.SetParent(_paper, false);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_paper.gameObject);

        [TestCase(1f, 1f, 1f)]
        [TestCase(1.5f, 2.3f, 1.8f)]
        [TestCase(1.3f, 4.75f, 1.6f)]
        public void TheSticker_IsOneSize_OnEveryParcelWithRoomForIt(float x, float y, float z)
        {
            Bounds sticker = Stick(new Vector3(x, y, z));
            Assert.AreEqual(0.2f, sticker.size.x, 0.001f);
            Assert.AreEqual(0.2f * Look.size.y / Look.size.x, sticker.size.y, 0.001f);
        }

        [TestCase(0.8f)]
        [TestCase(1f)]
        [TestCase(2.5f)]
        public void CarriedInFront_TheHandsStayAsFarFromItsBack_HoweverDeepItIs(float deep)
        {
            Vector3 grip = new(0.1f, -0.21f, -0.12f);
            Vector3 shape = new(1.4f, 1.8f, deep);
            Vector3 held = ParcelShape.FrontGrip(grip, Paper, shape);
            Assert.AreEqual(0.1f, held.x * shape.x, 0.001f, "to the side");
            Assert.AreEqual(0.01f, (Paper.min.y - held.y) * shape.y, 0.001f, "under it");
            Assert.AreEqual(0.14f, (held.z - Paper.min.z) * shape.z, 0.001f, "in from its back");
        }

        [Test]
        public void CarriedInFront_AShallowOne_RestsByItsMiddle()
        {
            Vector3 held = ParcelShape.FrontGrip(new Vector3(0.1f, -0.21f, -0.12f), Paper, new Vector3(1f, 1f, 0.3f));
            Assert.AreEqual(0f, held.z, 0.001f);
        }

        [Test]
        public void TheSticker_ShrinksEvenly_AndStaysOnTheSide_WhereThereIsNoRoom()
        {
            Vector3 flat = new(1.5f, 0.35f, 0.3f);
            Bounds sticker = Stick(flat);
            Assert.Less(sticker.size.x, 0.2f);
            Assert.AreEqual(Look.size.x / Look.size.y, sticker.size.x / sticker.size.y, 0.001f);
            Vector3 half = Vector3.Scale(Paper.size, flat) * 0.5f;
            Assert.Less(sticker.max.x, half.x);
            Assert.Less(sticker.max.y, half.y);
            Assert.Greater(sticker.min.y, -half.y);
            Assert.Greater(sticker.min.z, half.z, "Off the cardboard, not in it");
        }

        private Bounds Stick(Vector3 shape)
        {
            _paper.localScale = shape;
            ParcelShape.PlaceSticker(_sticker, Look, Paper, shape);
            Bounds bounds = new(_sticker.TransformPoint(Look.min), Vector3.zero);
            bounds.Encapsulate(_sticker.TransformPoint(Look.max));
            return bounds;
        }
    }
}
