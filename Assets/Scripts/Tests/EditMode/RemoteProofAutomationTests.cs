using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Testing;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The remote-proof step sets are found by type, so the compiler can't catch one that can't be built or two that share an
    /// opcode. Either would break scripts that have nothing to do with them.
    /// </summary>
    public class RemoteProofAutomationTests
    {
        private const string Scripts = "Testing/multiplayer";

        [Test]
        public void AnUnknownStep_IsRefused()
        {
            Assert.IsFalse(RemoteProofAutomation.Handles("no_such_step"));
            Assert.Throws<InvalidOperationException>(() => RemoteProofAutomation.Run("no_such_step", Array.Empty<string>(), 1f));
        }

        [Test]
        public void EveryScriptStep_HasOneSetAtMost()
        {
            IEnumerable<string> steps = Directory.GetFiles(Scripts, "*.txt", SearchOption.AllDirectories)
                .SelectMany(File.ReadAllLines)
                .Select(line => line.Trim().Split(' ')[0])
                .Distinct();

            // Handles throws for an opcode of two sets.
            Assert.That(steps.Count(RemoteProofAutomation.Handles), Is.GreaterThan(0), "No script step reached a step set");
        }
    }
}
