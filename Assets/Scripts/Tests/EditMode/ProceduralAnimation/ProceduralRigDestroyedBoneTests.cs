using System.Reflection;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Systems.Entities.Character;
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

        private static readonly FieldInfo UnposedSeconds =
            typeof(ProceduralHumanoidAnimator).GetField("_unposedSeconds", BindingFlags.NonPublic | BindingFlags.Instance);

        private GameObject _human;

        /// <summary>One game frame through LateUpdate (and its guard). Edit Mode's clock stands still, so give it the frame's time.</summary>
        private static void Frame(ProceduralHumanoidAnimator body)
        {
            UnposedSeconds.SetValue(body, 1f / 60f);
            LateUpdate.Invoke(body, null);
        }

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

            // Before the first pose, which walks every bound Transform (it measures the stance and caches the upper body).
            Object.DestroyImmediate(attachment);
            Assert.That(body.Rig.FirstDestroyedBone(), Does.EndWith("chest/Attachment"));

            // The floor layer (a collapse) is what reads the bound Transforms every frame.
            body.BodyState = new ProceduralBodyState { Presentation = ProceduralPresentation.Collapsed };
            LogAssert.Expect(LogType.Error, new Regex("lost '.*chest/Attachment'"));
            Frame(body);
            Assert.IsFalse(body.enabled, "the body goes back to its Animator");
            LogAssert.NoUnexpectedReceived();
        }

        /// <summary>
        /// The case that hit it: on a client the appearance arrives before the procedural body is added, so the eyebrows sit under
        /// the head when the rig is built, and the next appearance respawns them. The rig leaves the style sockets out.
        /// </summary>
        [Test]
        public void StyleMeshesThereWhenTheRigIsBuilt_AreNotBound_SoRestylingKeepsTheBody()
        {
            const string eyebrowsPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/HumanHair/Eyebrows/HumanEyebrowsDefault.prefab";
            GameObject eyebrows = AssetDatabase.LoadAssetAtPath<GameObject>(eyebrowsPath);
            Assert.IsNotNull(eyebrows, eyebrowsPath);
            _human = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPath));
            foreach (Collider collider in _human.GetComponentsInChildren<Collider>(true))
            {
                collider.enabled = false;
            }

            HumanoidStyleApplier.ApplyFace(_human, Color.white, Color.blue, eyebrows, Color.black);
            Assert.IsNotNull(FindDeep(_human.transform, "EyebrowSocket"), "the eyebrows were not spawned");

            ProceduralHumanoidAnimator body = _human.AddComponent<ProceduralHumanoidAnimator>();
            Awake.Invoke(body, null);
            body.Configure(AssetDatabase.LoadAssetAtPath<HumanoidKeyPoseLibrary>(KeyPosesPath),
                AssetDatabase.LoadAssetAtPath<HumanoidActionLibrary>(ActionsPath));
            body.DebugDraw = false;

            // Respawned after the rig is built, as on the client that hit it; then collapsed, as there (shot into a ragdoll).
            HumanoidStyleApplier.ApplyFace(_human, Color.white, Color.blue, eyebrows, Color.black);
            Frame(body);
            body.BodyState = new ProceduralBodyState { Presentation = ProceduralPresentation.Collapsed };
            Frame(body);
            Frame(body);

            Assert.IsNull(body.Rig.FirstDestroyedBone(), "the rig bound a style mesh");
            Assert.IsTrue(body.enabled, "the body still poses");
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
