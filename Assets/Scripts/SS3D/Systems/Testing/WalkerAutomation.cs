using System;
using System.Collections;
using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Entities;
using SS3D.Systems.Npc;
#if UNITY_EDITOR
using SS3D.Interactions;
using SS3D.Systems.Interactions;
#endif
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:walkers (npcs.md §8): the host pets Ian, and a remote client watching reads the line and
    /// sees the heart, which reach it as an action message and an ObserversRpc.
    /// </summary>
    public sealed class WalkerAutomation : IRemoteProofSteps
    {
        /// <summary>The pet line's English, as the remote client formats it.</summary>
        private const string PetLine = "pets Ian";

        public bool Handles(string opcode) => opcode is "ian_petted" or "assert_pet_seen";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "ian_petted" => Petted(timeoutSeconds),
            "assert_pet_seen" => AssertPetSeen(timeoutSeconds),
            _ => throw new InvalidOperationException($"WalkerAutomation has no step {opcode}"),
        };

        /// <summary>Server: Ian appears beside the host's body, and the host pets him, again until it takes.</summary>
        private static IEnumerator Petted(float timeoutSeconds)
        {
            NpcSubSystem npcs = SubSystems.Get<NpcSubSystem>();
            NpcActor prefab = null;
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet("ian", out prefab))
                throw new InvalidOperationException("ian_petted: the catalog has no ian");

            Entity host = HostBody();
            NpcActor ian = npcs.ServerSpawn(prefab, SpotBeside(npcs.Navigator, host.transform.position), Quaternion.identity);
            bool petted = false;
            ian.Petted += () => petted = true;
            yield return new WaitForSeconds(1f); // Let the remote client spawn its copy before the pat.

            float startTime = Time.time;
            string refusal = null;
            while (!petted)
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException($"ian_petted: no pat after {timeoutSeconds}s ({refusal})");

                refusal = Pet(host, ian);
                yield return new WaitForSeconds(0.5f);
            }

            TestSignal.Emit(nameof(WalkerAutomation), "IanPetted");
        }

        private static string Pet(Entity host, NpcActor ian)
        {
#if UNITY_EDITOR
            return host.GetComponent<InteractionController>()
                .RunInteractionForTesting(ian.gameObject, ian.transform.position, "Pet", IntentType.Help);
#else
            return "RunInteractionForTesting is editor-only";
#endif
        }

        /// <summary>A walker's tile next to <paramref name="body"/>, within a hand's reach.</summary>
        private static Vector3 SpotBeside(NpcNavigator navigator, Vector3 body)
        {
            Vector2Int here = navigator.ToCell(body);
            Vector2Int[] sides = { Vector2Int.up, Vector2Int.right, Vector2Int.down, Vector2Int.left };
            foreach (Vector2Int side in sides)
            {
                if (navigator.IsPassableNow(Navigation.NavMode.Walker, here + side))
                    return navigator.ToWorld(here + side);
            }

            throw new InvalidOperationException($"ian_petted: no free tile beside {body}");
        }

        private static Entity HostBody()
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && body.IsOwner)
                    return body;
            }

            throw new InvalidOperationException("ian_petted: the host has no body");
        }

        /// <summary>Client: someone else's pat shows as their line over them and a heart over Ian.</summary>
        private static IEnumerator AssertPetSeen(float timeoutSeconds)
        {
            float startTime = Time.time;
            NpcActor ian = null;
            while ((ian = Ian()) == null)
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException("assert_pet_seen: Ian never appeared");
                yield return null;
            }

            bool heart = false, line = false;
            string heard = string.Empty;
            void Hearted()
            {
                heart = true;
                heard += " [heart]";
            }

            void Heard(ActionLine action)
            {
                heard += $" \"{action.Text}\"";
                line |= action.Text.Contains(PetLine);
            }

            ActionMessageSubSystem messages = SubSystems.Get<ActionMessageSubSystem>();
            ian.Petted += Hearted;
            messages.ClientLineReceived += Heard;
            try
            {
                while (!(heart && line))
                {
                    if (Time.time - startTime > timeoutSeconds)
                        throw new TimeoutException($"assert_pet_seen heart={heart} line={line}; heard{heard}");
                    yield return null;
                }
            }
            finally
            {
                ian.Petted -= Hearted;
                messages.ClientLineReceived -= Heard;
            }

            TestSignal.Emit(nameof(WalkerAutomation), "PetSeen");
        }

        private static NpcActor Ian()
        {
            foreach (NpcActor npc in SceneRegistry<NpcActor>.All)
            {
                if (npc != null && npc.Profile != null && npc.Profile.ProperName)
                    return npc;
            }

            return null;
        }
    }
}
