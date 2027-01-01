using System.Reflection;
using NUnit.Framework;
using SS3D.Rendering.URP;
using SS3D.Systems.Interactions;
using SS3D.Systems.Selection;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    public sealed class InteractionSilhouetteTests
    {
        private GameObject _root;
        private Renderer _body;
        private Renderer _auxiliary;
        private Renderer _nested;
        private InteractionOutlineView _view;

        [SetUp]
        public void SetUp()
        {
            HoverHints.SetEnabled(true);
            _root = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Selectable selectable = _root.AddComponent<Selectable>();
            _body = _root.GetComponent<Renderer>();
            _auxiliary = AddPart();
            _auxiliary.renderingLayerMask |= SelectionRenderingLayers.ExcludeFromSelectionPick;
            _nested = AddPart();
            _nested.gameObject.AddComponent<Selectable>();
            _view = InteractionOutlineView.GetOrCreate(selectable);
        }

        [TearDown]
        public void TearDown()
        {
            _view.SetState(InteractionOutlineView.OutlineState.Hidden);
            HoverHints.SetEnabled(true);
            Object.DestroyImmediate(_root);
        }

        [Test]
        public void HoverOutlinesOnlyTheObjectsOwnParts_UntilHidden()
        {
            _view.SetState(InteractionOutlineView.OutlineState.Available);
            Assert.That(InteractionSilhouettes.IsShown(_body), Is.True);
            Assert.That(InteractionSilhouettes.IsShown(_auxiliary), Is.False, "left out of the pick, so out of the rim");
            Assert.That(InteractionSilhouettes.IsShown(_nested), Is.False, "another selectable has its own outline");

            _view.SetState(InteractionOutlineView.OutlineState.Hidden);
            Assert.That(InteractionSilhouettes.IsShown(_body), Is.False);
        }

        [Test]
        public void HoverHintsOff_HidesHoverButKeepsTheAimMark()
        {
            HoverHints.SetEnabled(false);
            _view.SetState(InteractionOutlineView.OutlineState.Available);
            Assert.That(InteractionSilhouettes.IsShown(_body), Is.False);

            _view.SetState(InteractionOutlineView.OutlineState.AimReady);
            Assert.That(InteractionSilhouettes.IsShown(_body), Is.True);
        }

        [Test]
        public void DisabledWhileHovered_LosesItsRim_AndCanBeHoveredAgain()
        {
            _view.SetState(InteractionOutlineView.OutlineState.Available);
            Call("OnDisabled");
            Assert.That(InteractionSilhouettes.IsShown(_body), Is.False);

            Call("OnEnabled");
            Assert.That(InteractionSilhouettes.IsShown(_body), Is.False, "nothing hovers it yet");

            _view.SetState(InteractionOutlineView.OutlineState.Available);
            Assert.That(InteractionSilhouettes.IsShown(_body), Is.True);
        }

        private void Call(string method) =>
            typeof(InteractionOutlineView).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(_view, null);

        private Renderer AddPart()
        {
            GameObject part = GameObject.CreatePrimitive(PrimitiveType.Cube);
            part.transform.SetParent(_root.transform, false);
            return part.GetComponent<Renderer>();
        }
    }
}
