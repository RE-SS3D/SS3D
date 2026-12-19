using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// Something other than a person that airlocks open for as it reaches them: a bot (bots.md §2). The server registers it in
    /// <c>SceneRegistry</c>; <see cref="AirLockProximityService"/> looks at the doors around each one.
    /// </summary>
    public interface IAirLockPasser
    {
        Vector3 Position { get; }

        /// <summary>What its own card opens.</summary>
        AccessMask Access { get; }

        /// <summary>False while doors should ignore it (switched off).</summary>
        bool Passing { get; }
    }
}
