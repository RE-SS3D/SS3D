using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Electricity;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.WardTakahashi;
using UnityEditor;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The APC terminal on the layout the game opens: each switch sends its own control, a locked one keeps its readings and
    /// only its switches go dead, and the status line says what is wrong with the room's power.
    /// </summary>
    public sealed class WtApcBinderTests
    {
        private readonly List<string> _sent = new();
        private EditorWindow _window;
        private WtApcBinder _binder;

        [SetUp]
        public void SetUp()
        {
            _sent.Clear();
            _window = ScriptableObject.CreateInstance<EditorWindow>();
            _window.Show();
            AssetDatabase.LoadAssetAtPath<VisualTreeAsset>(MachineUiAssetPaths.ApcTemplate).CloneTree(_window.rootVisualElement);
            _binder = new WtApcBinder(_window.rootVisualElement);
            _binder.BoolControlChanged += (id, on) => _sent.Add($"switch {id} {on}");
            _binder.ActionControlChanged += (id, value) => _sent.Add($"action {id} {value}");
        }

        [TearDown]
        public void TearDown()
        {
            _binder.Disconnect();
            _window.Close();
        }

        [Test]
        public void EverySwitch_SendsItsOwnControl()
        {
            ApcInterfaceViewModel model = ApcInterfaceViewModel.CreateNominal();
            model.AccessGranted = true;
            model.ChargeModeOn = false;
            _binder.Bind(model);

            Screen.Query<Button>().ForEach(Press);

            const int auto = (int)ApcChannelSetting.Auto;
            const int on = (int)ApcChannelSetting.On;
            const int off = (int)ApcChannelSetting.Off;
            List<string> expected = new()
            {
                $"action {MachineInterfaceControlIds.Apc.ReadId} 0",
                $"switch {MachineInterfaceControlIds.Apc.MainBreaker} False",
                $"switch {MachineInterfaceControlIds.Apc.ChargeMode} True",
            };
            foreach (byte channel in new[] { MachineInterfaceControlIds.Apc.Equipment, MachineInterfaceControlIds.Apc.Lighting, MachineInterfaceControlIds.Apc.Environment })
            {
                expected.AddRange(new[] { $"action {channel} {auto}", $"action {channel} {on}", $"action {channel} {off}" });
            }

            CollectionAssert.AreEqual(expected, _sent);
        }

        [Test]
        public void LockedTerminal_KeepsItsReadings_AndOffersOnlyTheIdSwipe()
        {
            _binder.Bind(ApcInterfaceViewModel.CreateNominal());

            List<Button> live = Screen.Query<Button>().Where(button => button.enabledSelf).ToList();
            Assert.AreEqual(1, live.Count, "only the lock's button");
            Assert.IsTrue(live[0].ClassListContains("wt-lock__button"));
            Assert.AreEqual("EXTERNAL POWER", Word("main-breaker"), "the readings stay");
        }

        [TestCase(false, true, 0.9f, ApcPowerState.Nominal, "BREAKER OFF")]
        [TestCase(true, true, 0.9f, ApcPowerState.Nominal, "ROOM POWERED")]
        [TestCase(true, true, 0.5f, ApcPowerState.Overload, "ON CELL")]
        [TestCase(true, true, 0.1f, ApcPowerState.Critical, "POWER FAILURE")]
        [TestCase(true, false, 0f, ApcPowerState.Critical, "POWER FAILURE")]
        public void StatusLine(bool breaker, bool fed, float charge, ApcPowerState state, string expected)
        {
            ApcInterfaceViewModel model = ApcInterfaceViewModel.CreateNominal();
            model.MainBreakerOn = breaker;
            model.EquipmentOn = model.LightingOn = model.EnvironmentOn = fed && breaker;
            model.BatteryCharge = charge;
            model.State = state;
            _binder.Bind(model);

            Assert.AreEqual(expected, Screen.Q<WtGlowText>(className: "wt-status__text").Text);
        }

        [Test]
        public void AChannelSwitchedOnButNotFed_IsCut_AndOneSwitchedOffIsOff()
        {
            ApcInterfaceViewModel model = ApcInterfaceViewModel.CreateNominal();
            model.EquipmentOn = false;
            model.LightingOn = false;
            model.LightingSetting = ApcChannelSetting.Off;
            _binder.Bind(model);

            Assert.AreEqual("CUT", WordOf(Screen.Equipment));
            Assert.AreEqual("OFF", WordOf(Screen.Lighting));
            Assert.AreEqual("ON", WordOf(Screen.Environment));
        }

        [Test]
        public void ShortedWiring_IsNotBlamedOnTheCell()
        {
            ApcInterfaceViewModel model = ApcInterfaceViewModel.CreateNominal();
            model.Shorted = true;
            model.PredictFed();
            Assert.IsFalse(model.EquipmentOn || model.LightingOn || model.EnvironmentOn, "no switch feeds anything");
            _binder.Bind(model);

            Assert.AreEqual("POWER FAILURE", Screen.Q<WtGlowText>(className: "wt-status__text").Text);
            Assert.AreEqual("WIRING SHORTED", Screen.Q<Label>(className: "wt-status__note").text);
        }

        [Test]
        public void ALowCellThatCutsTheLastChannel_IsNoEmptyCell()
        {
            ApcInterfaceViewModel model = ApcInterfaceViewModel.CreateNominal();
            model.LightingSetting = model.EnvironmentSetting = ApcChannelSetting.Off;
            model.EquipmentOn = model.LightingOn = model.EnvironmentOn = false;
            model.BatteryCharge = 0.25f;
            _binder.Bind(model);

            Assert.AreEqual("ROOM OFF", Screen.Q<WtGlowText>(className: "wt-status__text").Text);
        }

        [Test]
        public void APressTheServerHasNotAnswered_FeedsWhatTheCellAllows()
        {
            ApcInterfaceViewModel model = ApcInterfaceViewModel.CreateNominal();
            model.AccessGranted = true;
            model.MainBreakerOn = model.EquipmentOn = model.LightingOn = model.EnvironmentOn = false;
            model.LightingSetting = ApcChannelSetting.Off;
            model.Shed = ApcControlFlags.Equipment;
            IMachineOptimisticControlHandler client = Client();

            client.ApplyBool(model, MachineInterfaceControlIds.Apc.MainBreaker, true, default);
            _binder.Bind(model);
            Assert.AreEqual("CUT", WordOf(Screen.Equipment), "the low cell still cuts it");
            Assert.AreEqual("OFF", WordOf(Screen.Lighting));
            Assert.AreEqual("ON", WordOf(Screen.Environment));

            client.ApplyAction(model, MachineInterfaceControlIds.Apc.Lighting, (int)ApcChannelSetting.Auto, default);
            client.ApplyAction(model, MachineInterfaceControlIds.Apc.Equipment, (int)ApcChannelSetting.On, default);
            _binder.Bind(model);
            Assert.AreEqual("ON", WordOf(Screen.Lighting));
            Assert.AreEqual("ON", WordOf(Screen.Equipment), "On holds against a low cell");
        }

        [Test]
        public void Locking_WaitsForTheServer_AndUnlockingShowsTheScanAtOnce()
        {
            ApcInterfaceViewModel model = ApcInterfaceViewModel.CreateNominal();
            model.AccessGranted = true;
            Client().ApplyAction(model, MachineInterfaceControlIds.Apc.ReadId, 0, default);
            Assert.IsTrue(model.AccessGranted, "it may be refused");

            model.AccessGranted = false;
            Client().ApplyAction(model, MachineInterfaceControlIds.Apc.ReadId, 0, default);
            Assert.IsTrue(model.AccessScanning);
        }

        private static IMachineOptimisticControlHandler Client()
        {
            MachineOptimisticControlRegistry.EnsureRegistered();
            Assert.IsTrue(MachineOptimisticControlRegistry.TryGet(typeof(ApcInterfaceViewModel), out IMachineOptimisticControlHandler handler));
            return handler;
        }

        private WtApcScreen Screen => _window.rootVisualElement.Q<WtApcScreen>();

        private string Word(string switchName) => WordOf(Screen.Q<Button>(switchName).parent);

        private static string WordOf(VisualElement row) => row.Q(className: "wt-row__word").Q<WtGlowText>().Text;

        private static void Press(Button button)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }
    }
}
