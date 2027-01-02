using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// Hold positions (Eiko's hold guide): every hold has a pose in the guide whose bones exist on both arms, the pose
    /// lands exactly (mirrored on the left), the table names only items that exist, and familiar items get the hold
    /// Eiko picked for them.
    /// </summary>
    public class ItemHoldStylesTests
    {
        private const string ItemsFolder = "Assets/Content/WorldObjects/Items";
        private const string DeadRatFolder = "Assets/Content/WorldObjects/Entities/Creatures/Animals/Mammals/Rat";
        private const string GuidePath = "Assets/Art/Animations/Hand Keyed/Holds/HoldGuidePoses.json";
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        private static List<GameObject> ItemPrefabs() => AssetDatabase.FindAssets("t:Prefab", new[] { ItemsFolder, DeadRatFolder })
            .Select(guid => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid)))
            .Where(prefab => prefab != null && prefab.GetComponent<Item>() != null)
            .ToList();

        private static Dictionary<HoldStyle, HoldGuide.Pose> Guide()
        {
            TextAsset guide = AssetDatabase.LoadAssetAtPath<TextAsset>(GuidePath);
            Assert.IsNotNull(guide, GuidePath + " exists");
            return HoldGuide.Parse(guide.text);
        }

        private static Transform FindBone(GameObject root, string name) =>
            root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name);

        [Test]
        public void HoldTable_NamesOnlyItemsThatExist()
        {
            List<string> names = ItemPrefabs().Select(p => p.name).ToList();
            foreach (string prefix in HoldStyles.ByPrefabName.Keys)
            {
                Assert.IsTrue(names.Any(n => n.StartsWith(prefix, System.StringComparison.Ordinal)),
                    $"The hold table names '{prefix}', which matches no item prefab under {ItemsFolder} or {DeadRatFolder}");
            }
        }

        [TestCase(HoldStyle.Candle, "M4", SizeClass.Small, HoldStyle.Candle, TestName = "The item's own hold beats the table")]
        [TestCase(HoldStyle.Auto, "M4", SizeClass.Huge, HoldStyle.ShoulderCarry, TestName = "The table beats size")]
        [TestCase(HoldStyle.Auto, "Unlisted", SizeClass.Huge, HoldStyle.HugeUnderarm, TestName = "Huge and unlisted goes under the arm wide")]
        [TestCase(HoldStyle.Auto, "Unlisted", SizeClass.Bulky, HoldStyle.Underarm, TestName = "Bulky and unlisted goes under the arm")]
        [TestCase(HoldStyle.Auto, "Unlisted", SizeClass.Normal, HoldStyle.Briefcase, TestName = "Anything smaller and unlisted hangs at the side")]
        [TestCase(HoldStyle.None, "M4", SizeClass.Normal, HoldStyle.None, TestName = "An item's None leaves the arm to its animation")]
        public void Resolve_OwnHold_ThenTable_ThenSize(HoldStyle own, string name, SizeClass size, HoldStyle expected)
        {
            Assert.AreEqual(expected, HoldStyles.Resolve(own, name, size));
        }

        [TestCase("ToolboxBlue", HoldStyle.Briefcase)]
        [TestCase("OxygenTank", HoldStyle.Briefcase)]
        [TestCase("EmergencyOxygenTank", HoldStyle.Soda)]
        [TestCase("SodaCanCola", HoldStyle.Soda)]
        [TestCase("Mug", HoldStyle.Soda)]
        [TestCase("SecurityPistol", HoldStyle.BriefcaseFrontHeavy)]
        [TestCase("ScrewdriverBlue", HoldStyle.Soda)]
        [TestCase("Poster", HoldStyle.Briefcase)]
        [TestCase("FlashlightBlue", HoldStyle.Briefcase)]
        [TestCase("PDA", HoldStyle.Briefcase)]
        [TestCase("C4", HoldStyle.Briefcase)]
        [TestCase("JumpsuitGrey", HoldStyle.Briefcase)]
        [TestCase("SteelSheet", HoldStyle.Briefcase)]
        [TestCase("PlasmaSheet", HoldStyle.Briefcase)]
        [TestCase("GoldSheet", HoldStyle.Briefcase)]
        [TestCase("SteelRod", HoldStyle.ShoulderCarry)]
        [TestCase("Backpack", HoldStyle.Briefcase)]
        [TestCase("BackpackMedical", HoldStyle.Briefcase)]
        [TestCase("ArmorVestSecurity", HoldStyle.Briefcase)]
        [TestCase("SyndicateHardsuit", HoldStyle.Briefcase)]
        [TestCase("AtmosHardsuit", HoldStyle.Briefcase)]
        [TestCase("EngineerHardsuit", HoldStyle.Briefcase)]
        [TestCase("MedicalHardsuit", HoldStyle.Briefcase)]
        [TestCase("Toolbelt", HoldStyle.Briefcase)]
        [TestCase("LightTube", HoldStyle.ShoulderCarry)]
        [TestCase("LightTubeBroken", HoldStyle.Briefcase)]
        [TestCase("Paper", HoldStyle.Pinch)]
        [TestCase("PaperBundle", HoldStyle.Pinch)]
        [TestCase("ParcelBulky", HoldStyle.FrontCarry)]
        [TestCase("ParcelHuge", HoldStyle.FrontCarry)]
        public void FamiliarItems_GetTheirHold(string prefabName, HoldStyle expected)
        {
            GameObject prefab = ItemPrefabs().FirstOrDefault(p => p.name == prefabName);
            Assert.IsNotNull(prefab, prefabName + " is an item prefab");
            Assert.AreEqual(expected, HoldStyles.Resolve(prefab.GetComponent<Item>()));
        }

        [Test]
        public void OnlyThePinch_TurnsItsHoldBone()
        {
            foreach (KeyValuePair<HoldStyle, HoldGuide.Pose> entry in Guide())
            {
                Assert.AreEqual(entry.Key == HoldStyle.Pinch, entry.Value.TurnsGrip,
                    entry.Key + (entry.Key == HoldStyle.Pinch ? " turns its hold bone square to the fingertips" : " keeps the socket's turn"));
            }

            Assert.Greater(Quaternion.Angle(Guide()[HoldStyle.Pinch].GripRotation, Quaternion.identity), 1f, "The Pinch has a turn to take");
        }

        [Test]
        public void Human_HasItsHoldGuide()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath);
            HumanoidHoldPoses poses = human.GetComponentInChildren<HumanoidHoldPoses>(true);
            Assert.IsNotNull(poses, "Human.prefab plays hold poses");
            Object guide = new SerializedObject(poses).FindProperty("_guide").objectReferenceValue;
            Assert.AreEqual(GuidePath, AssetDatabase.GetAssetPath(guide), "Human.prefab's hold poses read the hold guide (without it no hand ever holds)");
        }

        [Test]
        public void SpawnedCopies_GetTheirPrefabsHold()
        {
            Assert.AreEqual(HoldStyle.ShoulderCarry, HoldStyles.ForPrefabName("M4(Clone)"));
        }

        [Test]
        public void EveryHold_HasAGuidePose_WhoseBonesAreOnBothArms()
        {
            Dictionary<HoldStyle, HoldGuide.Pose> guide = Guide();
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath);
            Dictionary<string, Transform> right = HoldGuide.ArmBones(FindBone(human, "upper_arm_r"), left: false);
            Dictionary<string, Transform> left = HoldGuide.ArmBones(FindBone(human, "upper_arm_l"), left: true);
            foreach (HoldStyle style in HoldAnimation.Posed)
            {
                Assert.IsTrue(guide.TryGetValue(style, out HoldGuide.Pose pose), style + " has a pose and grip in the hold guide");
                Assert.IsNotEmpty(pose.Bones, style + " poses some bones");
                foreach (string bone in pose.Bones)
                {
                    Assert.IsTrue(right.ContainsKey(bone), $"{style}: {bone} is on the right arm");
                    Assert.IsTrue(left.ContainsKey(bone), $"{style}: {bone}'s left twin is on the left arm");
                }
            }
        }

        [Test]
        public void AppliedPose_IsTheGuidesExactly_AndItsMirrorOnTheLeft()
        {
            HoldGuide.Pose pose = Guide()[HoldStyle.Soda];
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            human.hideFlags = HideFlags.DontSave;
            try
            {
                Dictionary<string, Transform> right = HoldGuide.ArmBones(FindBone(human, "upper_arm_r"), left: false);
                Dictionary<string, Transform> left = HoldGuide.ArmBones(FindBone(human, "upper_arm_l"), left: true);
                HoldGuide.Apply(pose, right, left: false, weight: 1f);
                HoldGuide.Apply(pose, left, left: true, weight: 1f);
                for (int i = 0; i < pose.Bones.Length; i++)
                {
                    string bone = pose.Bones[i];
                    Assert.Less(Quaternion.Angle(pose.Rotations[i], right[bone].localRotation), 0.1f, bone + " is the guide's rotation");
                    Assert.Less(Quaternion.Angle(HoldGuide.MirrorRotation(right[bone].localRotation), left[bone].localRotation), 0.1f,
                        bone + "'s left twin mirrors it");
                }

                Assert.AreEqual("hand_l", left["hand_r"].name, "the left arm's bones are the _l ones");
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        [Test]
        public void LeftGrip_MirrorsTheRightAcrossTheHand()
        {
            // hold.l and hold.r on Human.prefab are the guide's resting grips, mirrored this way (the rig is symmetric to about a degree).
            Quaternion right = new(-0.5169f, 0.4804f, -0.4650f, 0.5345f);
            Quaternion left = new(-0.5191f, -0.4786f, 0.4664f, 0.5329f);
            Assert.Less(Quaternion.Angle(HoldGuide.MirrorRotation(right), left), 2f);
        }
    }
}
