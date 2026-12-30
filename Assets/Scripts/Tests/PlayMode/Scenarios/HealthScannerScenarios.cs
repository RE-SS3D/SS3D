using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using FishNet;
using FishNet.Connection;
using FishNet.Transporting;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Systems.Health;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.UI.MachineInterface;
using UnityEngine;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: a health scanner keeps reading its patient live after another viewer of it disconnected (playtest 2026-12-30: its tick threw from then on, for everyone who used it) · Not cheaper because: the readings run on the electricity tick and reach the screen over a TargetRpc
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Medical)]
    public sealed class HealthScannerScenarios : ScenarioFixture
    {
        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;

        [UnityTest]
        public IEnumerator AViewerWhoDisconnected_LeavesTheScannerWorking()
        {
            yield return Console.Expect("spawn HealthScanner hand", "spawned in hand");
            HealthScannerInterfaceController scanner = Body.GetComponent<Hands>().SelectedHand.ItemInHand.GetComponent<HealthScannerInterfaceController>();
            Vector3 chest = Body.GetComponentsInChildren<ZoneTargetCollider>(true)
                .First(zone => zone.Zone == BodyZone.Chest).GetComponent<Collider>().bounds.center;
            string refusal = Body.GetComponent<InteractionController>()
                .RunInteractionForTesting(Body.gameObject, chest, nameof(HealthScanInteraction), IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return WaitFor(() => Bleeding() == "NONE", "the screen opens on an unhurt patient", 3f);

            // A second client that scanned with it too, then lost its connection: FishNet tells the server, then resets the id.
            HumanHealthController patient = Body.GetComponent<HumanHealthController>();
            NetworkConnection other = new(InstanceFinder.NetworkManager, 4321, 0, true);
            Field<HashSet<NetworkConnection>>(typeof(MachineInterfaceBehaviour), scanner, "_viewers").Add(other);
            Dictionary<NetworkConnection, HumanHealthController> patients =
                Field<Dictionary<NetworkConnection, HumanHealthController>>(typeof(HealthScannerInterfaceController), scanner, "_patients");
            patients[other] = patient;
            typeof(MachineInterfaceBehaviour).GetMethod("HandleRemoteConnectionState", Private)!.Invoke(scanner,
                new object[] { other, new RemoteConnectionStateArgs(RemoteConnectionState.Stopped, other.ClientId, 0) });
            other.ClientId = NetworkConnection.UNSET_CLIENTID_VALUE;

            yield return Console.Expect($"hurt {ServerHelpers.LocalCkey} {BodyZone.LeftLeg} 30 0", "Player hurt");
            yield return WaitFor(() => patient.Snapshot.IsZoneBleeding(BodyZone.LeftLeg), "the leg bleeds");
            yield return WaitFor(() => Bleeding() is not (null or "NONE"), "the screen still follows the patient", 3f);
            Assert.AreEqual(1, patients.Count, "only the viewer still here is kept");
        }

        private static T Field<T>(System.Type type, object owner, string name) => (T)type.GetField(name, Private)!.GetValue(owner);

        private static string Bleeding() =>
            Object.FindObjectsByType<UIDocument>(FindObjectsSortMode.None)
                .Select(document => document.rootVisualElement?.Q<Label>("bleed-value"))
                .FirstOrDefault(label => label != null)?.text;
    }
}
