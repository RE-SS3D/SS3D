using SS3D.Core;
using SS3D.Systems.Area;
using UnityEngine;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// The network devices and apps use (pda.md §3). It reaches every area of the station and nothing outside it; when the
    /// crew can lose it (telecommunications), that is decided here.
    /// </summary>
    public static class StationNetwork
    {
        public static bool HasSignalAt(Vector3 position) =>
            SubSystems.TryGet(out AreaSubSystem areas) && areas.TryResolveAreaIdForWorldPosition(position, out _);
    }
}
