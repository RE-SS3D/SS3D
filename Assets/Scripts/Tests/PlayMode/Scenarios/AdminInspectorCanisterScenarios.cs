using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Systems.Admin;
using SS3D.Systems.Admin.Inspector;
using SS3D.Systems.Atmospherics.Canisters;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: the admin inspector's Canister kind on a placed canister: heating it past its limit makes it strain and shows
    // so, undoing the heat stops it, and setting its pressure scales its gas (CanisterInspectorKind,
    // CanisterContents.SetKelvinNow and SetPressureNow) · Not cheaper because: the edits go through the live server's ledger
    // and the strain through the atmos tick
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Atmos)]
    public class AdminInspectorCanisterScenarios : ScenarioFixture
    {
        private const string Admin = "scenario";

        private static AdminInspectorSubSystem Inspector => SubSystems.Get<AdminInspectorSubSystem>();

        [UnityTest]
        public IEnumerator Canister_Heated_Strains_AndUndoCoolsItAgain()
        {
            ChangesRoom = true;
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("CanisterNitrogen"),
                new Vector3(1f, 0f, 1f), Direction.North, replaceExisting: false);
            Assert.IsTrue(placed.Success, "the canister can be placed");
            GasCanister canister = placed.Instance.GetComponent<GasCanister>();
            yield return Hold(0.5f);

            InspectTarget target = InspectTarget.ForObject(canister.NetworkObject.ObjectId);
            Assert.IsTrue(Inspector.TryResolve(target, Admin, out InspectSubject subject), "the canister resolves");
            Assert.IsInstanceOf<CanisterInspectorKind>(InspectorKinds.For(subject));

            float before = canister.Contents.Temperature;
            Edit(subject, CanisterInspectorKind.TemperatureKey, 500f);
            Assert.AreEqual(773.15f, canister.Contents.Temperature, 1f, "it takes the temperature in °C");
            yield return WaitFor(() => canister.IsStraining, "it goes over its limit", 2f);
            Assert.AreEqual("Over its limit", Inspector.Engine.Snapshot(subject, InspectTab.Overview).Status);

            AdminLogEntry heated = Inspector.Engine.Log.For(subject.Target.LogKey)
                .First(line => line.Key == CanisterInspectorKind.TemperatureKey && line.UndoOf == 0);
            Assert.IsTrue(Inspector.Engine.TryUndo(subject, heated.Id, out _, out string detail), detail);
            Assert.AreEqual(before, canister.Contents.Temperature, 1f);
            yield return WaitFor(() => !canister.IsStraining, "cooled, it holds", 2f);

            Edit(subject, CanisterInspectorKind.PressureKey, 1000f);
            Assert.AreEqual(1000f, canister.Contents.PressureKpa, 1f);
        }

        private static void Edit(InspectSubject subject, string key, float value) =>
            Assert.IsTrue(Inspector.Engine.TryEdit(subject, key, new InspectValue { Float = value }, out InspectRefusal refusal, out string detail),
                $"{key} goes through ({refusal}: {detail})");
    }
}
