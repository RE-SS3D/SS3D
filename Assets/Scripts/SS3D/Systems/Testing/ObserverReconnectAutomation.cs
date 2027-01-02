using System;
using System.Collections;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Client steps for mppm:observer-reconnect: press Observe, and check this client knows it is in the round as a ghost,
    /// by the same question the lobby asks before it gives way to the world.
    /// </summary>
    public sealed class ObserverReconnectAutomation : IRemoteProofSteps
    {
        public bool Handles(string opcode) => opcode is "observe" or "assert_observing";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            EntitySubSystem entities = SubSystems.Get<EntitySubSystem>();
            if (opcode == "observe")
            {
                entities.CmdObserve();
                yield break;
            }

            float deadline = Time.realtimeSinceStartup + timeoutSeconds;
            while (!entities.TryGetSpawnedEntity(InstanceFinder.ClientManager.Connection, out Entity body) || !body.IsGhost)
            {
                if (Time.realtimeSinceStartup > deadline)
                    throw new TimeoutException("assert_observing: this client doesn't know it is in the round as a ghost, so it stays in the lobby");
                yield return null;
            }

            TestSignal.Emit(nameof(ObserverReconnectAutomation), "Observing");
        }
    }
}
