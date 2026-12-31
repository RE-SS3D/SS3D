using SS3D.Systems.Comms;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Server: what the current of a stun weapon does to a body, the baton's and the taser's alike. It drops where it stands,
    /// locks up and spasms under yellow arcs, then shivers on after it gets up (<see cref="Ragdoll.ServerShock"/>, a cable
    /// shock's reaction with shorter times), and it stutters all the while (/tg/ <c>adjust_stutter</c>).
    /// </summary>
    public static class StunJolt
    {
        /// <summary>Jolts the body of <paramref name="ragdoll"/>, down for at least <paramref name="knockdownSeconds"/>.</summary>
        public static void ServerApply(Ragdoll ragdoll, float knockdownSeconds)
        {
            ragdoll.ServerShock(knockdownSeconds, StunBatonRules.ShockStiffSeconds, StunBatonRules.ShockJitterSeconds);

            // Not every body talks (a creature, a training dummy).
            LocalSpeechEmitter speech = ragdoll.GetComponentInParent<LocalSpeechEmitter>();
            if (speech != null)
            {
                speech.ServerStutterFor(StunBatonRules.ShockStutterSeconds);
            }
        }
    }
}
