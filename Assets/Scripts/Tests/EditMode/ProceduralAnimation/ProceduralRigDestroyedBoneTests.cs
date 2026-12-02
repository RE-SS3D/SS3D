using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;
using UnityEngine.TestTools;

namespace EditorTests
{
    /// <summary>
    /// The rig binds everything under the armature when it is built. Something parented under a bone then and destroyed later
    /// used to throw every frame from <see cref="ProceduralRig.UpperBodyBones"/> (2026-12-02, a client in Multiplayer Play Mode);
    /// now the body logs one error naming what went and goes back to its Animator.
    /// </summary>
    public class ProceduralRigDestroyedBoneTests
    {
        private const string HumanPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string KeyPosesPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanKeyPoses.asset";
        private const string ActionsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanActions.asset";

        private static readonly MethodInfo Awake =
            typeof(ProceduralHumanoidAnimator).GetMethod("Awake", BindingFlags.NonPublic | BindingFlags.Instance);

        private static readonly MethodInfo LateUpdate =
            typeof(ProceduralHumanoidAnimator).GetMethod("LateUpdate", BindingFlags.NonPublic | BindingFlags.Instance);

        private GameObject _human;

        [TearDown]
        public void TearDown()
        {
            if (_human != null)
            {
                Object.DestroyImmediate(_human);
            }
        }

        [Test]
        public void ATransformUnderABoneDestroyedAfterTheRigIsBuilt_LogsOnceAndHandsBackToTheAnimator()
        {
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            foreach (Collider collider in _human.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            Transform chest = FindDeep(_human.transform, "chest");
            Assert.IsNotNull(chest, "Human.prefab has no chest bone");
            GameObject attachment = new("Attachment");
            attachment.transform.SetParent(chest, false);

            ProceduralHumanoidAnimator body = _human.AddComponent<ProceduralHumanoidAnimator>();
            Awake.Invoke(body, null);
            body.Configure(AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath),
                AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath));
            body.DebugDraw = false;
            Assert.IsNotNull(body.Rig, "The procedural rig was not built.");
            Assert.IsNull(body.Rig.FirstDestroyedBone(), "nothing destroyed yet");
            LateUpdate.Invoke(body, null);

            Object.DestroyImmediate(attachment);
            Assert.That(body.Rig.FirstDestroyedBone(), Does.EndWith("chest/Attachment"));

            LogAssert.Expect(LogType.Error, new Regex("lost '.*chest/Attachment'"));
            LateUpdate.Invoke(body, null);
            Assert.IsFalse(body.enabled, "the body goes back to its Animator");
            LogAssert.NoUnexpectedReceived();
        }

        private static Transform FindDeep(Transform parent, string name)
        {
            foreach (Transform child in parent.GetComponentsInChildren<Transform>(true))
            {
                if (child.name == name)
                {
                    return child;
                }
            }

            return null;
        }
    }
}
