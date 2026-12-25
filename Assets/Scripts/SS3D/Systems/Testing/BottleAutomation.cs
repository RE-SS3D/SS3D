using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using FishNet.Object;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Cleaning;
using SS3D.Systems.Engineering;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for the bottle-break smoke scenario: a client buys a bottle at a Booze-O-Mat with no free hand, so it is
    /// left full at the slot (economy.md §5); the server throws it and it breaks (chemistry.md §3). Every client must see it
    /// whole, then broken, and one that joins after it broke must see it broken from the spawn copy alone.
    /// </summary>
    public sealed class BottleAutomation : IRemoteProofSteps
    {
        private const string Vendor = "VendorBoozeOMat";
        private const int Product = 0;

        // MachineInterfaceControlIds.Vending, which this assembly can't reference: the screens' assembly references this one.
        private const byte SelectProduct = 0;
        private const byte TakeTrayItem = 1;
        private const byte ReadId = 2;

        // Cells from a body to look for room for the machine.
        private const int SearchCells = 4;

        public bool Handles(string opcode) => opcode is "place_booze_vendor" or "buy_bottle" or "wait_bottle_bought"
            or "break_bottle" or "assert_bottle";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "place_booze_vendor" => PlaceVendor(timeoutSeconds),
            "buy_bottle" => Buy(timeoutSeconds),
            "wait_bottle_bought" => WaitBought(timeoutSeconds),
            "break_bottle" => Break(timeoutSeconds),
            "assert_bottle" when args.Length == 1 && args[0] is ("whole" or "broken") => AssertSeen(args[0] == "broken", timeoutSeconds),
            _ => throw new InvalidOperationException($"BottleAutomation has no step {opcode} {string.Join(" ", args)}"),
        };

        /// <summary>Server: puts a Booze-O-Mat near the first body, and the bodies in line in front of it, all within reach.</summary>
        private static IEnumerator PlaceVendor(float timeoutSeconds)
        {
            Entity[] bodies = SubSystems.Get<EntitySubSystem>().SpawnedPlayers.Where(player => player != null).ToArray();
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            TileObjectSo machine = (TileObjectSo)tiles.GetAsset(Vendor);
            Vector3 from = bodies[0].transform.position;
            GameObject placed = null;
            Vector3 cell = default;
            for (int i = 0; i < (2 * SearchCells + 1) * (2 * SearchCells + 1) && placed == null; i++)
            {
                cell = new Vector3(Mathf.Round(from.x) + (i % (2 * SearchCells + 1)) - SearchCells, 0f,
                    Mathf.Round(from.z) + (i / (2 * SearchCells + 1)) - SearchCells);
                // Nothing on the two cells before it, a table included: the bottle would lean on it, and the bodies stand there.
                if (!Physics.OverlapBox(new Vector3(cell.x, from.y + 0.7f, cell.z - 1.4f), new Vector3(0.45f, 0.6f, 0.8f), Quaternion.identity,
                        Physics.AllLayers, QueryTriggerInteraction.Ignore).Any(hit => hit.GetComponentInParent<Entity>() == null)
                    && Physics.Raycast(new Vector3(cell.x, from.y + 0.5f, cell.z - 1.4f), Vector3.down, 1f, Physics.AllLayers, QueryTriggerInteraction.Ignore))
                {
                    PlaceResult result = tiles.Construction.TryPlaceTile(machine, cell, Direction.South, replaceExisting: false, skipBuildCheck: false);
                    placed = result.Success ? result.Instance : null;
                }
            }

            if (placed == null)
                throw new InvalidOperationException($"place_booze_vendor: no room for {Vendor} near {from}");

            for (int i = 0; i < bodies.Length; i++)
            {
                BodyMover.ServerTeleport(bodies[i].gameObject, new Vector3(cell.x, from.y, cell.z - 1.2f - (i * 0.7f)), Quaternion.identity);
            }

            IWiredVendor vendor = placed.GetComponent<IWiredVendor>();
            yield return Wait(() => vendor.WiringPowered, timeoutSeconds, () => "place_booze_vendor: power");
            TestSignal.Emit(vendor, "BoozeVendorPlaced", cell.ToString());
        }

        /// <summary>Client: opens the machine's screen, reads its ID, picks the first bottle and takes it, as its player would.</summary>
        private static IEnumerator Buy(float timeoutSeconds)
        {
            MonoBehaviour vendor = null;
            yield return Wait(() => (vendor = Seen<IWiredVendor>().Cast<MonoBehaviour>()
                .FirstOrDefault(machine => machine.name.StartsWith(Vendor, StringComparison.Ordinal))) != null,
                timeoutSeconds, () => $"buy_bottle: to see {Vendor}");
            yield return new WaitForSeconds(3f);

            if (!SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity body))
                throw new InvalidOperationException("buy_bottle: this client has no body");
            if (body.GetComponent<Hands>().SelectedHand.IsEmpty())
                throw new InvalidOperationException("buy_bottle: the selected hand is empty, so the bottle would go in it");

            InteractionController controller = body.GetComponent<InteractionController>();
            string refusal = null;
            yield return Wait(() => TryOpen(controller, vendor.gameObject, out refusal), timeoutSeconds, () => "buy_bottle: " + refusal);
            yield return new WaitForSeconds(1f);
            Press(vendor, ReadId, 0);
            yield return new WaitForSeconds(3f);
            Press(vendor, SelectProduct, Product);
            yield return new WaitForSeconds(3f);
            Press(vendor, TakeTrayItem, 0);
            TestSignal.Emit(vendor, "BottleTaken");
        }

        /// <summary>Client: opens the screen as a click does, so the server checks reach and gates. InteractionTestRunner does it in the editor only.</summary>
        private static bool TryOpen(InteractionController controller, GameObject machine, out string refusal)
        {
            Vector3 point = machine.transform.position + Vector3.up;
            List<InteractionEntry> viable = controller.GetViableInteractionsFromTarget(machine, true, point, Vector3.up, out InteractionEvent click);
            InteractionEntry open = viable.Find(entry => entry.Interaction.Id.Name == "OpenMachineInterfaceInteraction");
            if (open.Interaction == null)
            {
                refusal = "can't open it, only: " + string.Join(", ", viable.Select(entry => entry.Interaction.Id.Name));
                return false;
            }

            click.Target = open.Target ?? click.Target;
            if (!InteractionDispatch.TryGetNetworkTarget(click, out NetworkObject target) || !controller.BeginOwnerInteraction(open.Interaction, click))
            {
                refusal = "the click was dropped";
                return false;
            }

            controller.SendRunInteraction(target, point, open);
            refusal = null;
            return true;
        }

        /// <summary>Client: sends a press on the open screen, MachineInterfaceBehaviour.CmdSetActionControl, by name for the same reason.</summary>
        private static void Press(MonoBehaviour vendor, byte control, int value) =>
            vendor.GetType().GetMethod("CmdSetActionControl").Invoke(vendor, new object[] { control, value, null });

        /// <summary>Server: the bottle was sold and stands at the slot, upright and full.</summary>
        private static IEnumerator WaitBought(float timeoutSeconds)
        {
            BreakableBottle bottle = null;
            yield return Wait(() => (bottle = Bottle()) != null, timeoutSeconds, () => "wait_bottle_bought: a sale");
            yield return new WaitForSeconds(2f);
            float volume = bottle.GetComponent<SubstanceContainer>().CurrentVolumeMl;
            float tilt = Vector3.Angle(bottle.transform.up, Vector3.up);
            if (bottle.GetComponent<Item>().Container != null || bottle.IsBroken || volume < 749f || tilt > 10f)
            {
                throw new InvalidOperationException($"wait_bottle_bought: held {bottle.GetComponent<Item>().Container != null}, "
                    + $"broken {bottle.IsBroken}, {volume} mL, {tilt} degrees off upright");
            }

            TestSignal.Emit(bottle, "BottleBought", $"{volume} mL");
        }

        /// <summary>Server: throws the bottle as a hand would, and waits for it to break.</summary>
        private static IEnumerator Break(float timeoutSeconds)
        {
            BreakableBottle bottle = Bottle();
            if (bottle == null)
                throw new InvalidOperationException("break_bottle: no bottle");

            Item item = bottle.GetComponent<Item>();
            if (!item.ServerLaunch(new Vector3(0f, 3f, -1f), new Vector3(6f, 0f, 0f), continuous: true))
                throw new InvalidOperationException("break_bottle: the launch was refused");

            foreach (IThrowReleaseHandler handler in item.GetComponents<IThrowReleaseHandler>())
            {
                handler.ServerOnThrown(null);
            }

            yield return Wait(() => bottle.IsBroken, timeoutSeconds, () => $"break_bottle: it to break, at {bottle.transform.position}");
            TestSignal.Emit(bottle, "BottleBroken");
        }

        /// <summary>Client: sees the one bottle whole and full, or broken and empty: its state, its models, its name and its drink.</summary>
        private static IEnumerator AssertSeen(bool broken, float timeoutSeconds)
        {
            string seen = null;
            yield return Wait(() =>
            {
                BreakableBottle bottle = Bottle();
                if (bottle == null)
                {
                    seen = "no bottle";
                    return false;
                }

                bool whole = bottle.transform.Find("Whole").gameObject.activeSelf;
                bool shards = bottle.transform.Find("Broken").gameObject.activeSelf;
                string name = bottle.GetComponent<Item>().Name;
                float volume = bottle.GetComponent<SubstanceContainer>().CurrentVolumeMl;
                seen = $"broken {bottle.IsBroken}, whole model {whole}, broken model {shards}, \"{name}\", {volume} mL";
                return bottle.IsBroken == broken && whole != broken && shards == broken
                    && name.Contains("broken", StringComparison.OrdinalIgnoreCase) == broken && (broken ? volume < 0.5f : volume > 749f);
            }, timeoutSeconds, () => $"assert_bottle {(broken ? "broken" : "whole")}: sees {seen}");
            TestSignal.Emit(Bottle(), "BottleSeen", seen);
        }

        private static BreakableBottle Bottle() => Seen<BreakableBottle>().FirstOrDefault();

        /// <summary>What this process has spawned, server or client.</summary>
        private static IEnumerable<T> Seen<T>()
            where T : class
        {
            IReadOnlyDictionary<int, NetworkObject> spawned = InstanceFinder.IsServerStarted
                ? InstanceFinder.ServerManager.Objects.Spawned
                : InstanceFinder.ClientManager.Objects.Spawned;
            return spawned.Values.Where(o => o != null).Select(o => o.GetComponent<T>()).Where(found => found != null);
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
