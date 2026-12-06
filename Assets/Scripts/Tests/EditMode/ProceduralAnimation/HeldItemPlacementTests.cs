using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The maths of a held item placed from the chest or the body (<see cref="HeldItemPlacement"/>), which the game body and the
    /// Item holds viewer share, and the item's bounds the weapon's gizmo sits at.
    /// </summary>
    public class HeldItemPlacementTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const float Tolerance = 1e-4f;

        [Test]
        public void FrameOf_WithoutARig_IsNothing()
        {
            Assert.IsNull(HeldItemPlacement.FrameOf(HeldItemAnchor.Chest, null));
            Assert.IsNull(HeldItemPlacement.FrameOf(HeldItemAnchor.Body, null));
        }

        [Test]
        public void FrameOf_IsTheChestBone_TheRoot_OrNothingForTheHand()
        {
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath));
            try
            {
                Assert.IsTrue(ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error), error);

                Assert.AreSame(rig.Chest, HeldItemPlacement.FrameOf(HeldItemAnchor.Chest, rig));
                Assert.AreSame(rig.Root, HeldItemPlacement.FrameOf(HeldItemAnchor.Body, rig));
                Assert.IsNull(HeldItemPlacement.FrameOf(HeldItemAnchor.PrimaryHand, rig), "an item hung from the hand has no frame of its own");
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        [Test]
        public void ItemInFrame_RightHanded_IsThePlacementAsStored()
        {
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath));
            try
            {
                Assert.IsTrue(ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error), error);
                HeldItemPose pose = new()
                {
                    Anchor = HeldItemAnchor.Body,
                    ItemPlacement = new HandGrip { Position = new Vector3(0.1f, 0.2f, 0.3f), Rotation = new Vector3(10f, 20f, 30f) },
                };

                HeldItemPlacement.ItemInFrame(pose, rig, rig.Root, false, out Vector3 position, out Quaternion rotation);

                Assert.That(Vector3.Distance(new Vector3(0.1f, 0.2f, 0.3f), position), Is.LessThan(Tolerance));
                Assert.That(Quaternion.Angle(Quaternion.Euler(10f, 20f, 30f), rotation), Is.LessThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        [Test]
        public void ItemInFrame_LeftHandedOnTheBody_IsTheRightHandedOneReflected()
        {
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath));
            try
            {
                Assert.IsTrue(ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error), error);
                HeldItemPose pose = new()
                {
                    Anchor = HeldItemAnchor.Body,
                    ItemPlacement = new HandGrip { Position = new Vector3(0.1f, 0.2f, 0.3f), Rotation = new Vector3(10f, 20f, 30f) },
                };

                HeldItemPlacement.ItemInFrame(pose, rig, rig.Root, true, out Vector3 position, out Quaternion rotation);

                Assert.That(Vector3.Distance(new Vector3(-0.1f, 0.2f, 0.3f), position), Is.LessThan(Tolerance), "mirrored across the body's own plane");
                Assert.That(Quaternion.Angle(ProceduralRig.Reflect(Quaternion.Euler(10f, 20f, 30f)), rotation), Is.LessThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        [Test]
        public void OnItemInFrame_PutsAGripWhereTheItemCarriesIt()
        {
            Vector3 itemPosition = new(0.2f, 1.1f, 0.4f);
            Quaternion itemRotation = Quaternion.Euler(0f, 90f, 0f);

            HeldItemPlacement.OnItemInFrame(itemPosition, itemRotation, new Vector3(0f, 0f, 0.1f), Quaternion.Euler(0f, 0f, 90f),
                out Vector3 position, out Quaternion rotation);

            // The item is turned a quarter about up, so its forward is the frame's right: 10 cm along it.
            Assert.That(Vector3.Distance(new Vector3(0.3f, 1.1f, 0.4f), position), Is.LessThan(Tolerance));
            Assert.That(Quaternion.Angle(itemRotation * Quaternion.Euler(0f, 0f, 90f), rotation), Is.LessThan(0.01f));
        }

        [Test]
        public void PoseIn_ReadsAWorldPoseBackAsAPoseInTheFrame()
        {
            GameObject frame = new("Frame");
            try
            {
                frame.transform.SetPositionAndRotation(new Vector3(1f, 2f, 3f), Quaternion.Euler(10f, 80f, -20f));
                frame.transform.localScale = new Vector3(1.4f, 0.8f, 1.1f);
                Vector3 worldPosition = new(1.3f, 2.4f, 3.7f);
                Quaternion worldRotation = Quaternion.Euler(33f, 12f, 99f);

                HandGrip grip = HeldItemPlacement.PoseIn(frame.transform, worldPosition, worldRotation);

                // The frame's scale is ignored: the offset is metres along its rotated axes.
                Vector3 back = frame.transform.position + (frame.transform.rotation * grip.Position);
                Assert.That(Vector3.Distance(worldPosition, back), Is.LessThan(Tolerance));
                Assert.That(Quaternion.Angle(worldRotation, frame.transform.rotation * grip.RotationQuaternion), Is.LessThan(0.01f));
            }
            finally
            {
                Object.DestroyImmediate(frame);
            }
        }

        [Test]
        public void SetLocalPose_DividesTheParentsScaleOut_SoTheOffsetIsInMetres()
        {
            GameObject parent = new("Parent");
            GameObject child = new("Child");
            try
            {
                parent.transform.position = new Vector3(5f, 0f, 0f);
                parent.transform.localScale = new Vector3(2f, 4f, 0.5f);
                child.transform.SetParent(parent.transform, false);

                HeldItemPlacement.SetLocalPose(child.transform, parent.transform, new Vector3(0.2f, 0.4f, 0.1f), Quaternion.identity);

                Assert.That(Vector3.Distance(new Vector3(5.2f, 0.4f, 0.1f), child.transform.position), Is.LessThan(Tolerance),
                    "the item sits 20, 40 and 10 cm along the frame's axes whatever the bone's scale is");
            }
            finally
            {
                Object.DestroyImmediate(parent);
            }
        }

        [Test]
        public void ItemCentre_IsTheMiddleOfTheItemsMesh_NotItsOrigin()
        {
            GameObject item = new("Item");
            GameObject cube = GameObject.CreatePrimitive(PrimitiveType.Cube);
            try
            {
                item.transform.SetPositionAndRotation(new Vector3(0f, 1f, 0f), Quaternion.Euler(0f, 90f, 0f));
                cube.transform.SetParent(item.transform, false);
                cube.transform.localPosition = new Vector3(0f, 0f, 0.5f);
                cube.transform.localScale = new Vector3(0.1f, 0.1f, 0.4f);

                Vector3 centre = ViewerItemPositioning.ItemCentre(item.transform);

                // Half a metre along the item's forward, which points along the world's right.
                Assert.That(Vector3.Distance(new Vector3(0.5f, 1f, 0f), centre), Is.LessThan(Tolerance));
            }
            finally
            {
                Object.DestroyImmediate(item);
            }
        }

        [Test]
        public void ItemCentre_OfAnItemWithoutAMesh_IsItsOrigin()
        {
            GameObject item = new("Empty");
            try
            {
                item.transform.position = new Vector3(1f, 2f, 3f);

                Assert.AreEqual(new Vector3(1f, 2f, 3f), ViewerItemPositioning.ItemCentre(item.transform));
            }
            finally
            {
                Object.DestroyImmediate(item);
            }
        }
    }
}
