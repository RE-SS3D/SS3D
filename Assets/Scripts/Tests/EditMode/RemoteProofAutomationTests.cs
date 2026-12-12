using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using SS3D.Systems.Testing;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// The remote-proof step sets are found by type, so the compiler can't catch one that can't be built, two that share an
    /// opcode, or one that isn't an <see cref="IRemoteProofSteps"/> and so is never found.
    /// </summary>
    public class RemoteProofAutomationTests
    {
        private const string Scripts = "Testing/multiplayer";
        private const string Sources = "Assets/Scripts/SS3D/Systems/Testing";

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

        [Test]
        public void EveryStaticSet_HasACaller()
        {
            Dictionary<string, string> sources = Directory.GetFiles(Sources, "*.cs")
                .ToDictionary(Path.GetFileNameWithoutExtension, File.ReadAllText);

            IEnumerable<string> uncalled = typeof(RemoteProofAutomation).Assembly.GetTypes()
                .Where(type => type.Namespace == typeof(RemoteProofAutomation).Namespace
                    && type.GetMethod("Handles", new[] { typeof(string) })?.IsStatic == true)
                .Select(type => type.Name)
                .Where(set => !sources.Any(file => file.Key != set && Regex.IsMatch(file.Value, $@"\b{set}\.Handles\(")));

            Assert.That(uncalled, Is.Empty, "Nothing runs the steps of these static classes: make them implement IRemoteProofSteps");
        }
    }
}
