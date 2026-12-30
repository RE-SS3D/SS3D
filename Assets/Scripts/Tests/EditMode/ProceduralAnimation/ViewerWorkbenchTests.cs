using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Entities.Humanoid.Procedural.Viewer;
using UnityEngine;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>
    /// The viewer's workbench (<see cref="ViewerWorkbench"/>): Holds, Actions, Seats and Floor are equal modes, each with its own plates and
    /// its own undo.
    /// </summary>
    public class ViewerWorkbenchTests
    {
        private GameObject _host;
        private ViewerWorkbench _bench;

        [SetUp]
        public void SetUp()
        {
            _host = new GameObject("Viewer");
            _bench = new ViewerWorkbench(_host.AddComponent<ProceduralAnimationViewer>());
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_host);

        [Test]
        public void ATextBox_CountsAsTyping_ItselfAndWhatIsInIt()
        {
            TextField box = new();

            Assert.IsTrue(ViewerWorkbenchPanel.IsTextInput(box), "the box is what the panel says has the focus");
            Assert.IsTrue(ViewerWorkbenchPanel.IsTextInput(box.Q<TextElement>()));
            Assert.IsFalse(ViewerWorkbenchPanel.IsTextInput(new Label()));
        }

        [Test]
        public void ARestartedBody_DoesNotDriftOnOrTurnToWhereItWalked()
        {
            const float Step = 0.02f;
            ViewerLocomotionDriver driver = new() { Tuning = new LocomotionTuning(5f, 0.8f, 0.7f, 0.5f, 15f, 3.5f, 4f, new MovementFeel()) };
            for (int i = 0; i < 50; i++)
            {
                driver.Tick(ViewerProgram.Manual, Vector2.down, false, false, 0f, null, Step);
            }

            Assert.Greater(driver.Velocity.magnitude, 0f, "it walks");
            driver.Position = Vector3.zero;
            driver.Yaw = 0f;
            driver.ResetProgram();
            for (int i = 0; i < 50; i++)
            {
                driver.Tick(ViewerProgram.Manual, Vector2.zero, false, false, 0f, null, Step);
            }

            Assert.AreEqual(Vector3.zero, driver.Position);
            Assert.AreEqual(0f, driver.Yaw);
        }

        [Test]
        public void EachModeOfTheViewer_HasOneEditMode_AndNoneShowsAtFirst()
        {
            List<ViewerMode> kinds = new();
            foreach (ViewerEditMode mode in _bench.Modes)
            {
                kinds.Add(mode.Kind);
                Assert.IsFalse(mode.Active);
            }

            CollectionAssert.AreEquivalent(new[] { ViewerMode.ItemHolds, ViewerMode.Actions, ViewerMode.Objects, ViewerMode.Floor }, kinds);
            Assert.AreEqual(ViewerMode.Animation, _bench.Mode);
        }

        [Test]
        public void EveryMode_BuildsATopBarAndAnInspectorOfItsOwn()
        {
            foreach (ViewerEditMode mode in _bench.Modes)
            {
                IViewerModePanel panel = mode.CreatePanel(new ViewerWidgets());
                VisualElement top = new();
                VisualElement middle = new();
                panel.BuildBar(top);
                panel.BuildInspector(middle);
                Assert.Greater(top.childCount, 0, $"{mode.Kind} has no top bar");
                Assert.Greater(middle.childCount, 0, $"{mode.Kind} has no inspector");
            }
        }

        [Test]
        public void AModeThatCannotStart_LeavesTheTestsShowing_AndSaysWhy()
        {
            _bench.SetMode(ViewerMode.Objects);

            Assert.AreEqual(ViewerMode.Animation, _bench.Mode);
            Assert.AreEqual(ViewerStatusKind.Error, _bench.StatusKind);
        }
    }
}
