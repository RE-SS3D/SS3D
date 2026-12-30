using System.Collections.Generic;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Logging;
using SS3D.Systems.Interactions;
using UnityEngine;
using UnityEngine.TestTools;
using LogType = UnityEngine.LogType;

namespace EditorTests
{
    /// <summary>The server's line for a refused interaction: which refusals reach the log as a warning (logging.md).</summary>
    public class InteractionRefusalLogTests
    {
        private readonly List<string> _warnings = new();
        private GameObject _body;
        private GameObject _target;

        [SetUp]
        public void SetUp()
        {
            LogManager.Initialize();
            _body = new GameObject("Body");
            _target = new GameObject("Shotgun");
            _warnings.Clear();
            Application.logMessageReceived += Read;
        }

        [TearDown]
        public void TearDown()
        {
            Application.logMessageReceived -= Read;
            Object.DestroyImmediate(_body);
            Object.DestroyImmediate(_target);
        }

        [Test]
        public void TheThirdRefusalOfTheSameTarget_IsTheOnlyWarning()
        {
            LogAssert.Expect(LogType.Warning, new Regex("Repeated: Server refused inventory interaction.*Shotgun"));

            Refuse(_target, 4);

            Assert.AreEqual(1, _warnings.Count);
        }

        [Test]
        public void ItemsThatAreGone_NeverWarn()
        {
            Refuse(null, 4);

            Assert.IsEmpty(_warnings);
        }

        private void Refuse(GameObject target, int times)
        {
            InteractionIdentifier id = new(InteractionId.FromWire(1), 0);
            for (int i = 0; i < times; i++)
            {
                InteractionRefusalLog.WriteInventory(_body, null, target, _body, id, InteractionRefusalLog.TargetGone);
            }
        }

        private void Read(string message, string stackTrace, LogType type)
        {
            if (type == LogType.Warning)
            {
                _warnings.Add(message);
            }
        }
    }
}
