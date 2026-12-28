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
        public void IdlePose_PointsBothFeetStraightAhead()
        {
            // The body walks and runs on the feet of the stance it stands in, so a foot turned out here points aside in every step.
            GameObject human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath));
            try
            {
                human.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                Assert.IsTrue(ProceduralRig.TryCreate(human.transform, out ProceduralRig rig, out string error), error);
                HumanoidKeyPoseLibrary library = AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath);
                Assert.IsTrue(library.TryGet(HumanoidKeyPoseLibrary.IdlePose, out HumanoidKeyPose idle), "No idle key pose.");

                Transform[] feet = { rig.LegLeft.End, rig.LegRight.End, rig.ToesLeft, rig.ToesRight };
                Quaternion[] rest = System.Array.ConvertAll(feet, foot => foot.rotation);
                rig.ApplyPose(idle);
                for (int i = 0; i < feet.Length; i++)
                {
                    Vector3 ahead = feet[i].rotation * Quaternion.Inverse(rest[i]) * Vector3.forward;
                    float turnedAside = Mathf.Atan2(ahead.x, ahead.z) * Mathf.Rad2Deg;
                    Assert.That(turnedAside, Is.EqualTo(0f).Within(1f), $"{feet[i].name} points aside.");
                }
            }
            finally
            {
                Object.DestroyImmediate(human);
            }
        }

        [TestCase(0f, 0f, 1f)]
        [TestCase(0f, 1f, 0f)]
        [TestCase(90f, -1f, 0f)]
        [TestCase(37f, 0.4f, -2f)]
        public void HitDirection_RoundTripsThroughItsByte_RelativeToTheBody(float bodyYaw, float fromX, float fromZ)
        {
            Quaternion facing = Quaternion.Euler(0f, bodyYaw, 0f);
            Vector3 body = new(2f, 0f, -1f);
            Vector3 from = body + new Vector3(fromX, 1.2f, fromZ);
            byte code = SS3D.Systems.Entities.Humanoid.Body.HitDirectionCode.Encode(body, facing, from);
            Assert.AreNotEqual(SS3D.Systems.Entities.Humanoid.Body.HitDirectionCode.Unknown, code);

            // The body turns 30° before the reaction plays: the push turns with it, as the code is relative to the body.
            Quaternion turned = Quaternion.Euler(0f, 30f, 0f) * facing;
            Assert.IsTrue(SS3D.Systems.Entities.Humanoid.Body.HitDirectionCode.TryGetPush(code, turned, out Vector3 push));
            Vector3 expected = Quaternion.Euler(0f, 30f, 0f) * -new Vector3(fromX, 0f, fromZ).normalized;
            Assert.That(Vector3.Angle(push, expected), Is.LessThan(1.5f), "The push points away from where the hit came from.");
            Assert.That(push.y, Is.EqualTo(0f).Within(1e-5f));
            Assert.IsFalse(SS3D.Systems.Entities.Humanoid.Body.HitDirectionCode.TryGetPush(SS3D.Systems.Entities.Humanoid.Body.HitDirectionCode.Unknown, facing, out _));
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
