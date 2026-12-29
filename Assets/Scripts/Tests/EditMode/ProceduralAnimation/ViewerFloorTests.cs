using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>The viewer's Floor mode (<see cref="ViewerFloorEdit"/>): an item's pose on the floor is a draft until saved, turned about the world's axes, with undo.</summary>
    public class ViewerFloorTests
    {
        private const float Tolerance = 0.05f;

        private static readonly Vector3 Rest = new(270f, 0f, 0f);

        private GameObject _host;
        private GameObject _first;
        private GameObject _second;
        private ViewerFloorEdit _floor;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("Viewer");
            _floor = new ViewerWorkbench(_host.AddComponent<ProceduralAnimationViewer>()).Floor;
            _first = NewItem("First");
            _second = NewItem("Second");
            _floor.Select(_first);
        }

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_host);
            Object.DestroyImmediate(_first);
            Object.DestroyImmediate(_second);
        }

        [Test]
        public void Turn_GoesAboutTheWorldAxis_AndLeavesTheItemAloneUntilSaved()
        {
            _floor.Turn(Vector3.up, 90f);

            AssertRotation(Quaternion.AngleAxis(90f, Vector3.up) * Quaternion.Euler(Rest));
            Assert.IsTrue(_floor.CurrentDirty);
            Assert.AreEqual(1, _floor.DirtyCount());
            Assert.Less(Quaternion.Angle(Quaternion.Euler(Rest), _first.GetComponent<Item>().WorldRestRotation), Tolerance);
        }

        [Test]
        public void TurnedBackByHand_IsNotUnsaved()
        {
            _floor.Turn(Vector3.up, 90f);
            _floor.Turn(Vector3.up, -90f);

            Assert.IsFalse(_floor.CurrentDirty);
        }

        [Test]
        public void Undo_ComesBackToTheItemTheEditWasOf()
        {
            _floor.SetUpright(true);
            _floor.Select(_second);

            _floor.Undo();

            Assert.AreSame(_first, _floor.PickedItem);
            Assert.IsFalse(_floor.Current.Upright);
            Assert.AreEqual(0, _floor.DirtyCount());

            _floor.Redo();
            Assert.IsTrue(_floor.Current.Upright);
        }

        [Test]
        public void Revert_IsAStepOfItsOwn()
        {
            _floor.Turn(Vector3.right, 45f);
            _floor.Revert();
            Assert.IsFalse(_floor.CurrentDirty);

            _floor.Undo();
            AssertRotation(Quaternion.AngleAxis(45f, Vector3.right) * Quaternion.Euler(Rest));
        }

        private static GameObject NewItem(string name)
        {
            GameObject go = new(name);
            Item item = go.AddComponent<Item>();
            SerializedObject so = new(item);
            so.FindProperty("_restRotation").vector3Value = Rest;
            so.ApplyModifiedPropertiesWithoutUndo();
            return go;
        }

        private void AssertRotation(Quaternion expected) => Assert.Less(Quaternion.Angle(expected, _floor.Current.Rotation), Tolerance);
    }
}
