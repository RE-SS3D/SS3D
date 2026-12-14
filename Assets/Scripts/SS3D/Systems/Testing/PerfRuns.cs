using System.Collections;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The test script's performance-run opcodes (Testing/performance/): the procedural body's on a server, the gib's and
    /// the delamination's on a host.
    /// </summary>
    internal static class PerfRuns
    {
        public static bool Handles(string opcode) =>
            ProceduralPerfAutomation.Handles(opcode) || GibPerfAutomation.Handles(opcode) || DelamPerfAutomation.Handles(opcode);

        public static IEnumerator Run(object sender, AutomationInstruction instruction)
        {
            if (GibPerfAutomation.Handles(instruction.Opcode))
                return GibPerfAutomation.Run(sender, instruction);

            return DelamPerfAutomation.Handles(instruction.Opcode)
                ? DelamPerfAutomation.Run(sender, instruction)
                : ProceduralPerfAutomation.Run(sender, instruction);
        }
    }
}
