using NUnit.Framework;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Tile;
using SS3D.UI.MachineInterface;
using System.Reflection;
using UnityEngine;
using Object = UnityEngine.Object;

namespace EditorTests.Atmospherics
{
    /// <summary>
    /// The freezer's and heater's panel (<see cref="ThermomachineInterfaceController"/>) has no ID gate, as /tg/'s
    /// thermomachine has no req_access: a player with no ID can set its target, which stays in range.
    /// </summary>
    public sealed class ThermomachinePanelTests
    {
        private GameObject _go;
        private AtmosThermomachineController _machine;
        private ThermomachineInterfaceController _panel;

        [SetUp]
        public void SetUp()
        {
            _go = new GameObject("AtmosFreezer");
            _go.AddComponent<PlacedTileObject>();
            _machine = _go.AddComponent<AtmosThermomachineController>();
            _panel = _go.AddComponent<ThermomachineInterfaceController>();
        }

        [TearDown]
        public void TearDown() => Object.DestroyImmediate(_go);

        [Test]
        public void WithNoId_TheTargetCanBeSet()
        {
            float before = _machine.TargetTemperature;
            Assert.IsTrue(Invoke("ApplyNumericControl", MachineInterfaceControlIds.Atmos.TargetPressure, 1f), "target refused without an ID");
            Assert.AreEqual(before + 10f, _machine.TargetTemperature, 0.001f, "one stepper notch is 10 K");
        }

        [Test]
        public void Target_StaysWithinTheMachinesRange()
        {
            Invoke("ApplyNumericControl", MachineInterfaceControlIds.Atmos.TargetPressure, 1000f);
            Assert.AreEqual(AtmosThermomachine.MaxTargetTemperature, _machine.TargetTemperature, 0.001f);

            Invoke("ApplyNumericControl", MachineInterfaceControlIds.Atmos.TargetPressure, -1000f);
            Assert.AreEqual(AtmosThermomachine.MinTargetTemperature, _machine.TargetTemperature, 0.001f);
        }

        [Test]
        public void ReadingAnId_ChangesNothing()
        {
            Assert.IsTrue(Invoke("ApplyActionControl", MachineInterfaceControlIds.Atmos.ReadId, 0), "the reader press is consumed");
            Assert.IsTrue(Invoke("ApplyNumericControl", MachineInterfaceControlIds.Atmos.TargetPressure, 1f));
        }

        private bool Invoke(string method, byte controlId, object value)
        {
            MethodInfo info = typeof(ThermomachineInterfaceController).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic);
            Assert.IsNotNull(info, method);
            return (bool)info.Invoke(_panel, new[] { controlId, value });
        }
    }
}
