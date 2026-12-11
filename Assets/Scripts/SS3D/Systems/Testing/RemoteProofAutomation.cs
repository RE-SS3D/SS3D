using System;
using System.Collections;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Routes the small remote-proof step sets (pinpointer, ghost jump, gas canister, dragged furniture, firelock, locker,
    /// fire extinguisher, gib, typing dots, head look) from one case in <see cref="AutomationSubSystem"/>, which is over the
    /// class-size cap and can't take a case per set.
    /// </summary>
    public static class RemoteProofAutomation
    {
        public static bool Handles(string opcode) => PinpointerAutomation.Handles(opcode) || GhostJumpAutomation.Handles(opcode)
            || CanisterAutomation.Handles(opcode) || FurnitureDragAutomation.Handles(opcode) || FirelockAutomation.Handles(opcode)
            || LockerAutomation.Handles(opcode) || ExtinguisherAutomation.Handles(opcode) || GibAutomation.Handles(opcode)
            || TypingAutomation.Handles(opcode) || HeadLookAutomation.Handles(opcode);

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            if (PinpointerAutomation.Handles(opcode))
                return PinpointerAutomation.Run(opcode, timeoutSeconds);
            if (GhostJumpAutomation.Handles(opcode))
                return GhostJumpAutomation.Run(opcode, timeoutSeconds);
            if (CanisterAutomation.Handles(opcode))
                return CanisterAutomation.Run(opcode, args, timeoutSeconds);
            if (FurnitureDragAutomation.Handles(opcode))
                return FurnitureDragAutomation.Run(opcode, args, timeoutSeconds);
            if (FirelockAutomation.Handles(opcode))
                return FirelockAutomation.Run(opcode, args, timeoutSeconds);
            if (LockerAutomation.Handles(opcode))
                return LockerAutomation.Run(opcode, timeoutSeconds);
            if (ExtinguisherAutomation.Handles(opcode))
                return ExtinguisherAutomation.Run(opcode, timeoutSeconds);
            if (GibAutomation.Handles(opcode))
                return GibAutomation.Run(opcode, timeoutSeconds);
            if (TypingAutomation.Handles(opcode))
                return TypingAutomation.Run(opcode, args, timeoutSeconds);
            if (HeadLookAutomation.Handles(opcode))
                return HeadLookAutomation.Run(opcode, args, timeoutSeconds);

            throw new InvalidOperationException($"RemoteProofAutomation has no step {opcode}");
        }
    }
}
