using System;
using System.Collections;
using SS3D.Core;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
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
    /// sees the heart, which reach it as an action message and an ObserversRpc. Then the host punches a rat dead: the client
    /// sees its corpse swapped for a dead rat item, and after rejoining finds the item and no rat.
    /// </summary>
    public sealed class WalkerAutomation : IRemoteProofSteps
    {
        /// <summary>The pet line's English, as the remote client formats it.</summary>
        private const string PetLine = "pets Ian";

        /// <summary>How near where the rat died its item must lie (m): the swap puts it where the corpse lay.</summary>
        private const float DeadRatSlack = 1f;

        public bool Handles(string opcode) => opcode is "ian_petted" or "assert_pet_seen" or "rat_killed" or "assert_rat_swapped"
            or "assert_dead_rat_only";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "ian_petted" => Petted(timeoutSeconds),
            "assert_pet_seen" => AssertPetSeen(timeoutSeconds),
            "rat_killed" => RatKilled(),
            "assert_rat_swapped" => AssertRatSwapped(timeoutSeconds),
            "assert_dead_rat_only" => AssertDeadRatOnly(timeoutSeconds),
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

        /// <summary>Server: a rat appears beside the host, and a second later (the client has its copy) a punch kills it.</summary>
        private static IEnumerator RatKilled()
        {
            NpcSubSystem npcs = SubSystems.Get<NpcSubSystem>();
            if (NpcCatalog.Instance == null || !NpcCatalog.Instance.TryGet("rat", out NpcActor prefab))
                throw new InvalidOperationException("rat_killed: the catalog has no rat");

            Entity host = HostBody();
            NpcActor rat = npcs.ServerSpawn(prefab, SpotBeside(npcs.Navigator, host.transform.position), Quaternion.identity);
            yield return new WaitForSeconds(1f);
            if (!MeleeHitInteraction.ServerApplyCreatureHit(MeleeWeaponProfile.Fists, rat.Health, host.transform.position) || !rat.IsDead)
                throw new InvalidOperationException("rat_killed: one punch didn't kill the rat");

            TestSignal.Emit(nameof(WalkerAutomation), "RatKilled");
        }

        /// <summary>Client: a rat shows up, dies, and its corpse gives way to a dead rat item where it lay.</summary>
        private static IEnumerator AssertRatSwapped(float timeoutSeconds)
        {
            float startTime = Time.time;
            NpcActor rat = null;
            while ((rat = Rat()) == null)
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException("assert_rat_swapped: no rat appeared");
                yield return null;
            }

            Vector3 lastSeen = rat.transform.position;
            bool sawDead = false;
            while (rat != null && rat.IsSpawned)
            {
                lastSeen = rat.transform.position;
                sawDead |= rat.IsDead;
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException($"assert_rat_swapped: the rat never went (dead={sawDead})");
                yield return null;
            }

            if (!sawDead)
                throw new InvalidOperationException("assert_rat_swapped: the rat went without dying first");

            while (DeadRatNear(lastSeen) == null)
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException($"assert_rat_swapped: no dead rat near {lastSeen}");
                yield return null;
            }

            TestSignal.Emit(nameof(WalkerAutomation), "RatSwapped");
        }

        /// <summary>Client, after rejoining: the dead rat item is there, and no rat.</summary>
        private static IEnumerator AssertDeadRatOnly(float timeoutSeconds)
        {
            float startTime = Time.time;
            while (DeadRatNear(null) == null)
            {
                if (Time.time - startTime > timeoutSeconds)
                    throw new TimeoutException("assert_dead_rat_only: no dead rat after the rejoin");
                yield return null;
            }

            if (Rat() != null)
                throw new InvalidOperationException("assert_dead_rat_only: a rat NPC came back with the rejoin");

            TestSignal.Emit(nameof(WalkerAutomation), "DeadRatOnly");
        }

        private static NpcActor Rat()
        {
            foreach (NpcActor npc in SceneRegistry<NpcActor>.All)
            {
                if (npc != null && npc.Profile != null && npc.Profile.Temperament == NpcTemperament.Timid)
                    return npc;
            }

            return null;
        }

        /// <summary>A spawned dead rat item, near <paramref name="at"/> when given.</summary>
        private static Item DeadRatNear(Vector3? at)
        {
            foreach (Item item in SceneRegistry<Item>.All)
            {
                if (item.name.StartsWith("DeadRat", StringComparison.Ordinal) && item.IsSpawned
                    && (at == null || Vector3.Distance(Flat(item.transform.position), Flat(at.Value)) <= DeadRatSlack))
                    return item;
            }

            return null;
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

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
