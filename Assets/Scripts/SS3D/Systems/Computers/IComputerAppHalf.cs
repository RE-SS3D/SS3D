using UnityEngine.Scripting;

namespace SS3D.Systems.Computers
{
    /// <summary>One half of an app's code: what it does on the server, or what it shows. Both name the app's id.</summary>
    [RequireImplementors]
    public interface IComputerAppHalf
    {
        /// <summary>The <see cref="ComputerAppDefinition.Id"/> it belongs to.</summary>
        string Id { get; }
    }
}
