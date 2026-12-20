#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Combat;
using SS3D.Systems.Liquids;
using UnityEngine;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Server: a body standing in burning liquid on the floor catches fire, as in napalm (liquids.md, Heat). Liquids says
    /// every half second while anything burns (<see cref="FloorLiquidFlames.ServerBurning"/>); this looks at every body's
    /// feet then.
    /// </summary>
    internal static class FloorFireIgnition
    {
        private static readonly List<HumanHealthController> Bodies = new();

        // After FloorLiquidFlames forgets its listeners (SubsystemRegistration), so it listens again each play session.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Listen()
        {
            FloorLiquidFlames.ServerBurning -= IgniteBodies;
            FloorLiquidFlames.ServerBurning += IgniteBodies;
        }

        private static void IgniteBodies()
        {
            if (!SubSystems.TryGet(out NapalmSubSystem napalm))
            {
                return;
            }

            SceneRegistry<HumanHealthController>.CopyTo(Bodies);
            foreach (HumanHealthController body in Bodies)
            {
                if (body == null || !body.IsServerInitialized)
                {
                    continue;
                }

                Vector3 feet = body.transform.position;
                if (FloorLiquidFlames.ServerIsInFire(feet))
                {
                    napalm.IgniteNearest(body, feet);
                }
            }

            Bodies.Clear();
        }
    }
}
