using System;
using System.Collections;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Npc;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:creature-control (plan <c>entity-control</c> todo <c>tests</c>): the server turns a remote
    /// player into a creature, its client walks it with key presses and stops, the server sees both, then kills it, and the
    /// client is a ghost.
    /// </summary>
    public sealed class CreatureControlAutomation : IRemoteProofSteps
    {
        private const float WalkMetres = 1.5f;
        private const float SecondsPerKey = 1.5f;

        /// <summary>A creature told to stop is still within this long (s): a round trip and its braking.</summary>
        private const float StopSeconds = 0.7f;

        private const float StillMetres = 0.1f;

        private static readonly Key[] Keys = { Key.W, Key.D, Key.S, Key.A };

        public bool Handles(string opcode) => opcode is "creature_transform_client" or "creature_walk"
            or "assert_client_creature_walked" or "creature_kill_client" or "assert_ghosted";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            switch (opcode)
            {
                case "creature_transform_client":
                    TransformClient(args.Length > 0 ? args[0] : "rat");
                    break;
                case "creature_walk":
                    yield return Walk(timeoutSeconds);
                    break;
                case "assert_client_creature_walked":
                    yield return AssertServerSawWalk(timeoutSeconds);
                    break;
                case "creature_kill_client":
                    yield return KillClient(timeoutSeconds);
                    break;
                case "assert_ghosted":
                    yield return Wait(() => OwnEntity() is { IsGhost: true, HasMind: true }, timeoutSeconds, "this client becomes a ghost");
                    TestSignal.Emit(nameof(CreatureControlAutomation), "ClientIsAGhost");
                    break;
                default:
                    throw new InvalidOperationException($"CreatureControlAutomation has no step {opcode}");
            }
        }

        /// <summary>Server: turns the remote player into a creature where they stand.</summary>
        private static void TransformClient(string kind)
        {
            Entity made = EntityKinds.ServerTransform(RemoteBody(), kind, out string refusal);
            if (made == null)
                throw new InvalidOperationException($"creature_transform_client: {refusal}");
            TestSignal.Emit(made, "ClientTransformed", kind);
        }

        /// <summary>Client: walks its creature by key presses, whichever way there is room, then lets go and checks it stops.</summary>
        private static IEnumerator Walk(float timeoutSeconds)
        {
            CreatureBody own = null;
            yield return Wait(() => (own = OwnEntity() as CreatureBody) != null && own.IsOwner && own.HasMind, timeoutSeconds,
                "creature_walk: this client is in a creature");
            yield return new WaitForSeconds(1f);

            InputSettings.BackgroundBehavior background = InputSystem.settings.backgroundBehavior;
            InputSettings.EditorInputBehaviorInPlayMode editor = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard keyboard = InputSystem.AddDevice<Keyboard>();
            try
            {
                Vector3 origin = own.transform.position;
                float walked = 0f;
                foreach (Key key in Keys)
                {
                    InputSystem.QueueStateEvent(keyboard, new KeyboardState(key));
                    float start = Time.time;
                    while (walked < WalkMetres && Time.time - start < SecondsPerKey)
                    {
                        yield return null;
                        walked = Mathf.Max(walked, Planar(own.transform.position, origin));
                    }

                    if (walked >= WalkMetres)
                        break;
                }

                if (walked < WalkMetres)
                    throw new InvalidOperationException($"creature_walk: the keys moved it only {walked:F2} m");

                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                yield return new WaitForSeconds(StopSeconds);
                Vector3 let = own.transform.position;
                yield return new WaitForSeconds(0.5f);
                float drift = Planar(own.transform.position, let);
                if (drift > StillMetres)
                    throw new InvalidOperationException($"creature_walk: it went on {drift:F2} m after the keys were let go");
                TestSignal.Emit(own, "CreatureWalked", $"{walked:F2} m, then {drift:F2} m after letting go");
            }
            finally
            {
                InputSystem.QueueStateEvent(keyboard, new KeyboardState());
                InputSystem.RemoveDevice(keyboard);
                InputSystem.settings.backgroundBehavior = background;
                InputSystem.settings.editorInputBehaviorInPlayMode = editor;
            }
        }

        /// <summary>Server: the remote player's creature moves here too, by their keys and not its brain.</summary>
        private static IEnumerator AssertServerSawWalk(float timeoutSeconds)
        {
            CreatureBody creature = RemoteBody() as CreatureBody;
            if (creature == null)
                throw new InvalidOperationException("assert_client_creature_walked: the remote player is in no creature");
            Vector3 origin = creature.transform.position;
            yield return Wait(() => creature.Drive != Vector2.zero, timeoutSeconds, "the remote player's keys");
            if (!creature.IsDriven)
                throw new InvalidOperationException("assert_client_creature_walked: the brain still has it");
            yield return Wait(() => Planar(creature.transform.position, origin) >= WalkMetres, timeoutSeconds, "the creature walks on the server");
            yield return Wait(() => creature.Drive == Vector2.zero, timeoutSeconds, "the keys let go");
            TestSignal.Emit(creature, "ServerSawCreatureWalk");
        }

        /// <summary>Server: kills the creature; its player keeps their mind, as a ghost.</summary>
        private static IEnumerator KillClient(float timeoutSeconds)
        {
            Entity creature = RemoteBody();
            Mind mind = creature.Mind;
            creature.Kill();
            yield return Wait(() => RemoteBody() is { IsGhost: true } ghost && ghost.Mind == mind, timeoutSeconds, "the remote player becomes a ghost");
            TestSignal.Emit(nameof(CreatureControlAutomation), "CreatureDeathLeftAGhost");
        }

        private static float Planar(Vector3 a, Vector3 b) => new Vector2(a.x - b.x, a.z - b.z).magnitude;

        private static Entity OwnEntity() =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity) ? entity : null;

        /// <summary>Server: the body the first other player is in.</summary>
        private static Entity RemoteBody()
        {
            foreach (Entity entity in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (entity != null && !entity.IsOwner)
                    return entity;
            }

            throw new InvalidOperationException("no remote player has a body");
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, string label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label}");
                yield return null;
            }
        }
    }
}
