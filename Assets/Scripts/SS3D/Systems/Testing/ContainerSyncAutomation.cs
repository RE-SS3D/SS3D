using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:container (2026-12_matter-model.md phase 1): a remote client reads a mug's contents off the
    /// wire as the host fills and pours it, by registry index, and reads the same again from the spawn copy after it
    /// reconnects. That the client gets in at all is the content-hash handshake accepting a matching registry. Then the
    /// client pours a mug of its own into the host's through the interaction pipeline (liquid-transfer-foundation PR1), and
    /// both views read both mugs.
    /// </summary>
    [ReagentIdBoundary("reads reagents' ids from the test script")]
    public sealed class ContainerSyncAutomation : IRemoteProofSteps
    {
        /// <summary>How far a reading may be off, in mL.</summary>
        private const float ToleranceMl = 0.5f;

        /// <summary>Server: the mug <c>place_mug</c> put down.</summary>
        private static SubstanceContainer Placed;

        public bool Handles(string opcode) =>
            opcode is "place_mug" or "fill_mug" or "pour_mug" or "assert_mug" or "hand_client_mug" or "pour_held_into_mug"
                or "assert_placed_mug" or "assert_held_mug";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "place_mug" => Place(),
            "fill_mug" => Fill(args[0], float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture)),
            "pour_mug" => Pour(float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture)),
            "assert_mug" => AssertMug(args[0], float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), timeoutSeconds),
            "hand_client_mug" => HandClientMug(args[0], float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture)),
            "pour_held_into_mug" => PourHeldIntoMug(timeoutSeconds),
            "assert_placed_mug" => AssertMug(args[0], float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), timeoutSeconds, FindPlacedMug),
            "assert_held_mug" => AssertMug(args[0], float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), timeoutSeconds, FindHeldMug),
            _ => throw new InvalidOperationException($"ContainerSyncAutomation has no step {opcode}"),
        };

        /// <summary>Server: an empty mug on the floor in front of the host's body.</summary>
        private static IEnumerator Place()
        {
            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity host))
                throw new InvalidOperationException("place_mug: the host has no body");

            Item mug = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.Mug, host.transform.position + host.transform.forward);
            if (mug == null || !mug.TryGetComponent(out Placed))
                throw new InvalidOperationException("place_mug: no mug with a substance container spawned");

            TestSignal.Emit(Placed, "MugPlaced", Placed.transform.position.ToString());
            yield return null;
        }

        /// <summary>Server: adds mL of a reagent, by its id.</summary>
        private static IEnumerator Fill(string reagentId, float volumeMl)
        {
            float added = Placed.Add(MatterAccount.Admin, SubstancesSubSystem.IndexOf(reagentId), volumeMl);
            if (Mathf.Abs(added - volumeMl) > ToleranceMl)
                throw new InvalidOperationException($"fill_mug: the mug took {added} of {volumeMl} mL of {reagentId}");

            TestSignal.Emit(Placed, "MugFilled", $"{reagentId} {added}");
            yield return null;
        }

        /// <summary>Server: takes mL of the whole mix out, as a pour does.</summary>
        private static IEnumerator Pour(float volumeMl)
        {
            Placed.RemoveVolume(MatterAccount.Admin, volumeMl);
            TestSignal.Emit(Placed, "MugPoured", volumeMl.ToString(System.Globalization.CultureInfo.InvariantCulture));
            yield return null;
        }

        /// <summary>Server: a mug with mL of a reagent in the selected hand of the one other player's body.</summary>
        private static IEnumerator HandClientMug(string reagentId, float volumeMl)
        {
            Entity client = ClientBody();
            Hand hand = client.GetComponent<Hands>()?.SelectedHand;
            if (hand == null || !hand.IsEmpty())
                throw new InvalidOperationException("hand_client_mug: the client's selected hand isn't free");

            Item mug = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Mug, client.transform.position, Quaternion.identity);
            if (mug == null || !hand.Container.AddItem(mug))
                throw new InvalidOperationException("hand_client_mug: the mug didn't go in the client's hand");

            SubstanceContainer held = mug.GetComponent<SubstanceContainer>();
            float added = held.Add(MatterAccount.Admin, SubstancesSubSystem.IndexOf(reagentId), volumeMl);
            TestSignal.Emit(held, "MugHanded", $"{reagentId} {added}");
            yield return null;
        }

        /// <summary>Client: pours the held mug into the placed one, as a click does; the server checks its reach.</summary>
        private static IEnumerator PourHeldIntoMug(float timeoutSeconds)
        {
            float start = Time.time;
            string refusal = "no held and placed mug";
            while (Time.time - start <= timeoutSeconds)
            {
                Entity body = OwnBody();
                SubstanceContainer target = FindPlacedMug();
                if (body != null && FindHeldMug() != null && target != null)
                {
                    refusal = body.GetComponent<InteractionController>()
                        .RunInteractionForTesting(target.gameObject, target.transform.position, "PourInto", IntentType.Help);
                    if (refusal == null)
                    {
                        TestSignal.Emit(target, "MugPouredInto", string.Empty);
                        yield break;
                    }
                }

                yield return null;
            }

            throw new TimeoutException($"pour_held_into_mug: {refusal}");
        }

        /// <summary>Server: the body of the one player that isn't the host.</summary>
        private static Entity ClientBody()
        {
            EntitySubSystem entities = SubSystems.Get<EntitySubSystem>();
            foreach (FishNet.Connection.NetworkConnection connection in InstanceFinder.ServerManager.Clients.Values)
            {
                if (connection != InstanceFinder.ClientManager.Connection && entities.TryGetOwnedEntity(connection, out Entity client))
                    return client;
            }

            throw new InvalidOperationException("hand_client_mug: no other player has a body");
        }

        private static Entity OwnBody() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(spawned => spawned != null && spawned.IsOwner)
                .Select(spawned => spawned.GetComponent<Entity>())
                .FirstOrDefault(entity => entity != null);

        /// <summary>The mug in this peer's own body's selected hand.</summary>
        private static SubstanceContainer FindHeldMug()
        {
            Item item = OwnBody()?.GetComponent<Hands>()?.SelectedHand?.ItemInHand;
            return item != null && item.name.StartsWith("Mug", StringComparison.Ordinal) ? item.GetComponent<SubstanceContainer>() : null;
        }

        /// <summary>The mug lying loose: the one <c>place_mug</c> put down.</summary>
        private static SubstanceContainer FindPlacedMug() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(spawned => spawned != null && spawned.name.StartsWith("Mug", StringComparison.Ordinal))
                .Select(spawned => spawned.GetComponent<Item>())
                .Where(item => item != null && !item.IsInContainer())
                .Select(item => item.GetComponent<SubstanceContainer>())
                .FirstOrDefault(container => container != null);

        /// <summary>Client: waits until the only mug it sees holds mL of the reagent, read by index through its own registry.</summary>
        private static IEnumerator AssertMug(string reagentId, float volumeMl, float timeoutSeconds) =>
            AssertMug(reagentId, volumeMl, timeoutSeconds, FindMug);

        /// <summary>Waits until <paramref name="find"/>'s mug holds mL of the reagent, read by index through this peer's registry.</summary>
        private static IEnumerator AssertMug(string reagentId, float volumeMl, float timeoutSeconds, Func<SubstanceContainer> find)
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            if (registry == null || !registry.TryGetIndex(reagentId, out ushort reagent))
                throw new InvalidOperationException($"assert_mug: this client's registry has no {reagentId}");

            float seen = -1f;
            float start = Time.time;
            while (Time.time - start <= timeoutSeconds)
            {
                SubstanceContainer mug = find();
                seen = mug != null ? MixtureOperations.GetVolume(mug.Entries, reagent) : -1f;
                if (Mathf.Abs(seen - volumeMl) <= ToleranceMl)
                {
                    TestSignal.Emit(mug, "MugSeen", $"{reagentId} {seen}");
                    yield break;
                }

                yield return null;
            }

            throw new TimeoutException($"assert_mug: after {timeoutSeconds}s the mug shows {seen} mL of {reagentId}, not {volumeMl}");
        }

        private static SubstanceContainer FindMug() =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(spawned => spawned != null && spawned.name.StartsWith("Mug", StringComparison.Ordinal))
                .OrderByDescending(spawned => spawned.ObjectId)
                .Select(spawned => spawned.GetComponent<SubstanceContainer>())
                .FirstOrDefault(container => container != null);
    }
}
