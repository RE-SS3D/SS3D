using System.Collections;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Area;
using SS3D.Systems.Combat;
using SS3D.Systems.Electricity;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>The wires behind an APC's hatch (electricity.md §4, hacking-interface.md §8), worked in the test room.</summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Power)]
    public class ApcWireScenarios : ScenarioFixture
    {
        private ApcController _apc;
        private MachineWiring _wiring;
        private Hand _hand;

        // Guards: a cut power wire darkens the APC's room and mending it lights it again, a cut lighting wire holds only that channel off against its switch, and the ID wire opens and kills the lock (MachineWiring on the APC prefab, ApcController as IWiredApc) · Not cheaper because: the room's lights read the wiring through the live APC, area registry and electricity tick
        [UnityTest]
        public IEnumerator CuttingAndMendingItsWires_DarkensAndRelightsTheRoom()
        {
            yield return FindApc();
            LightPower[] lights = LightsOf(_apc);
            yield return WaitFor(() => lights.All(IsLit), "the room is lit from its APC", 10f);
            WearInsulatedGloves();
            _wiring.Panel.ServerSetOpen(true);

            StringAssert.EndsWith("they take it.", Work(WireVerb.Cut, WireJob.Power).Message);
            Assert.AreEqual(ApcControlFlags.None, _apc.Channels, "Shorted, it feeds nothing");
            Assert.AreEqual(0f, _apc.AddPowerKw(1f, 1f), "and its cell doesn't charge");
            yield return WaitFor(() => !lights.Any(IsLit), "the room loses its APC lighting", 3f);
            Work(WireVerb.Mend, WireJob.Power);
            yield return WaitFor(() => lights.All(IsLit), "mended, the lights return", 5f);

            Work(WireVerb.Cut, WireJob.Lighting);
            Assert.AreEqual(ApcControlFlags.Equipment | ApcControlFlags.Environment, _apc.Channels, "Only the lights are cut");
            PrivateFields.Set(_apc, "_accessGranted", true);
            Assert.IsFalse(Switch(MachineInterfaceControlIds.Apc.Lighting, ApcChannelSetting.On), "The switch of a cut channel is dead");
            Assert.IsTrue(Switch(MachineInterfaceControlIds.Apc.Equipment, ApcChannelSetting.Off), "the others work");
            Work(WireVerb.Mend, WireJob.Lighting);
            yield return WaitFor(() => lights.All(IsLit), "the lights return again", 5f);

            Work(WireVerb.Cut, WireJob.IdScan);
            Assert.IsFalse(Unlocked, "A cut ID wire locks the controls");
            Work(WireVerb.Mend, WireJob.IdScan);
            Assert.IsFalse(Unlocked, "and mending it leaves them locked");
            Work(WireVerb.Pulse, WireJob.IdScan);
            Assert.IsTrue(Unlocked, "A pulse unlocks them without a card");
            Switch(MachineInterfaceControlIds.Apc.ReadId, ApcChannelSetting.Off);
            Assert.IsFalse(Unlocked, "The lock button locks them again");
            yield return Hold(1f);
            Assert.IsFalse(Unlocked, "and started no scan");
        }

        // Guards: a click with a screwdriver opens the APC's hatch, not its screen; the hatch and the cell cover are never open together; bare hands on a power wire are shocked · Not cheaper because: the click's order comes from every live component on the APC prefab, and the shock lands on a live body
        [UnityTest]
        public IEnumerator HatchAndCover_AreNeverOpenTogether_AndBareHandsAreShocked()
        {
            yield return FindApc();
            ApcCover cover = _apc.GetComponent<ApcCover>();
            yield return Take(Items.ScrewdriverBlue);
            Assert.AreEqual("ScrewPanelInteraction", Click(), "A screwdriver means the screws");
            cover.ServerSetOpen(true);
            Assert.AreNotEqual("ScrewPanelInteraction", Click(), "The open cover keeps the hatch shut");
            cover.ServerSetOpen(false);
            Assert.IsNull(Run("ScrewPanelInteraction"));
            yield return WaitFor(() => _wiring.Panel.IsOpen, "the hatch opens", 3f);

            yield return Take(Items.Crowbar);
            Assert.AreNotEqual("PryApcCoverInteraction", Click(), "The open hatch keeps the cover shut");

            yield return Take(Items.Wirecutters);
            Assert.AreEqual("WorkWiresInteraction", Click(), "Cutters go to the wires");
            Assert.AreEqual(ShockOutcome.Shocked, Work(WireVerb.Cut, WireJob.Power).Shock);
            yield return WaitFor(() => Body.GetComponent<Ragdoll>().IsKnockedDown, "the shock floors them", 3f);
        }

        private bool Unlocked => (bool)typeof(AccessGatedMachineInterfaceBehaviour)
            .GetProperty("AccessGranted", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(_apc);

        private Vector3 Face => _apc.GetComponent<Collider>().bounds.center;

        private static bool IsLit(LightPower light) => light.Visual == LightPower.FixtureVisual.Normal;

        private bool Switch(byte control, ApcChannelSetting setting) => (bool)typeof(ApcController)
            .GetMethod("ApplyActionControl", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(_apc, new object[] { control, (int)setting });

        private string Click() => Body.GetComponent<InteractionController>().ClickForTesting(_apc.gameObject, Face);

        private string Run(string interaction) =>
            Body.GetComponent<InteractionController>().RunInteractionForTesting(_apc.gameObject, Face, interaction, IntentType.Help);

        private WireActResult Work(WireVerb verb, WireJob job)
        {
            int wire = WireSets.For(WireKind.Apc).ToList().FindIndex(spec => spec.Job == job);
            WireActResult result = _wiring.ServerAct(Body, verb, wire);
            Assert.IsTrue(result.Done, $"{verb} {job}: {result.Message}");
            return result;
        }

        private IEnumerator FindApc()
        {
            ChangesRoom = true;
            _apc = Object.FindObjectsByType<ApcController>(FindObjectsSortMode.None).First();
            _wiring = _apc.GetComponent<MachineWiring>();
            Vector3 stand = _apc.transform.position + _apc.transform.forward;
            Teleport(Body, new Vector3(stand.x, Body.transform.position.y, stand.z));
            Body.transform.rotation = Quaternion.LookRotation(-_apc.transform.forward);
            EmptyHands(Body);
            Hands hands = Body.GetComponent<Hands>();
            _hand = TwoHandedWeaponRules.FindHand(hands, HandSide.Right);
            hands.ServerSelectHand(_hand);
            yield return Hold(0.5f);
            Physics.SyncTransforms();
        }

        private IEnumerator Take(string item)
        {
            EmptyHands(Body);
            yield return Hold(0.2f);
            Assert.IsTrue(_hand.Container.AddItem(SubSystems.Get<ItemSubSystem>().SpawnItem(item, Body.transform.position, Quaternion.identity)));
            yield return Hold(0.3f);
        }

        private void WearInsulatedGloves()
        {
            Assert.IsTrue(Body.TryGetHumanInventory(out HumanInventory inventory));
            AttachedContainer slot = inventory.Containers.First(container => container.Type == ContainerType.GloveLeft);
            foreach (Item worn in slot.Items.ToList())
                worn.Delete();

            Assert.IsTrue(slot.AddItem(SubSystems.Get<ItemSubSystem>().SpawnItem(Items.GloveInsulated, Body.transform.position, Quaternion.identity)));
            Assert.IsTrue(Electrocution.IsInsulated(Body));
        }

        private static LightPower[] LightsOf(ApcController apc)
        {
            AreaSubSystem areas = SubSystems.Get<AreaSubSystem>();
            Assert.IsTrue(areas.TryResolveAreaIdForDevice(apc.GetComponent<PlacedTileObject>(), out AreaId apcArea));
            LightPower[] lights = Object.FindObjectsByType<LightPower>(FindObjectsSortMode.None)
                .Where(light => areas.TryResolveAreaIdForDevice(light.GetComponent<PlacedTileObject>(), out AreaId id) && id == apcArea)
                .ToArray();
            Assert.IsNotEmpty(lights, "The APC's room has light fixtures");
            return lights;
        }
    }
}
