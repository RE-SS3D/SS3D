using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Area;
using SS3D.Systems.Electricity;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:apc-cell (electricity.md §4): a remote client pries an APC's cover, takes its cell, reads
    /// the same open and empty APC after rejoining, and seats the cell again. Every state is read from what this client was
    /// sent: the slot's contents, the cover, the APC's channels and the room's fixtures.
    /// </summary>
    public sealed class ApcCellAutomation : IRemoteProofSteps
    {
        /// <summary>How long a click is tried again while the hand is still busy with the last one, seconds.</summary>
        private const float ClickSeconds = 5f;

        public bool Handles(string opcode) => opcode is "stage_apc_swap" or "free_hand_at_open_apc" or "take_apc_cell"
            or "assert_apc_empty" or "seat_apc_cell";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "stage_apc_swap" => Stage(),
            "free_hand_at_open_apc" => FreeHand(timeoutSeconds),
            "take_apc_cell" => TakeCell(timeoutSeconds),
            "assert_apc_empty" => AssertEmpty(timeoutSeconds),
            "seat_apc_cell" => SeatCell(timeoutSeconds),
            _ => throw new InvalidOperationException($"ApcCellAutomation has no step {opcode}"),
        };

        /// <summary>Server: stands the remote body in front of an APC with a crowbar in its hand.</summary>
        private static IEnumerator Stage()
        {
            Entity client = RemoteBody("stage_apc_swap");
            GameObject apc = InstanceFinder.ServerManager.Objects.Spawned.Values
                .Where(spawned => spawned != null && IsApc(spawned.gameObject))
                .Select(spawned => spawned.gameObject)
                .FirstOrDefault();
            if (apc == null)
                throw new InvalidOperationException("stage_apc_swap: the station has no APC");

            Hands hands = client.GetComponent<Hands>();
            foreach (Hand hand in hands.PlayerHands)
                hand.ItemInHand?.Delete();

            Vector3 at = apc.transform.position + apc.transform.forward;
            at.y = client.transform.position.y;
            BodyMover.ServerTeleport(client.gameObject, at, Quaternion.LookRotation(-apc.transform.forward));
            yield return new WaitForSeconds(1f);

            if (SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(Items.Crowbar, hands.SelectedHand.Container) == null)
                throw new InvalidOperationException("stage_apc_swap: the crowbar didn't reach the hand");

            TestSignal.Emit(apc, "ApcSwapStaged");
        }

        /// <summary>Server: once the client has pried the cover, takes the crowbar away so it can lift the cell out.</summary>
        private static IEnumerator FreeHand(float timeoutSeconds)
        {
            Entity client = RemoteBody("free_hand_at_open_apc");
            yield return Wait(() => TryFindApc(client, out GameObject apc) && apc.GetComponent<IPowerCellSocket>().ReleasesCell,
                timeoutSeconds, () => "free_hand_at_open_apc: the client to pry the cover");
            yield return new WaitForSeconds(0.5f);
            client.GetComponent<Hands>().SelectedHand.ItemInHand?.Delete();
        }

        /// <summary>Client: pries the cover, takes the cell and sees the room cut.</summary>
        private static IEnumerator TakeCell(float timeoutSeconds)
        {
            Entity own = OwnBody();
            GameObject apc = null;
            string seen = "no APC in front of this body";
            yield return Wait(() => TryFindApc(own, out apc) && Reads(apc, true, out seen), timeoutSeconds,
                () => $"take_apc_cell: a fed APC ({seen})");

            Hand hand = own.GetComponent<Hands>().SelectedHand;
            IPowerCellSocket socket = apc.GetComponent<IPowerCellSocket>();
            yield return Wait(() => hand.ItemInHand != null, timeoutSeconds, () => "take_apc_cell: the crowbar");
            yield return Click(own, apc, "PryApcCover");
            yield return Wait(() => socket.ReleasesCell && hand.ItemInHand == null, timeoutSeconds,
                () => "take_apc_cell: the open cover and an empty hand");
            yield return Click(own, apc, "TakePowerCell");
            yield return Wait(() => Holds(hand) && Reads(apc, false, out seen), timeoutSeconds,
                () => $"take_apc_cell: the cell in hand and the room cut ({seen})");
            TestSignal.Emit(apc, "ApcSeenCut", seen);
        }

        /// <summary>Client: after a rejoin the cover is still open, the slot empty and the room cut.</summary>
        private static IEnumerator AssertEmpty(float timeoutSeconds)
        {
            Entity own = null;
            GameObject apc = null;
            string seen = "no APC in front of this body";
            yield return Wait(() => TryGetOwnBody(out own) && TryFindApc(own, out apc) && Reads(apc, false, out seen)
                    && apc.GetComponent<IPowerCellSocket>().AcceptsCell, timeoutSeconds,
                () => $"assert_apc_empty: an open, empty, cut APC ({seen})");
            TestSignal.Emit(apc, "ApcSeenEmptyAfterRejoin", seen);
        }

        /// <summary>Client: puts the held cell back and sees the room fed again.</summary>
        private static IEnumerator SeatCell(float timeoutSeconds)
        {
            Entity own = OwnBody();
            if (!TryFindApc(own, out GameObject apc))
                throw new InvalidOperationException("seat_apc_cell: no APC in front of this body");

            Hand hand = own.GetComponent<Hands>().SelectedHand;
            yield return Wait(() => Holds(hand), timeoutSeconds, () => "seat_apc_cell: the cell still in hand");
            yield return Click(own, apc, "InsertPowerCell");
            string seen = null;
            yield return Wait(() => Reads(apc, true, out seen), timeoutSeconds, () => $"seat_apc_cell: the room fed again ({seen})");
            TestSignal.Emit(apc, "ApcSeenRefilled", seen);
        }

        /// <summary>
        /// What this peer sees of the APC and its room: fed is a seated cell, every channel and every fixture lit normally;
        /// cut is an empty slot, no channel and no normal fixture.
        /// </summary>
        private static bool Reads(GameObject apc, bool fed, out string seen)
        {
            bool cell = apc.GetComponent<IPowerCellSocket>().Cell != null;
            ApcControlFlags channels = apc.GetComponent<IApcChannelSource>().Channels;
            AreaSubSystem areas = SubSystems.Get<AreaSubSystem>();
            if (!areas.TryResolveAreaIdForDevice(apc.GetComponent<PlacedTileObject>(), out AreaId room))
            {
                seen = "the APC is in no room";
                return false;
            }

            LightPower[] fixtures = ClientWallMounts.All
                .Where(mount => mount != null && areas.TryResolveAreaIdForDevice(mount, out AreaId id) && id == room)
                .Select(mount => mount.GetComponentInChildren<LightPower>())
                .Where(fixture => fixture != null)
                .ToArray();
            int normal = fixtures.Count(fixture => fixture.Visual == LightPower.FixtureVisual.Normal);
            seen = $"cell {(cell ? "seated" : "missing")}, channels {channels}, {normal}/{fixtures.Length} fixtures normal";

            return fixtures.Length > 0 && cell == fed && (fed
                ? channels == ApcControlFlags.All && normal == fixtures.Length
                : channels == ApcControlFlags.None && normal == 0);
        }

        private static bool Holds(Hand hand) => hand.ItemInHand != null && hand.ItemInHand.TryGetComponent(out PowerCellItem _);

        private static bool IsApc(GameObject candidate) =>
            candidate.TryGetComponent(out IPowerCellSocket _) && candidate.TryGetComponent(out IApcChannelSource _);

        private static bool TryFindApc(Entity body, out GameObject apc)
        {
            apc = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(spawned => spawned != null && IsApc(spawned.gameObject))
                .Select(spawned => spawned.gameObject)
                .FirstOrDefault(found => Vector3.Distance(found.transform.position, body.transform.position) < 2f);
            return apc != null;
        }

        private static IEnumerator Click(Entity own, GameObject target, string interaction)
        {
            float start = Time.time;
            string refusal;
            while ((refusal = Run(own, target, interaction)) != null)
            {
                if (Time.time - start > ClickSeconds)
                    throw new InvalidOperationException($"{interaction} on {target.name}: {refusal}");

                yield return null;
            }
        }

        private static string Run(Entity own, GameObject target, string interaction)
        {
#if UNITY_EDITOR
            Vector3 point = target.GetComponentInChildren<Collider>().bounds.center;
            return own.GetComponent<InteractionController>().RunInteractionForTesting(target, point, interaction, IntentType.Help);
#else
            return "RunInteractionForTesting is editor-only";
#endif
        }

        private static bool TryGetOwnBody(out Entity body) =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out body);

        private static Entity OwnBody() => TryGetOwnBody(out Entity body)
            ? body
            : throw new InvalidOperationException("ApcCellAutomation: this process has no body");

        private static Entity RemoteBody(string step)
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.Owner.IsValid)
                    return body;
            }

            throw new InvalidOperationException($"{step}: no remote body");
        }

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, Func<string> label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label()}");

                yield return null;
            }
        }
    }
}
