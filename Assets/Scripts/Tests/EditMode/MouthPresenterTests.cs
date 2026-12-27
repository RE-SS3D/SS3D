using NUnit.Framework;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Smoking;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// A smoke in the mask slot hangs from the lips of the real body (smoking.md §2). The head part has an Animator of its own, and
    /// a smoke that takes that one for the body's ends up in the slot's spot by the neck, with no error.
    /// </summary>
    public sealed class MouthPresenterTests
    {
        private const string Human = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const string Smokes = "Assets/Content/WorldObjects/Items/Consumable/Chemical/Drugs/";

        private GameObject _human;
        private GameObject _smoke;

        [TearDown]
        public void TearDown()
        {
            Object.DestroyImmediate(_smoke);
            Object.DestroyImmediate(_human);
        }

        [TestCase("Cigar")]
        [TestCase("Cigarette")]
        public void ASmoke_HangsFromTheHead_WithItsSocketOnTheLips(string smoke)
        {
            _human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Human));
            _smoke = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Smokes + smoke + ".prefab"));
            Transform head = _human.GetComponent<Animator>().GetBoneTransform(HumanBodyBones.Head);

            _human.GetComponentInChildren<MouthPresenter>(true).Present(_smoke.GetComponent<Item>(), null);

            Assert.AreSame(head, _smoke.transform.parent, "Hangs from the head bone, so it follows the head");
            Assert.IsTrue(MouthPresenter.TryGetLips(_human.transform, out Vector3 breath, out Vector3 ahead), "A breath has lips to come from");
            Transform socket = _smoke.GetComponent<SmokableVisuals>().MouthSocket;
            Assert.Less(Vector3.Distance(socket.position, breath), 0.02f, "Its socket is on the lips, just behind where the breath starts");
            Assert.Less(Vector3.Angle(socket.forward, ahead), 1f, "It points straight ahead");
        }
    }
}
