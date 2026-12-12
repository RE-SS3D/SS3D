using System.Collections;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The automation steps of one remote proof (an <c>mppm:</c> scenario). To add a set, add a class that implements this and has
    /// a parameterless constructor: <see cref="RemoteProofAutomation"/> finds it, so there is no list to edit.
    /// </summary>
    public interface IRemoteProofSteps
    {
        /// <summary>Whether this set runs the opcode. An opcode belongs to one set only.</summary>
        bool Handles(string opcode);

        IEnumerator Run(string opcode, string[] args, float timeoutSeconds);
    }
}
