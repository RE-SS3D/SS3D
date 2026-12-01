using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    public class ProceduralRigTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";

        [Test]
        public void HumanPrefab_BindsEveryCurlingFingerOnBothHands()
        {
            GameObject human = AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath);
            Assert.IsNotNull(human, $"No prefab at {HumanPrefabPath}.");

            Assert.IsTrue(ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error), error);

            int fingers = HumanoidBoneNames.CurlingFingers.Length;
            Assert.AreEqual(fingers, rig.FingersLeft.Count, "A left-hand finger bone was not found by name.");
            Assert.AreEqual(fingers, rig.FingersRight.Count, "A right-hand finger bone was not found by name.");
        }

        private const string KeyPosesPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanKeyPoses.asset";
        private const string HeldItemPosesPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HeldItemPoses.asset";

        [Test]
        public void Rig_StandsAPosesHips_AtTheBodysHeight()
        {
            // In the game a character's height scales the armature (HumanoidMorphApplier); poses were captured at scale 1.
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath));
            try
            {
                Assert.IsTrue(ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error), error);
                HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
                Assert.IsTrue(library.TryGet(HumanoidKeyPoseLibrary.IdlePose, out HumanoidKeyPose idle), "No idle key pose.");

                rig.ApplyPose(idle);
                float full = rig.Hips.position.y - human.transform.position.y;
                Assert.That(full, Is.EqualTo(idle.HipsPosition.y).Within(1e-4f), "At scale 1 the hips stand where the pose has them.");

                rig.Hips.parent.localScale = Vector3.one * 0.9f;
                Assert.IsTrue(rig.RefreshBodyScale(), "The armature's new scale was not seen.");
                Assert.That(rig.BodyScale, Is.EqualTo(0.9f).Within(1e-4f));
                Assert.IsFalse(rig.RefreshBodyScale(), "An unchanged scale reads as a change.");
                rig.ApplyPose(idle);
                float scaled = rig.Hips.position.y - human.transform.position.y;
                Assert.That(scaled, Is.EqualTo(0.9f * idle.HipsPosition.y).Within(1e-4f), "A shorter body's hips stand lower by its scale.");
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        [Test]
        public void HeldItemPoses_FindASpawnedItem_ByItsPrefabsName()
        {
            HeldItemPoseLibrary library = AssetDatabase.LoadAssetAtPath<HeldItemPoseLibrary>(HeldItemPosesPath);
            Assert.IsNotNull(library, $"No grip library at {HeldItemPosesPath}.");
            Assert.That(library.Poses.Count, Is.GreaterThan(0));
            GameObject prefab = library.Poses[0].Item;
            Assert.IsTrue(library.TryGetByName(prefab.name + "(Clone)", out HeldItemPose spawned), "A spawned copy's name was not matched.");
            Assert.AreSame(library.Poses[0], spawned);
            Assert.IsTrue(library.TryGetByName(prefab.name, out HeldItemPose plain));
            Assert.AreSame(library.Poses[0], plain);
            Assert.IsFalse(library.TryGetByName("No Such Item(Clone)", out _));
        }
    }
}
