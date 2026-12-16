using UnityEngine;

namespace SS3D.Systems.Atmospherics.Pipes
{
    /// <summary>
    /// Marks a Surface pipe as a heat-exchange pipe (atmospherics.md §6): its network trades heat
    /// with the room or space it runs through. Every other pipe is insulated.
    /// </summary>
    public sealed class HeatExchangePipe : MonoBehaviour
    {
    }
}
