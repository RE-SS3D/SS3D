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
    public static class PinpointerAutomation
    {
        // Client: the pinpointer this process saw in its hand, so the stop can be checked after it leaves the hand.
        private static Pinpointer _seen;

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
            yield return Wait(() =>
            {
                _seen = HeldPinpointer(hands);
                return _seen != null && _seen.ClientReading.Band != PinpointerBand.Unknown;
            }, timeoutSeconds, "assert_pinpointer reading");

            PinpointerReading reading = _seen.ClientReading;
            NukeCard disk = UnityEngine.Object.FindFirstObjectByType<NukeCard>();
            string detail = $"band {reading.Band}, bearing {reading.WorldYaw:F0}";
            if (disk != null && reading.Band != PinpointerBand.Reached)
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
            if (_seen == null)
                throw new InvalidOperationException("assert_pinpointer_stopped: run assert_pinpointer first");

            Pinpointer seen = _seen;
            yield return Wait(() => seen == null || seen.ClientReading.Band == PinpointerBand.Unknown,
                timeoutSeconds, "assert_pinpointer_stopped");
            _seen = null;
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
