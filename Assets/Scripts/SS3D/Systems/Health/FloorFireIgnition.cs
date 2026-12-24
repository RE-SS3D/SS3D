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
        // Metres the flames reach up a body from the liquid, and the highest over its feet they catch it: on a foot, the
        // floor's own flames hid the ones it wore.
        private const float FlamesReach = 0.6f;
        private const float MostReach = 1.2f;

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
                if (FloorLiquidFlames.ServerIsInFire(feet, out float surfaceY))
                {
                    float height = Mathf.Min(surfaceY + FlamesReach, feet.y + MostReach);
                    napalm.IgniteNearest(body, new Vector3(feet.x, height, feet.z));
                }
            }

            Bodies.Clear();

            // A carp hovers: it burns while the flames reach up to it.
            IReadOnlyList<ICreatureHealth> creatures = SceneRegistry<ICreatureHealth>.All;
            for (int i = creatures.Count - 1; i >= 0; i--)
            {
                if (creatures[i].CanBurn && FloorLiquidFlames.ServerIsInFire(creatures[i].Root.position + (Vector3.down * MostReach), out _))
                {
                    napalm.Ignite(creatures[i]);
                }
            }
        }
    }
}
