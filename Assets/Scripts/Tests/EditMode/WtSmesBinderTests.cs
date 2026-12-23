using System.Collections.Generic;
using NUnit.Framework;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.WardTakahashi;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The SMES terminal's buttons on the layout the game opens: each one sends its own control, and the locked terminal
    /// offers only the ID swipe.
    /// </summary>
    public sealed class WtSmesBinderTests
    {
        private readonly List<string> _sent = new();
        private EditorWindow _window;
        private WtSmesBinder _binder;

        [SetUp]
        public void SetUp()
        {
            _sent.Clear();
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MachineUiAssetPaths.SmesTemplate).CloneTree(_window.rootVisualElement);
            _binder = new WtSmesBinder(_window.rootVisualElement);
            _binder.BoolControlChanged += (id, on) => _sent.Add($"switch {id} {on}");
            _binder.NumericControlChanged += (id, step) => _sent.Add($"step {id} {step:+0;-0}");
            _binder.ActionControlChanged += (id, _) => _sent.Add($"action {id}");
        }

        [TearDown]
        public void TearDown()
        {
            _binder.Disconnect();
            _window.Close();
        }

        [Test]
        public void EachPort_SwitchesAndStepsItsOwnControl()
        {
            SmesInterfaceViewModel model = SmesInterfaceViewModel.CreateNominal();
            model.AccessGranted = true;
            model.InputEnabled = true;
            model.OutputEnabled = false;
            _binder.Bind(model);

            WtConsole console = _window.rootVisualElement.Q<WtConsole>();
            PressAll(console.Input);
            PressAll(console.Output);

            const byte input = MachineInterfaceControlIds.Smes.Input;
            const byte output = MachineInterfaceControlIds.Smes.Output;
            CollectionAssert.AreEqual(new[]
            {
                $"switch {input} False", $"step {input} -10", $"step {input} +10",
                $"switch {output} True", $"step {output} -10", $"step {output} +10",
            }, _sent);
        }

        [Test]
        public void LockedTerminal_HidesTheControls_AndSwipesTheId()
        {
            SmesInterfaceViewModel model = SmesInterfaceViewModel.CreateNominal();
            model.AccessGranted = false;
            _binder.Bind(model);

            VisualElement root = _window.rootVisualElement;
            Assert.AreEqual(DisplayStyle.None, root.Q<WtConsole>().Input.parent.style.display.value);
            Press(root.Q<Button>(className: "wt-prompt__swipe"));

            CollectionAssert.AreEqual(new[] { $"action {MachineInterfaceControlIds.Smes.ReadId}" }, _sent);
        }

        private static void PressAll(VisualElement port) => port.Query<Button>().ForEach(Press);

        private static void Press(Button button)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}
