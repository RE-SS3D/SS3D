using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Furniture;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The shuttle's seats: bolted down and facing one way, sat in with their own pose, the passenger's belt off until someone sits.</summary>
    public sealed class ShuttleSeatTests
    {
        private const string Seats = "Assets/Content/WorldObjects/Furniture/Generic/Seats/";
        private const string Poses = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanSeatPoses.asset";

        [TestCase("ShuttleSeat")]
        [TestCase("ShuttleSeatCommand")]
        public void ShuttleSeat_IsFixed_AndHasItsPose(string seatName)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Seats + seatName + ".prefab");
            SeatAnchor seat = prefab.GetComponent<SeatAnchor>();

            Assert.IsFalse(seat.Spins, "a shuttle seat faces one way");
            Assert.IsFalse(prefab.TryGetComponent(out Draggable _), "a shuttle seat is bolted down");
            Assert.IsTrue(AssetDatabase.LoadAssetAtPath<SeatPoseLibrary>(Poses).TryGet(seat.PoseId, out _), $"no pose '{seat.PoseId}'");
        }

        [Test]
        public void PassengerSeat_StartsWithItsBeltOff()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Seats + "ShuttleSeat.prefab");
            Object belt = new SerializedObject(prefab.GetComponent<SeatAnchor>()).FindProperty("_belt").objectReferenceValue;

            Assert.IsNotNull(belt, "the seat shows no belt");
            Assert.IsFalse(((GameObject)belt).activeSelf, "the belt shows on an empty seat");
        }
    }
}
