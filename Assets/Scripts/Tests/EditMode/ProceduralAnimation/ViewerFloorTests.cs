using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Inventory.Containers.Editor;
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

        [Test]
        public void AnotherItemPickedMidDrag_TheTurnIsAStepOfTheFirst()
        {
            Quaternion turn = Quaternion.AngleAxis(30f, Vector3.up);
            _floor.Drag.Press();
            _floor.Drag.Track(true);
            _floor.DragTo(turn);

            _floor.Select(_second);
            _floor.Drag.Track(false);
            _floor.Undo();
            Assert.AreSame(_first, _floor.PickedItem);
            AssertRotation(Quaternion.Euler(Rest));

            _floor.Redo();
            Assert.AreSame(_first, _floor.PickedItem);
            AssertRotation(turn * Quaternion.Euler(Rest));
        }

        [Test]
        public void GizmosHiddenMidDrag_TheTurnCanBeUndoneAtOnce()
        {
            _floor.Drag.Press();
            _floor.Drag.Track(true);
            _floor.DragTo(Quaternion.AngleAxis(30f, Vector3.up));

            _floor.Bench.Tools.Shown = false;

            Assert.IsTrue(_floor.CanUndo);
        }

        /// <summary>The Floor mode's warning and the audit measure the same thing, so the copy must be the shape the audit sees: skinned parts, folded garments and all.</summary>
        [Test]
        public void EveryItem_LiesInTheViewer_AsTheRestPoseAuditMeasuresIt()
        {
            List<string> wrong = new();
            foreach (string path in ItemRestPoseRecipe.FindItemPrefabPathsBaseFirst())
            {
                Item prefab = AssetDatabase.LoadAssetAtPath<Item>(path);
                bool audited = ItemRestPoseAudit.TryRestSize(prefab, out Vector3 expected);
                Transform copy = ViewerHeldItem.CopyLying(prefab.gameObject, _host.transform);
                copy.SetPositionAndRotation(Vector3.zero, prefab.WorldRestRotation);
                bool shown = ItemRestPoseAudit.TryBounds(copy, out Bounds bounds);
                Object.DestroyImmediate(copy.gameObject);
                if (shown != audited || (shown && Vector3.Distance(expected, bounds.size) > 0.001f))
                {
                    wrong.Add($"{path}: {(shown ? bounds.size.ToString("F3") : "nothing")}, audited {(audited ? expected.ToString("F3") : "nothing")}");
                }
            }

            Assert.IsEmpty(wrong, string.Join("\n", wrong));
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
