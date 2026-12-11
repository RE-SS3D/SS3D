using System;
using System.Collections;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.Gamemodes;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:pinpointer (MVP1 M14, plan <c>disk-pinpointer.plan.md</c> todo <c>rig-proof</c>): the
    /// server puts a pinpointer in a remote player's hand and later takes it out; the remote client checks it gets a
    /// bearing and band toward the disk, then the stop.
    /// </summary>
    [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Test automation, not gameplay; tech-debt P8.1 moves Systems/Testing out of SS3D.Systems (TECH_DEBT 1.12).")]
    public sealed class PinpointerAutomation : IRemoteProofSteps
    {
        // Client: the pinpointer this process saw in its hand, so the stop can be checked after it leaves the hand.
        private static Pinpointer Seen;

        public bool Handles(string opcode) => opcode is "give_client_pinpointer" or "take_client_pinpointer"
            or "assert_pinpointer" or "assert_pinpointer_stopped";

        /// <summary>
        /// Server: <c>give_client_pinpointer</c> puts one in a free remote hand (selected), <c>take_client_pinpointer</c>
        /// takes it out onto the floor. Client: <c>assert_pinpointer</c> turns it on with Use and checks the reading,
        /// <c>assert_pinpointer_stopped</c> checks the stop.
        /// </summary>
        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            switch (opcode)
            {
                case "give_client_pinpointer":
                    TestSignal.Emit(nameof(PinpointerAutomation), "PinpointerGiven", GiveRemoteBody());
                    break;
                case "take_client_pinpointer":
                    TakeFromRemoteBody();
                    TestSignal.Emit(nameof(PinpointerAutomation), "PinpointerTaken");
                    break;
                case "assert_pinpointer":
                    yield return AssertReading(timeoutSeconds);
                    break;
                case "assert_pinpointer_stopped":
                    yield return AssertStopped(timeoutSeconds);
                    TestSignal.Emit(nameof(PinpointerAutomation), "PinpointerStopped");
                    break;
                default:
                    throw new InvalidOperationException($"PinpointerAutomation has no step {opcode}");
            }
        }

        /// <summary>Server: spawns a pinpointer into a free hand of the first remote body.</summary>
        public static string GiveRemoteBody()
        {
            Hands hands = RemoteHands("give_client_pinpointer");
            foreach (Hand hand in hands.PlayerHands)
            {
                if (hand.ItemInHand != null)
                    continue;

                Item item = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Pinpointer.AssetId, hand.Container);
                if (item == null)
                    throw new InvalidOperationException("give_client_pinpointer: the spawn failed");
                // Selected, so the client's Use (E) reaches it.
                hands.ServerSelectHand(hand);
                return hand.name;
            }

            throw new InvalidOperationException("give_client_pinpointer: both remote hands are full");
        }

        /// <summary>Server: takes the remote body's pinpointer out of its hand and onto the floor.</summary>
        public static void TakeFromRemoteBody()
        {
            Hands hands = RemoteHands("take_client_pinpointer");
            foreach (Hand hand in hands.PlayerHands)
            {
                Item held = hand.ItemInHand;
                if (held != null && held.TryGetComponent(out Pinpointer _))
                {
                    hand.Container.RemoveItem(held);
                    return;
                }
            }

            throw new InvalidOperationException("take_client_pinpointer: no pinpointer in a remote hand");
        }

        /// <summary>Client: a pinpointer reaches the owned hand and reads a band toward the disk; the bearing matches where this process sees the disk.</summary>
        public static IEnumerator AssertReading(float timeoutSeconds)
        {
            Entity body = OwnBody();
            Hands hands = body.GetComponent<Hands>();
            yield return Wait(() => (Seen = HeldPinpointer(hands)) != null && hands.SelectedHand.ItemInHand == Seen.GetComponent<Item>(),
                timeoutSeconds, "assert_pinpointer: a pinpointer in the selected hand");
            if (Seen.IsOn)
                throw new InvalidOperationException("assert_pinpointer: it should spawn switched off");

            // Use (E) in hand switches it on through the server, the way the player does.
            if (!body.GetComponent<SS3D.Systems.Interactions.InteractionController>().TryUseHeldItem())
                throw new InvalidOperationException("assert_pinpointer: Use in hand found no interaction");
            yield return Wait(() => Seen.IsOn && Seen.ClientReading.Band is not (PinpointerBand.Unknown or PinpointerBand.Off),
                timeoutSeconds, "assert_pinpointer reading");

            PinpointerReading reading = Seen.ClientReading;
            NukeCard disk = UnityEngine.Object.FindFirstObjectByType<NukeCard>();
            string detail = $"band {reading.Band}, bearing {reading.WorldYaw:F0}";
            if (disk == null)
                throw new InvalidOperationException($"assert_pinpointer: {detail}, but this client sees no disk to check the bearing against");
            if (reading.Band != PinpointerBand.Reached)
            {
                float expected = PinpointerRules.PlanarYaw(body.transform.position, disk.transform.position);
                float off = Mathf.Abs(Mathf.DeltaAngle(expected, reading.WorldYaw));
                if (off > 15f)
                    throw new InvalidOperationException($"assert_pinpointer: {detail}, but the disk is at {expected:F0} here");
                detail += $" (disk seen at {expected:F0})";
            }

            TestSignal.Emit(body, "PinpointerReading", detail);
        }

        /// <summary>Client: once the pinpointer left the hand, the server's stop clears its reading.</summary>
        public static IEnumerator AssertStopped(float timeoutSeconds)
        {
            if (Seen == null)
                throw new InvalidOperationException("assert_pinpointer_stopped: run assert_pinpointer first");

            Pinpointer seen = Seen;
            yield return Wait(() => seen == null || seen.ClientReading.Band is PinpointerBand.Unknown or PinpointerBand.Off,
                timeoutSeconds, "assert_pinpointer_stopped");
            Seen = null;
        }

        private static Pinpointer HeldPinpointer(Hands hands)
        {
            foreach (Hand hand in hands.PlayerHands)
            {
                Item held = hand.ItemInHand;
                if (held != null && held.TryGetComponent(out Pinpointer pinpointer))
                    return pinpointer;
            }

            return null;
        }

        private static Hands RemoteHands(string step)
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.TryGetComponent(out Hands hands))
                    return hands;
            }

            throw new InvalidOperationException($"{step}: no remote body");
        }

        private static Entity OwnBody()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity entity))
                throw new InvalidOperationException("No owned body");
            return entity;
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
