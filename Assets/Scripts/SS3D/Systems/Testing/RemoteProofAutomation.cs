using System;
using System.Collections;
using System.Linq;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Routes an opcode to the <see cref="IRemoteProofSteps"/> that runs it, from one case in <see cref="AutomationSubSystem"/>,
    /// which is over the class-size cap and can't take a case per set. The sets are found by type, not listed, so that two
    /// branches that each add one don't conflict.
    /// </summary>
    public static class RemoteProofAutomation
    {
        private static readonly IRemoteProofSteps[] StepSets = typeof(IRemoteProofSteps).Assembly.GetTypes()
            .Where(type => type.IsClass && !type.IsAbstract && typeof(IRemoteProofSteps).IsAssignableFrom(type))
            .Select(type => (IRemoteProofSteps)Activator.CreateInstance(type))
            .ToArray();

        public static bool Handles(string opcode) => Find(opcode) != null;

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            IRemoteProofSteps steps = Find(opcode)
                ?? throw new InvalidOperationException($"RemoteProofAutomation has no step {opcode}");
            return steps.Run(opcode, args, timeoutSeconds);
        }

        private static IRemoteProofSteps Find(string opcode)
        {
            IRemoteProofSteps[] found = Array.FindAll(StepSets, steps => steps.Handles(opcode));

            // Two branches can each add a set with the same opcode and still merge cleanly.
            if (found.Length > 1)
                throw new InvalidOperationException($"{opcode} is a step of both {found[0].GetType().Name} and {found[1].GetType().Name}");

            return found.FirstOrDefault();
        }
    }
}
