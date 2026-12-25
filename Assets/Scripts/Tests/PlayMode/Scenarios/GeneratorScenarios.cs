using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using SS3D.UI.MachineInterface.Components;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: a generator starts fuelled, runs from its panel, gives its fuel back, runs dry, and blows up without its limiter · Not cheaper because: the fuel is a networked stack in a hidden container, the panel is a networked screen, and the blast goes through the live tile map
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Generator)]
    public sealed class GeneratorScenarios : ScenarioFixture
    {
        private static readonly Vector3 Cell = new(0f, 0f, -2f);

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator Panel_RunsIt_EjectsItsFuel_AndItRunsDry()
        {
            ChangesRoom = true;
            yield return PlaceGenerator();
            FuelPowerGenerator generator = Find();
            Assert.AreEqual(GeneratorRules.MappedSheets, generator.Sheets, "a mapped one starts with fuel");
            Assert.IsFalse(generator.IsRunning);

            GeneratorInterfaceController panel = generator.GetComponent<GeneratorInterfaceController>();
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            EmptyHands(Body);
            panel.ServerHandleOpenRequest(new InteractionEvent(hand, panel));
            yield return WaitFor(() => OpenDevice() is { ScreenOff: false }, "the panel opens", 3f);
            yield return Hold(0.3f);

            Press(OpenDevice().Q<Button>("level-3"));
            yield return WaitFor(() => generator.PowerLevel == 3, "the level reaches the generator", 3f);
            Flip(OpenDevice().Q<ToggleSwitch>("power-toggle"));
            yield return WaitFor(() => generator.IsRunning, "the switch starts it", 3f);
            Assert.AreEqual(30f, generator.PowerProduction);
            yield return WaitFor(() => generator.Sheets == GeneratorRules.MappedSheets - 1, "it takes its first sheet", 3f);
            Assert.IsNull(generator.ServerFuelToEject(), "running, it keeps its fuel");

            Flip(OpenDevice().Q<ToggleSwitch>("power-toggle"));
            yield return WaitFor(() => !generator.IsRunning, "and stops it", 3f);
            yield return WaitFor(() => OpenDevice()?.Q<Button>("eject") is { enabledInHierarchy: true }, "the panel offers eject", 3f);
            Press(OpenDevice().Q<Button>("eject"));
            yield return WaitFor(() => generator.Sheets == 0, "eject empties the bay", 3f);
            Item stack = Object.FindObjectsByType<Item>(FindObjectsSortMode.None)
                .Single(item => AssemblyToolCheck.ResolveAssetName(item) == "PlasmaSheet");
            Assert.AreEqual(GeneratorRules.MappedSheets - 1, stack.StackCount, "every sheet comes out");
            Assert.IsNull(stack.Container);

            Assert.IsTrue(generator.MayTurnOn, "the sheet it was burning is still in there");
            Assert.IsTrue(generator.ServerSetRunning(true));
            PrivateFields.Set(generator, "_burning", 0.001f);
            yield return WaitFor(() => !generator.IsRunning, "it runs dry and stops", 3f);
            Assert.IsFalse(generator.MayTurnOn);
            Assert.AreEqual(0f, generator.PowerProduction);

            Assert.IsTrue(hand.Container.AddItem(stack), "the sheets fit a hand");
            yield return Hold(0.2f);
            InteractionController interactions = Body.GetComponent<InteractionController>();
            string refusal = interactions.RunInteractionForTesting(generator.gameObject, generator.transform.position + Vector3.up * 0.25f,
                nameof(LoadGeneratorFuelInteraction), IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => generator.Sheets == GeneratorRules.MappedSheets - 1, "loading by hand puts them back", 3f);
            Assert.IsTrue(hand.ItemInHand == null, "and takes them out of the hand");
            panel.RequestClose();
            yield return WaitFor(() => OpenDevice() == null, "the panel closes", 3f);
        }

        [UnityTest]
        public IEnumerator WithoutItsLimiter_ItOverheats_AndTheBlastTakesIt()
        {
            ChangesRoom = true;
            yield return PlaceGenerator();
            FuelPowerGenerator generator = Find();

            // The limiter comes out through a real multitool click, and only with the hatch open.
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            EmptyHands(Body);
            Assert.IsNotNull(SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Multitool, hand.Container));
            yield return Hold(0.2f);
            Assert.IsNotNull(ClickLimiter(generator), "with the hatch shut there is nothing to work on");
            generator.GetComponent<MaintenancePanel>().ServerSetOpen(true);
            yield return Hold(0.2f);
            string refusal = ClickLimiter(generator);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => generator.LimiterOff, "the multitool takes the limiter out", 6f);
            generator.ServerSetLimiterOff(false);

            Teleport(Body, new Vector3(2f, Body.transform.position.y, 2f));
            Assert.IsTrue(generator.ServerSetRunning(true));
            generator.ServerSetLevel(GeneratorRules.OverdriveLevel);
            Assert.AreEqual(GeneratorRules.MaxSafeLevel, generator.PowerLevel, "the limiter holds it at four");

            generator.ServerSetLimiterOff(true);
            generator.ServerSetLevel(GeneratorRules.OverdriveLevel);
            Assert.AreEqual(50f, generator.PowerProduction);
            generator.ServerSetLimiterOff(false);
            Assert.AreEqual(GeneratorRules.MaxSafeLevel, generator.PowerLevel, "refitted, it drops back");

            generator.ServerSetLimiterOff(true);
            generator.ServerSetLevel(GeneratorRules.OverdriveLevel);
            PrivateFields.Set(generator, "_heat", 330);
            yield return WaitFor(() => generator == null, "it blows up", 6f);
            yield return Hold(0.5f);
            Assert.IsFalse(Object.FindObjectsByType<Item>(FindObjectsSortMode.None)
                .Any(item => AssemblyToolCheck.ResolveAssetName(item) == "PlasmaSheet"), "its fuel went with it");
        }

        private IEnumerator PlaceGenerator()
        {
            Teleport(Body, new Vector3(0f, Body.transform.position.y, -1f));
            Body.transform.rotation = Quaternion.LookRotation(Vector3.back);
            TileObjectSo so = (TileObjectSo)Tiles.GetAsset(AssemblyNames.PacManGenerator);
            Assert.IsTrue(Tiles.Construction.TryPlaceTile(so, Cell, Direction.North, replaceExisting: false).Success);
            yield return Hold(0.5f);
            Physics.SyncTransforms();
        }

        private string ClickLimiter(FuelPowerGenerator generator) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(generator.gameObject,
                generator.transform.position + Vector3.up * 0.25f, "GeneratorLimiterInteraction", IntentType.Help);

        private static FuelPowerGenerator Find() =>
            Object.FindObjectsByType<FuelPowerGenerator>(FindObjectsSortMode.None)
                .OrderBy(generator => Vector3.Distance(generator.transform.position, Cell)).First();

        private static DiegeticDeviceShell OpenDevice() =>
            Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
                .Select(document => document.rootVisualElement?.Q<DiegeticDeviceShell>())
                .FirstOrDefault(shell => shell != null);

        private static void Press(Button button)
        {
            using NavigationSubmitEvent submit = NavigationSubmitEvent.GetPooled();
            submit.target = button;
            button.SendEvent(submit);
        }

        private static void Flip(ToggleSwitch toggle)
        {
            VisualElement track = toggle.Q(className: "toggle-switch__track");
            using ClickEvent click = ClickEvent.GetPooled();
            click.target = track;
            track.SendEvent(click);
        }
    }
}
