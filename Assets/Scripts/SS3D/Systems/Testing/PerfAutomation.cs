using System.Collections;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The performance runs' opcodes (Testing/performance/): the procedural body's on a server, the gib's, the floor
    /// liquid's, the matter budget's and the delamination's on a host. <see cref="AutomationSubSystem"/> hands each to the run that knows it.
    /// </summary>
    internal static class PerfAutomation
    {
        public static bool Handles(string opcode) =>
            ProceduralPerfAutomation.Handles(opcode) || GibPerfAutomation.Handles(opcode) || LiquidPerfAutomation.Handles(opcode)
            || MatterPerfAutomation.Handles(opcode) || DelamPerfAutomation.Handles(opcode);

        public static IEnumerator Run(object sender, AutomationInstruction instruction)
        {
            string opcode = instruction.Opcode;
            if (LiquidPerfAutomation.Handles(opcode))
            {
                return LiquidPerfAutomation.Run(sender, instruction);
            }

            if (MatterPerfAutomation.Handles(opcode))
            {
                return MatterPerfAutomation.Run(sender, instruction);
            }

            if (DelamPerfAutomation.Handles(opcode))
            {
                return DelamPerfAutomation.Run(sender, instruction);
            }

            return GibPerfAutomation.Handles(opcode) ? GibPerfAutomation.Run(sender, instruction) : ProceduralPerfAutomation.Run(sender, instruction);
        }
    }
}
