using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using SS3D.Systems.Tile.MapEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The Item holds mode's new editing parts: the hold guide's JSON written back (<see cref="HoldGuide.ToJson"/>), the
    /// hand pose edits and their dirty tracking (<see cref="ViewerHandPose"/>), the gizmo's drag maths
    /// (<see cref="ViewerGizmo"/>) and the item categories the browser files items under (<see cref="ViewerHoldCatalog"/>).
    /// </summary>
    public class ViewerHoldPanelTests
    {
        private const float Tolerance = 1e-4f;

        private readonly List<GameObject> _spawned = new();

        [TearDown]
        public void TearDown()
        {
            foreach (GameObject go in _spawned)
            {
                Object.DestroyImmediate(go);
            }

            _spawned.Clear();
        }

        // HoldGuide.ToJson

        [Test]
        public void ToJson_ThenParse_GivesTheEditedPose()
        {
            Dictionary<HoldStyle, HoldGuide.Pose> poses = HoldGuide.Parse(GuideJson());
            HoldGuide.Pose soda = poses[HoldStyle.Soda];
            soda.SetRotation("c_index1_r", Quaternion.Euler(0f, 0f, 40f));
            soda.GripPosition = new Vector3(0.01f, -0.02f, 0.03f);

            Dictionary<HoldStyle, HoldGuide.Pose> back = HoldGuide.Parse(HoldGuide.ToJson(GuideJson(), poses));

            Assert.IsTrue(back[HoldStyle.Soda].Same(soda));
            AssertNear(new Vector3(0.01f, -0.02f, 0.03f), back[HoldStyle.Soda].GripPosition);
        }

        [Test]
        public void ToJson_OnlyWritesOverThePosesGiven_AndKeepsTheRest()
        {
            Dictionary<HoldStyle, HoldGuide.Pose> all = HoldGuide.Parse(GuideJson());
            HoldGuide.Pose platter = all[HoldStyle.Platter].Clone();
            Dictionary<HoldStyle, HoldGuide.Pose> edited = new()
            {
                [HoldStyle.Soda] = all[HoldStyle.Soda].Clone(),
            };
            edited[HoldStyle.Soda].SetRotation("forearm_r", Quaternion.Euler(10f, 20f, 30f));

            Dictionary<HoldStyle, HoldGuide.Pose> back = HoldGuide.Parse(HoldGuide.ToJson(GuideJson(), edited));

            Assert.IsTrue(back[HoldStyle.Platter].Same(platter), "the other hold's pose is untouched");
            Assert.IsFalse(back[HoldStyle.Soda].Same(all[HoldStyle.Soda]), "the written pose changed");
        }

        [Test]
        public void ToJson_WithNothingToWrite_ChangesNothing()
        {
            Assert.AreEqual(GuideJson(), HoldGuide.ToJson(GuideJson(), new Dictionary<HoldStyle, HoldGuide.Pose>()));
        }

        [Test]
        public void ToJson_WritingPosesThatWereNotEdited_LeavesTheFileExactlyAsItWas()
        {
            Dictionary<HoldStyle, HoldGuide.Pose> poses = HoldGuide.Parse(GuideJson());

            Assert.AreEqual(GuideJson(), HoldGuide.ToJson(GuideJson(), poses), "a save must not touch the digits of what nobody edited");
        }

        [Test]
        public void ToJson_KeepsWhatTheGameDoesNotRead_TheParentAndTheLeftHold()
        {
            Dictionary<HoldStyle, HoldGuide.Pose> poses = HoldGuide.Parse(GuideJson());
            poses[HoldStyle.Soda].GripPosition = new Vector3(0.05f, 0.06f, 0.07f);

            string written = HoldGuide.ToJson(GuideJson(), poses);

            StringAssert.Contains("\"parent\":\"c_hold_r\"", written);
            StringAssert.Contains("\"holdL\":{\"parent\":\"c_hold_l\",\"px\":-0.01,\"py\":0.02,\"pz\":0.03", written);
            StringAssert.Contains("\"px\":0.05,\"py\":0.06,\"pz\":0.07", written);
        }

        [Test]
        public void ToJson_OnlyRewritesTheBonesThatChanged()
        {
            Dictionary<HoldStyle, HoldGuide.Pose> poses = HoldGuide.Parse(GuideJson());
            poses[HoldStyle.Soda].SetRotation("hand_r", Quaternion.Euler(0f, 45f, 0f));

            string written = HoldGuide.ToJson(GuideJson(), poses);

            StringAssert.Contains("{\"n\":\"upper_arm_r\",\"x\":0.1,\"y\":0.2,\"z\":0.3,\"w\":0.9}", written);
            StringAssert.Contains("{\"n\":\"c_index1_r\",\"x\":0,\"y\":0,\"z\":0.3,\"w\":0.95}", written);
            StringAssert.DoesNotContain("{\"n\":\"hand_r\",\"x\":0.2,\"y\":0,\"z\":0,\"w\":0.98}", written);
        }

        [Test]
        public void ToJson_AddsAHoldTheFileLacks()
        {
            Dictionary<HoldStyle, HoldGuide.Pose> poses = new()
            {
                [HoldStyle.Candle] = new HoldGuide.Pose
                {
                    Bones = new[] { "hand_r" },
                    Rotations = new[] { Quaternion.Euler(0f, 90f, 0f) },
                    GripPosition = new Vector3(0f, 0.05f, 0f),
                },
            };

            Dictionary<HoldStyle, HoldGuide.Pose> back = HoldGuide.Parse(HoldGuide.ToJson(GuideJson(), poses));

            Assert.IsTrue(back.ContainsKey(HoldStyle.Candle));
            Assert.IsTrue(back.ContainsKey(HoldStyle.Soda), "the poses already in the file stay");
            Assert.IsTrue(back[HoldStyle.Candle].Same(poses[HoldStyle.Candle]));
        }

        [Test]
        public void ToJson_KeepsTheHoldBonesTurn_ForAPoseThatDoesNotUseIt()
        {
            // A guide entry that carries a turn the pose ignores (turn false): the file keeps it, as the guide had it.
            string json = "{\"poses\":[{\"name\":\"soda\",\"bones\":[{\"n\":\"hand_r\",\"x\":0,\"y\":0,\"z\":0,\"w\":1}],\"holdR\":{\"px\":0,\"py\":0,\"pz\":0,\"x\":0.5,\"y\":0.5,\"z\":0.5,\"w\":0.5,\"turn\":false}}]}";
            Dictionary<HoldStyle, HoldGuide.Pose> poses = HoldGuide.Parse(json);
            poses[HoldStyle.Soda].GripPosition = new Vector3(0.02f, 0f, 0f);

            string written = HoldGuide.ToJson(json, poses);

            StringAssert.Contains("\"x\":0.5", written);
            StringAssert.Contains("\"turn\":false", written);
        }

        [Test]
        public void Pose_SetRotation_AddsABoneThePoseLeftToTheAnimation()
        {
            HoldGuide.Pose pose = HoldGuide.Parse(GuideJson())[HoldStyle.Soda];
            int before = pose.Bones.Length;

            pose.SetRotation("c_pinky3_r", Quaternion.Euler(0f, 0f, 50f));

            Assert.AreEqual(before + 1, pose.Bones.Length);
            Assert.AreEqual(pose.Bones.Length, pose.Rotations.Length);
            Assert.GreaterOrEqual(pose.IndexOf("c_pinky3_r"), 0);
        }

        [Test]
        public void Pose_Clone_IsIndependent_AndSame_ToleratesRoundingButNotATurn()
        {
            HoldGuide.Pose pose = HoldGuide.Parse(GuideJson())[HoldStyle.Soda];
            HoldGuide.Pose clone = pose.Clone();

            Assert.IsTrue(pose.Same(clone));

            clone.SetRotation("hand_r", clone.Rotations[clone.IndexOf("hand_r")] * Quaternion.Euler(0.001f, 0f, 0f));
            Assert.IsTrue(pose.Same(clone), "a thousandth of a degree is rounding");

            clone.SetRotation("hand_r", clone.Rotations[clone.IndexOf("hand_r")] * Quaternion.Euler(5f, 0f, 0f));
            Assert.IsFalse(pose.Same(clone));
            Assert.IsTrue(pose.Same(HoldGuide.Parse(GuideJson())[HoldStyle.Soda]), "editing the clone left the pose alone");
        }

        // ViewerHandPose

        [Test]
        public void HandPose_Parts_AreTheGripPoint_TheArm_AndEveryFingerJoint()
        {
            IReadOnlyList<HandPart> parts = ViewerHandPose.Parts;

            Assert.IsTrue(parts[0].IsGrip);
            Assert.AreEqual(4 + (ViewerHandPose.Fingers.Length * HumanoidBoneNames.FingerJoints), parts.Count);
            foreach (HandPart part in parts)
            {
                Assert.AreEqual(!part.IsGrip, part.Bone != null);
                Assert.IsNotEmpty(part.Group);
            }
        }

        [Test]
        public void HandPose_EditingABone_IsDirty_AndRevertingItIsClean()
        {
            ViewerHandPose hands = new();
            hands.Load(GuideJson(), string.Empty);
            Assert.IsFalse(hands.AnyDirty);

            hands.SetBone(HoldStyle.Soda, "hand_r", Quaternion.Euler(30f, 0f, 0f));

            Assert.IsTrue(hands.IsDirty(HoldStyle.Soda));
            Assert.IsFalse(hands.IsDirty(HoldStyle.Platter));
            Assert.IsTrue(hands.AnyDirty);

            hands.RevertBone(HoldStyle.Soda, "hand_r");

            Assert.IsFalse(hands.IsDirty(HoldStyle.Soda));
        }

        [Test]
        public void HandPose_RevertGrip_PutsOnlyTheGripPointBack()
        {
            ViewerHandPose hands = new();
            hands.Load(GuideJson(), string.Empty);
            Vector3 saved = hands.PoseOf(HoldStyle.Soda).GripPosition;
            hands.SetGripPosition(HoldStyle.Soda, saved + new Vector3(0.01f, 0f, 0f));
            hands.SetBone(HoldStyle.Soda, "hand_r", Quaternion.Euler(30f, 0f, 0f));

            hands.RevertGrip(HoldStyle.Soda);

            AssertNear(saved, hands.PoseOf(HoldStyle.Soda).GripPosition);
            Assert.IsTrue(hands.IsDirty(HoldStyle.Soda), "the bone edit is still there");
        }

        [Test]
        public void HandPose_Revert_DropsEveryEdit_AndAHoldWithNoPoseIsNull()
        {
            ViewerHandPose hands = new();
            hands.Load(GuideJson(), string.Empty);
            hands.SetBone(HoldStyle.Soda, "hand_r", Quaternion.Euler(30f, 0f, 0f));
            hands.SetGripPosition(HoldStyle.Soda, Vector3.one);

            hands.Revert(HoldStyle.Soda);

            Assert.IsFalse(hands.IsDirty(HoldStyle.Soda));
            Assert.IsNull(hands.PoseOf(HoldStyle.Pinch), "the guide has no pose for it");
            Assert.IsNull(hands.PoseOf(HoldStyle.None));
        }

        [Test]
        public void HandPose_SavedPose_IsWhatWasLoaded_WhileTheLiveOneMoves()
        {
            ViewerHandPose hands = new();
            hands.Load(GuideJson(), string.Empty);
            Quaternion saved = hands.SavedPoseOf(HoldStyle.Soda).Rotations[hands.SavedPoseOf(HoldStyle.Soda).IndexOf("hand_r")];

            hands.SetBone(HoldStyle.Soda, "hand_r", Quaternion.Euler(40f, 0f, 0f));

            HoldGuide.Pose live = hands.PoseOf(HoldStyle.Soda);
            HoldGuide.Pose old = hands.SavedPoseOf(HoldStyle.Soda);
            Assert.AreNotSame(live, old);
            Assert.Less(Quaternion.Angle(saved, old.Rotations[old.IndexOf("hand_r")]), 0.01f, "the saved pose did not move");
            Assert.Greater(Quaternion.Angle(saved, live.Rotations[live.IndexOf("hand_r")]), 1f, "the live pose did");
            Assert.IsNull(hands.SavedPoseOf(HoldStyle.Pinch), "a hold the guide lacks has no saved pose either");
        }

        [Test]
        public void HandPose_Edits_RaiseTheVersion_SoAViewCanTellSomethingChanged()
        {
            ViewerHandPose hands = new();
            hands.Load(GuideJson(), string.Empty);
            int version = hands.Version;

            hands.SetBone(HoldStyle.Soda, "hand_r", Quaternion.Euler(30f, 0f, 0f));

            Assert.Greater(hands.Version, version);
        }

        // ViewerGizmo

        [Test]
        public void ClosestParameter_FindsWhereAnAxisPassesTheMouseRay()
        {
            // The axis runs along +X from the origin; the ray looks down -Z at x = 2, y = 3 above it.
            Ray ray = new(new Vector3(2f, 3f, 5f), Vector3.back);

            float t = ViewerGizmo.ClosestParameter(ray, Vector3.zero, Vector3.right, out bool ok);

            Assert.IsTrue(ok);
            Assert.AreEqual(2f, t, Tolerance);
        }

        [Test]
        public void ClosestParameter_GivesUpOnARayAlongTheAxis()
        {
            Ray ray = new(new Vector3(0f, 1f, 0f), Vector3.right);

            ViewerGizmo.ClosestParameter(ray, Vector3.zero, Vector3.right, out bool ok);

            Assert.IsFalse(ok, "a ray along the axis says nothing about where on it the mouse is");
        }

        [Test]
        public void ClosestParameter_ReadsNegativeSides()
        {
            Ray ray = new(new Vector3(-0.5f, 0f, 4f), Vector3.back);

            float t = ViewerGizmo.ClosestParameter(ray, new Vector3(0f, 1f, 0f), Vector3.right, out bool ok);

            Assert.IsTrue(ok);
            Assert.AreEqual(-0.5f, t, Tolerance);
        }

        [TestCase(0f, 0f, 1f)]
        [TestCase(1f, 0f, 0f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(1f, 1f, 1f)]
        public void RingBasis_IsTwoUnitVectorsAtRightAnglesToTheAxis(float x, float y, float z)
        {
            Camera camera = new GameObject("Camera").AddComponent<Camera>();
            _spawned.Add(camera.gameObject);
            camera.transform.SetPositionAndRotation(new Vector3(0f, 1f, -3f), Quaternion.Euler(10f, 20f, 0f));
            Vector3 axis = new Vector3(x, y, z).normalized;

            ViewerGizmo.RingBasis(camera, axis, out Vector3 u, out Vector3 v);

            Assert.AreEqual(1f, u.magnitude, Tolerance);
            Assert.AreEqual(1f, v.magnitude, Tolerance);
            Assert.AreEqual(0f, Vector3.Dot(u, axis), Tolerance);
            Assert.AreEqual(0f, Vector3.Dot(v, axis), Tolerance);
            Assert.AreEqual(0f, Vector3.Dot(u, v), Tolerance);
            Assert.AreEqual(1f, Vector3.Dot(Vector3.Cross(u, v), axis), Tolerance, "turning from u to v is counter-clockwise about the axis");
        }

        // ViewerHoldCatalog

        [Test]
        public void Catalog_OrdersCategoriesAsTheMapEditorsItemTabs()
        {
            Assert.Less(ViewerHoldCatalog.OrderOf(MapEditorSubcategory.Tools), ViewerHoldCatalog.OrderOf(MapEditorSubcategory.Weapons));
            Assert.Less(ViewerHoldCatalog.OrderOf(MapEditorSubcategory.Weapons), ViewerHoldCatalog.OrderOf(MapEditorSubcategory.Misc));
        }

        [Test]
        public void Catalog_AnItemWithNoMapEditorAsset_IsMisc()
        {
            Assert.AreEqual(MapEditorSubcategory.Misc, ViewerHoldCatalog.CategoryOf(null));
            Assert.AreEqual(MapEditorSubcategory.Misc, ViewerHoldCatalog.CategoryOf(string.Empty));
        }

        [Test]
        public void Catalog_DetailIsTheFolderUnderTheCategory_NotTheCategoryItself()
        {
            Assert.AreEqual("Engineering", ViewerHoldCatalog.DetailOf("Assets/Content/Data/Items/Tools/Engineering", MapEditorSubcategory.Tools));
            Assert.AreEqual(string.Empty, ViewerHoldCatalog.DetailOf("Assets/Content/Data/Items/Tools", MapEditorSubcategory.Tools));
            Assert.AreEqual(string.Empty, ViewerHoldCatalog.DetailOf(string.Empty, MapEditorSubcategory.Tools));
        }

        [Test]
        public void Catalog_FiltersByNameAndCategory_AndGroupsByCategoryInTabOrder()
        {
            ViewerHoldCatalog catalog = new();
            catalog.Reload(new GameObject[0]);
            if (catalog.Total == 0)
            {
                Assert.Inconclusive("no item prefabs under Assets/Content to read");
            }

            int order = -1;
            foreach (ViewerHoldCatalog.Entry entry in catalog.Shown)
            {
                int now = ViewerHoldCatalog.OrderOf(entry.Category);
                Assert.GreaterOrEqual(now, order, $"{entry.Name} is out of the map editor's tab order");
                order = now;
            }

            MapEditorSubcategory first = catalog.Categories[0];
            catalog.CategoryFilter = first;
            Assert.AreEqual(catalog.CountIn(first), catalog.Shown.Count);
            foreach (ViewerHoldCatalog.Entry entry in catalog.Shown)
            {
                Assert.AreEqual(first, entry.Category);
            }

            catalog.CategoryFilter = null;
            string name = catalog.Shown[0].Name;
            catalog.Filter = name.ToLowerInvariant();
            Assert.IsTrue(catalog.Shown.Count >= 1);
            foreach (ViewerHoldCatalog.Entry entry in catalog.Shown)
            {
                Assert.IsTrue(entry.Name.ToLowerInvariant().Contains(name.ToLowerInvariant()) || entry.Detail.ToLowerInvariant().Contains(name.ToLowerInvariant()));
            }
        }

        // Helpers

        /// <summary>A small guide file: a Soda pose with an arm, a hand and a finger, and a Platter pose, in the real guide's shape (compact, with each pose's <c>parent</c> and <c>holdL</c>).</summary>
        private static string GuideJson()
        {
            return "{\"poses\":["
                + "{\"name\":\"soda\",\"bones\":["
                + "{\"n\":\"upper_arm_r\",\"x\":0.1,\"y\":0.2,\"z\":0.3,\"w\":0.9},"
                + "{\"n\":\"forearm_r\",\"x\":0,\"y\":0.5,\"z\":0,\"w\":0.866},"
                + "{\"n\":\"hand_r\",\"x\":0.2,\"y\":0,\"z\":0,\"w\":0.98},"
                + "{\"n\":\"c_index1_r\",\"x\":0,\"y\":0,\"z\":0.3,\"w\":0.95}],"
                + "\"holdR\":{\"parent\":\"c_hold_r\",\"px\":0.01,\"py\":0.02,\"pz\":0.03,\"x\":0,\"y\":0,\"z\":0,\"w\":1,\"turn\":false},"
                + "\"holdL\":{\"parent\":\"c_hold_l\",\"px\":-0.01,\"py\":0.02,\"pz\":0.03,\"x\":0,\"y\":0,\"z\":0,\"w\":1}},"
                + "{\"name\":\"platter\",\"bones\":["
                + "{\"n\":\"upper_arm_r\",\"x\":0.3,\"y\":0.1,\"z\":0,\"w\":0.95},"
                + "{\"n\":\"hand_r\",\"x\":0,\"y\":0.4,\"z\":0,\"w\":0.92}],"
                + "\"holdR\":{\"px\":0,\"py\":0.04,\"pz\":0.01,\"x\":0,\"y\":0,\"z\":0,\"w\":1,\"turn\":false}}"
                + "]}";
        }

        private static void AssertNear(Vector3 expected, Vector3 actual)
        {
            Assert.AreEqual(expected.x, actual.x, Tolerance, $"x of {actual} vs {expected}");
            Assert.AreEqual(expected.y, actual.y, Tolerance, $"y of {actual} vs {expected}");
            Assert.AreEqual(expected.z, actual.z, Tolerance, $"z of {actual} vs {expected}");
        }
    }
}
