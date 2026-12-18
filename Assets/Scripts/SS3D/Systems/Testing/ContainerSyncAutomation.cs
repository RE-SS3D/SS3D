using System;
using System.Collections;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for mppm:container (2026-12_matter-model.md phase 1): a remote client reads a mug's contents off the
    /// wire as the host fills and pours it, by registry index, and reads the same again from the spawn copy after it
    /// reconnects. That the client gets in at all is the content-hash handshake accepting a matching registry.
    /// </summary>
    [ReagentIdBoundary("reads reagents' ids from the test script")]
    public sealed class ContainerSyncAutomation : IRemoteProofSteps
    {
        /// <summary>How far a reading may be off, in mL.</summary>
        private const float ToleranceMl = 0.5f;

        /// <summary>Server: the mug <c>place_mug</c> put down.</summary>
        private static SubstanceContainer Placed;

        public bool Handles(string opcode) => opcode is "place_mug" or "fill_mug" or "pour_mug" or "assert_mug";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "place_mug" => Place(),
            "fill_mug" => Fill(args[0], float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture)),
            "pour_mug" => Pour(float.Parse(args[0], System.Globalization.CultureInfo.InvariantCulture)),
            "assert_mug" => AssertMug(args[0], float.Parse(args[1], System.Globalization.CultureInfo.InvariantCulture), timeoutSeconds),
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

        /// <summary>Client: waits until the only mug it sees holds mL of the reagent, read by index through its own registry.</summary>
        private static IEnumerator AssertMug(string reagentId, float volumeMl, float timeoutSeconds)
        {
            ReagentRegistry registry = SubstancesSubSystem.CurrentRegistry;
            if (registry == null || !registry.TryGetIndex(reagentId, out ushort reagent))
                throw new InvalidOperationException($"assert_mug: this client's registry has no {reagentId}");

            float seen = -1f;
            float start = Time.time;
            while (Time.time - start <= timeoutSeconds)
            {
                SubstanceContainer mug = FindMug();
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
