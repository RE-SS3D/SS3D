using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    // Guards: a body's Animator turning back on, or a layer weight lost, when several systems ask at once.
    public class BodyAnimatorTests
    {
        private const string HumanPrefabPath = "Assets/Content/WorldObjects/Entities/Humanoids/Human/Human.prefab";
        private const int UpperBody = 1;

        private GameObject _human;
        private Animator _animator;
        private BodyAnimator _body;

        [SetUp]
        public void SetUp()
        {
            _human = Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(HumanPrefabPath));
            _animator = _human.GetComponent<Animator>();
            _animator.enabled = true;
            _animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            _animator.Update(0f);
            _body = BodyAnimator.Of(_animator);
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_human);

        [Test]
        public void Animator_StaysOffUntilTheLastReasonIsGone()
        {
            _body.SuppressPosing(BodyAnimator.Suppression.DrawnProcedurally, true);
            _body.SuppressPosing(BodyAnimator.Suppression.Fallen, true);
            _body.SuppressPosing(BodyAnimator.Suppression.Fallen, false);
            Assert.IsFalse(_animator.enabled, "The procedural body still draws the bones");
            _body.SuppressPosing(BodyAnimator.Suppression.DrawnProcedurally, false);
            Assert.IsTrue(_animator.enabled);
        }

        [Test]
        public void LyingBody_KeepsItsLayer_WhenNobodySits()
        {
            _body.ShowFullBody(BodyAnimator.FullBody.Lying, true);
            _body.ShowFullBody(BodyAnimator.FullBody.Seated, false);
            Assert.AreEqual(1f, _animator.GetLayerWeight(DownedAnimation.Layer));
            _body.ShowFullBody(BodyAnimator.FullBody.Lying, false);
            Assert.AreEqual(0f, _animator.GetLayerWeight(DownedAnimation.Layer));
        }

        [Test]
        public void SampledState_ShowsAlone_ThenTheLastWeightsAskedForComeBack()
        {
            _body.SetLayerWeight(UpperBody, 1f);
            _body.SuppressPosing(BodyAnimator.Suppression.Fallen, true);
            _body.SampleStart(GetUpAnimation.All[0].StateName, 0);
            Assert.IsFalse(_animator.enabled, "Sampling leaves the Animator as it was");
            Assert.AreEqual(0f, _animator.GetLayerWeight(UpperBody));

            _body.SetLayerWeight(UpperBody, 0.5f);
            Assert.AreEqual(0f, _animator.GetLayerWeight(UpperBody), "The weight waits while one state shows alone");
            _body.ShowAllLayers();
            Assert.AreEqual(0.5f, _animator.GetLayerWeight(UpperBody));
        }

        [Test]
        public void SeatLeftDuringAFall_DoesNotComeBackWithTheGetUp()
        {
            _body.ShowFullBody(BodyAnimator.FullBody.Seated, true);
            _body.SuppressPosing(BodyAnimator.Suppression.Fallen, true);
            _body.ShowFullBody(BodyAnimator.FullBody.Seated, false);
            _body.SampleStart(GetUpAnimation.All[0].StateName, 0);
            _body.SuppressPosing(BodyAnimator.Suppression.Fallen, false);
            _body.ShowAllLayers();
            Assert.AreEqual(0f, _animator.GetLayerWeight(DownedAnimation.Layer));
        }
    }
}
