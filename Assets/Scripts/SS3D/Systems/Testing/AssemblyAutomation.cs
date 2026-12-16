using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using FishNet;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Rendering.URP;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Automation steps for <c>mppm:assembly</c>: a remote client crafts a makeshift spear and builds a machine frame
    /// to Boarded, verifies stored items are hidden and examine reports missing parts, disconnects and rejoins as a
    /// late joiner to confirm the replicated frame state and examine survive rejoin, then finishes the cell charger.
    /// </summary>
    public sealed class AssemblyAutomation : IRemoteProofSteps
    {
        private const float ClickSeconds = 6f;

        private static readonly Vector3 WorkCell = new(0f, 0f, -2f);
        private static readonly Vector3 FurnitureCell = new(-1f, 0f, -1f);
        private static readonly Vector3 StandCell = new(0f, 0f, -1f);

        public bool Handles(string opcode) => opcode is "stage_assembly_client" or "supply_assembly_client"
            or "client_craft_spear" or "client_build_boarded_frame" or "client_assert_frame_late_join"
            or "client_finish_frame" or "client_furniture_and_crafting";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds) => opcode switch
        {
            "stage_assembly_client" => StageClient(),
            "supply_assembly_client" => SupplyItem(args, timeoutSeconds),
            "client_craft_spear" => ClientCraftSpear(timeoutSeconds),
            "client_build_boarded_frame" => ClientBuildBoardedFrame(timeoutSeconds),
            "client_assert_frame_late_join" => ClientAssertLateJoin(timeoutSeconds),
            "client_finish_frame" => ClientFinishFrame(timeoutSeconds),
            "client_furniture_and_crafting" => ClientFurnitureAndCrafting(timeoutSeconds),
            _ => throw new InvalidOperationException($"AssemblyAutomation has no step {opcode}"),
        };

        /// <summary>Server: places the remote client next to a clear test-room tile with a steel rod on the floor and cable in hand.</summary>
        private static IEnumerator StageClient()
        {
            Entity client = RemoteBody("stage_assembly_client");
            Vector3 stand = new(StandCell.x, client.transform.position.y, StandCell.z);
            BodyMover.ServerTeleport(client.gameObject, stand, Quaternion.LookRotation(WorkCell - StandCell));
            yield return new WaitForSeconds(0.5f);

            // Spawn the steel rod on WorkCell and put a full cable coil in the client's hand.
            SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.SteelRod, WorkCell + Vector3.up * 0.1f);
            GiveHeld(client, Items.ElectricalCable);
            TestSignal.Emit(client, "AssemblyClientStaged");
        }

        /// <summary>Server: waits for a predicate (optional) then swaps the remote client's selected hand to <paramref name="args"/>[0].</summary>
        private static IEnumerator SupplyItem(string[] args, float timeoutSeconds)
        {
            if (args.Length < 1)
            {
                throw new InvalidOperationException("supply_assembly_client requires an item name");
            }

            string what = args[0];
            string waitFor = args.Length >= 2 ? args[1] : null;
            Entity client = null;
            yield return Wait(() => TryGetRemoteBody(out client) && client.GetComponent<Hands>()?.SelectedHand != null,
                timeoutSeconds, () => "supply_assembly_client: remote body");

            if (!string.IsNullOrEmpty(waitFor))
            {
                yield return Wait(() => ServerConditionMet(waitFor), timeoutSeconds, () => $"supply_assembly_client wait {waitFor}");
                yield return new WaitForSeconds(0.4f);
            }

            string id = ResolveItemId(what);
            GiveHeld(client, id);
            TestSignal.Emit(client, "AssemblySupplied", what);
        }

        /// <summary>Client: wraps the floor rod with 15 cable, then attaches a glass shard to make a spear.</summary>
        private static IEnumerator ClientCraftSpear(float timeoutSeconds)
        {
            Entity own = OwnBody();
            Hand hand = own.GetComponent<Hands>().SelectedHand;

            Item rod = null;
            yield return Wait(() => TryFindClientItem(AssemblyNames.SteelRod, WorkCell, out rod) && Holds(hand, AssemblyNames.ElectricalCable),
                timeoutSeconds, () => "client_craft_spear: rod on floor and cable in hand");

            yield return Click(own, rod.gameObject, "AssemblyWireRod");

            Item wiredRod = null;
            yield return Wait(() => TryFindClientItem(AssemblyNames.WiredRod, WorkCell, out wiredRod),
                timeoutSeconds, () => "client_craft_spear: WiredRod appears on floor");

            yield return Wait(() => Holds(hand, AssemblyNames.GlassShard), timeoutSeconds, () => "client_craft_spear: glass shard in hand");
            yield return Click(own, wiredRod.gameObject, "AssemblyAttachSpearHead");

            Item spear = null;
            yield return Wait(() => TryFindClientItem(AssemblyNames.MakeshiftSpear, WorkCell, out spear),
                timeoutSeconds, () => "client_craft_spear: MakeshiftSpear appears on floor");
            TestSignal.Emit(spear, "ClientCraftedSpear");
        }

        /// <summary>Client: builds a frame from 5 steel, wires it, installs a cell charger board, checks examine and hidden stored items.</summary>
        private static IEnumerator ClientBuildBoardedFrame(float timeoutSeconds)
        {
            Entity own = OwnBody();
            Hand hand = own.GetComponent<Hands>().SelectedHand;

            yield return Wait(() => Holds(hand, AssemblyNames.SteelSheet), timeoutSeconds, () => "client_build_boarded_frame: steel sheets in hand");
            Renderer sheetRenderer = hand.ItemInHand.GetComponentsInChildren<Renderer>().First(r => !InteractionOutlineView.IsOutlineRenderer(r));
            PlacedTileObject floor = FindClientFloor(WorkCell);
            yield return Click(own, floor.gameObject, "ConstructionBuildMachineFrame");

            yield return Wait(() => sheetRenderer != null && RendererHiding.IsHidden(sheetRenderer, RendererHiding.Reason.InUse),
                timeoutSeconds, () => "client_build_boarded_frame: steel sheets hide in hand on remote client");

            FrameAssembly frame = null;
            yield return Wait(() => TryFindClientFrame(WorkCell, out frame) && frame.Node == AssemblyNodes.FrameEmpty,
                timeoutSeconds, () => "client_build_boarded_frame: empty AssemblyFrame");

            yield return Wait(() => sheetRenderer == null || !RendererHiding.IsHidden(sheetRenderer, RendererHiding.Reason.InUse),
                timeoutSeconds, () => "client_build_boarded_frame: steel sheets unhide after build finishes");

            yield return Wait(() => Holds(hand, AssemblyNames.ElectricalCable), timeoutSeconds, () => "client_build_boarded_frame: cable in hand");
            yield return Click(own, frame.gameObject, "AssemblyWireFrame");
            yield return Wait(() => frame.Node == AssemblyNodes.FrameWired, timeoutSeconds, () => "client_build_boarded_frame: frame wired");

            yield return Wait(() => Holds(hand, AssemblyNames.CellChargerBoard), timeoutSeconds, () => "client_build_boarded_frame: board in hand");
            yield return Click(own, frame.gameObject, "AssemblyInstallBoard");
            yield return Wait(() => frame.Node == AssemblyNodes.FrameBoarded && frame.BoardAssetName == AssemblyNames.CellChargerBoard,
                timeoutSeconds, () => "client_build_boarded_frame: frame boarded");

            AssertFrameStateAndHiddenParts(frame, "live");
            TestSignal.Emit(frame, "ClientBuiltBoardedFrame");
        }

        /// <summary>Client (late joiner): after reconnecting, confirms the half-built frame's node, board, examine and hidden parts replicate.</summary>
        private static IEnumerator ClientAssertLateJoin(float timeoutSeconds)
        {
            FrameAssembly frame = null;
            yield return Wait(() => TryGetOwnBody(out _) && TryFindClientFrame(WorkCell, out frame)
                    && frame.Node == AssemblyNodes.FrameBoarded
                    && frame.BoardAssetName == AssemblyNames.CellChargerBoard,
                timeoutSeconds, () => "client_assert_frame_late_join: boarded frame after rejoin");

            AssertFrameStateAndHiddenParts(frame, "late-join");
            TestSignal.Emit(frame, "ClientVerifiedFrameAfterRejoin");
        }

        /// <summary>Client: installs capacitor, bolts down with wrench, finishes with screwdriver into PowerCellCharger.</summary>
        private static IEnumerator ClientFinishFrame(float timeoutSeconds)
        {
            Entity own = OwnBody();
            Hand hand = own.GetComponent<Hands>().SelectedHand;

            FrameAssembly frame = null;
            yield return Wait(() => TryFindClientFrame(WorkCell, out frame), timeoutSeconds, () => "client_finish_frame: frame");

            yield return Wait(() => Holds(hand, AssemblyNames.Capacitor), timeoutSeconds, () => "client_finish_frame: capacitor in hand");
            yield return Click(own, frame.gameObject, "AssemblyInsertPart");
            yield return Wait(() => AssemblyRecipes.HasAllParts(frame), timeoutSeconds, () => "client_finish_frame: capacitor installed");

            yield return Wait(() => Holds(hand, "Wrench"), timeoutSeconds, () => "client_finish_frame: wrench in hand");
            yield return Click(own, frame.gameObject, "FloorBolts");
            yield return Wait(() => frame.Anchored, timeoutSeconds, () => "client_finish_frame: frame bolted");

            yield return Wait(() => Holds(hand, "ScrewdriverBlue"), timeoutSeconds, () => "client_finish_frame: screwdriver in hand");
            Renderer screwdriverRenderer = hand.ItemInHand.GetComponentsInChildren<Renderer>().First(r => !InteractionOutlineView.IsOutlineRenderer(r));
            yield return Click(own, frame.gameObject, "AssemblyFinishFrame");
            yield return new WaitForSeconds(0.2f);
            if (screwdriverRenderer != null && RendererHiding.IsHidden(screwdriverRenderer, RendererHiding.Reason.InUse))
            {
                throw new InvalidOperationException("client_finish_frame: screwdriver tool was hidden in hand");
            }

            yield return Wait(() => FindClientCharger(WorkCell) != null, timeoutSeconds, () => "client_finish_frame: PowerCellCharger appears");
            TestSignal.Emit(FindClientCharger(WorkCell), "ClientFinishedCharger");
        }

        /// <summary>Client: tests remote-client in-hand nested radial stack conversion plus steel table build/top/remove/dismantle.</summary>
        private static IEnumerator ClientFurnitureAndCrafting(float timeoutSeconds)
        {
            Entity own = OwnBody();
            Hands hands = own.GetComponent<Hands>();
            Hand hand = hands.SelectedHand;

            yield return Wait(() => Holds(hand, AssemblyNames.SteelSheet), timeoutSeconds, () => "client_furniture_and_crafting: steel sheets in hand");
            Item sheets = hand.ItemInHand;
            int initialCount = sheets.StackCount;

            // 1. In-hand nested radial conversion: Build -> Steel rods (1 sheet -> 2 rods).
            own.GetComponent<InteractionController>().ShowInventoryItemInteractions(sheets);
            yield return null;
            RadialInteractionSubSystem radial = SubSystems.Get<RadialInteractionSubSystem>();
            if (!radial.IsOpen)
            {
                throw new InvalidOperationException("client_furniture_and_crafting: radial menu did not open for held steel sheets");
            }

            int buildIdx = FindRadialNode(radial, AssemblyRadialCategories.Build.Id);
            if (buildIdx < 0 || !radial.TrySelectPetalForTesting(buildIdx))
            {
                throw new InvalidOperationException("client_furniture_and_crafting: Build category missing in radial menu");
            }

            int rodsIdx = FindRadialNode(radial, "AssemblyCraftSteelRods");
            if (rodsIdx < 0 || !radial.TrySelectPetalForTesting(rodsIdx))
            {
                throw new InvalidOperationException("client_furniture_and_crafting: AssemblyCraftSteelRods missing under Build");
            }

            yield return Wait(() => sheets != null && sheets.StackCount == initialCount - 1,
                timeoutSeconds, () => "client_furniture_and_crafting: steel sheet spent on steel rods");

            // 2. Build TableFrameSteel on FurnitureCell from the 2 SteelRods (after host supplies SteelRod or client swaps hand),
            //    then install steel tabletop -> TableSteel.
            yield return Wait(() => Holds(hand, AssemblyNames.SteelRod), timeoutSeconds, () => "client_furniture_and_crafting: steel rods in hand");
            PlacedTileObject floor = FindClientFloor(FurnitureCell);
            yield return Click(own, floor.gameObject, "AssemblyBuildSteelTableFrame");

            PlacedTileObject tableFrame = null;
            yield return Wait(() => TryFindClientTile(AssemblyNames.TableFrameSteel, FurnitureCell, out tableFrame),
                timeoutSeconds, () => "client_furniture_and_crafting: TableFrameSteel appears");

            yield return Wait(() => Holds(hand, AssemblyNames.SteelSheet), timeoutSeconds, () => "client_furniture_and_crafting: steel sheet in hand");
            yield return Click(own, tableFrame.gameObject, "AssemblyTableAddSteelTop");

            PlacedTileObject tableSteel = null;
            yield return Wait(() => TryFindClientTile(AssemblyNames.TableSteel, FurnitureCell, out tableSteel),
                timeoutSeconds, () => "client_furniture_and_crafting: TableSteel appears");

            // 3. Remove tabletop with screwdriver -> TableFrameSteel, then dismantle frame with wrench.
            yield return Wait(() => Holds(hand, "ScrewdriverBlue"), timeoutSeconds, () => "client_furniture_and_crafting: screwdriver in hand");
            yield return Click(own, tableSteel.gameObject, "AssemblyTableRemoveSteelTop");
            yield return Wait(() => TryFindClientTile(AssemblyNames.TableFrameSteel, FurnitureCell, out tableFrame),
                timeoutSeconds, () => "client_furniture_and_crafting: TableFrameSteel returns after top removal");

            yield return Wait(() => Holds(hand, "Wrench"), timeoutSeconds, () => "client_furniture_and_crafting: wrench in hand");
            yield return Click(own, tableFrame.gameObject, "AssemblyDismantleSteelTableFrame");
            yield return Wait(() => !TryFindClientTile(AssemblyNames.TableFrameSteel, FurnitureCell, out _),
                timeoutSeconds, () => "client_furniture_and_crafting: TableFrameSteel dismantled");

            TestSignal.Emit(own, "ClientCompletedFurnitureAndCrafting");
        }

        private static int FindRadialNode(RadialInteractionSubSystem radial, string id)
        {
            var nodes = radial.CurrentNodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].Id == id)
                {
                    return i;
                }
            }

            return -1;
        }

        private static bool TryFindClientTile(string assetName, Vector3 near, out PlacedTileObject found)
        {
            found = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out PlacedTileObject p)
                    && p.NameString == assetName
                    && Vector3.Distance(p.transform.position, near) < 1.2f)
                .Select(n => n.GetComponent<PlacedTileObject>())
                .FirstOrDefault();
            return found != null;
        }

        private static void AssertFrameStateAndHiddenParts(FrameAssembly frame, string phase)
        {
            Transform wires = frame.transform.Find("Wires");
            Transform board = frame.transform.Find("CircuitBoard");
            if (wires == null || !wires.gameObject.activeSelf || board == null || !board.gameObject.activeSelf)
            {
                throw new InvalidOperationException($"mppm:assembly ({phase}): expected Wires and CircuitBoard stage meshes active on boarded frame");
            }

            List<ExamineSection> sections = new();
            frame.AppendSections(null, sections);
            string examine = string.Join(" | ", sections.Select(s => s.Text));
            if (!examine.Contains("cell charger") || !examine.Contains("1 capacitor"))
            {
                throw new InvalidOperationException($"mppm:assembly ({phase}): unexpected examine '{examine}'");
            }

            if (frame.PartsContainer != null)
            {
                foreach (Item stored in frame.PartsContainer.Items)
                {
                    if (stored == null)
                    {
                        continue;
                    }

                    foreach (Renderer r in stored.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.enabled && !r.forceRenderingOff)
                        {
                            throw new InvalidOperationException($"mppm:assembly ({phase}): stored item {stored.name} renderer is visible");
                        }
                    }
                }
            }
        }

        private static bool ServerConditionMet(string condition)
        {
            return condition switch
            {
                "WiredRod" => FindServerItem(AssemblyNames.WiredRod, WorkCell) != null,
                "MakeshiftSpear" => FindServerItem(AssemblyNames.MakeshiftSpear, WorkCell) != null,
                "FrameEmpty" => FindServerFrame(WorkCell) is { Node: AssemblyNodes.FrameEmpty },
                "FrameWired" => FindServerFrame(WorkCell) is { Node: AssemblyNodes.FrameWired },
                "FrameBoarded" => FindServerFrame(WorkCell) is { Node: AssemblyNodes.FrameBoarded },
                "FrameAllParts" => FindServerFrame(WorkCell) is { } f && AssemblyRecipes.HasAllParts(f),
                "FrameBolted" => FindServerFrame(WorkCell) is { Anchored: true },
                "ChargerDone" => FindServerTile(AssemblyNames.PowerCellCharger, WorkCell) != null,
                "CraftedSteelRods" => RemoteHoldsOrHasItem(AssemblyNames.SteelRod, 2),
                "TableFrameBuilt" => FindServerTile(AssemblyNames.TableFrameSteel, FurnitureCell) != null,
                "TableSteelBuilt" => FindServerTile(AssemblyNames.TableSteel, FurnitureCell) != null,
                "TableTopRemoved" => FindServerTile(AssemblyNames.TableFrameSteel, FurnitureCell) != null
                    && FindServerTile(AssemblyNames.TableSteel, FurnitureCell) == null,
                _ => false,
            };
        }

        private static bool RemoteHoldsOrHasItem(string assetName, int minCount)
        {
            if (!TryGetRemoteBody(out Entity client))
            {
                return false;
            }

            Hands hands = client.GetComponent<Hands>();
            if (hands == null)
            {
                return false;
            }

            int total = 0;
            foreach (Hand h in hands.PlayerHands)
            {
                if (h.ItemInHand != null && string.Equals(AssemblyToolCheck.ResolveAssetName(h.ItemInHand), assetName, StringComparison.Ordinal))
                {
                    total += h.ItemInHand.IsStackable ? h.ItemInHand.StackCount : 1;
                }
            }

            return total >= minCount;
        }

        private static PlacedTileObject FindServerTile(string assetName, Vector3 near) =>
            InstanceFinder.ServerManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out PlacedTileObject p)
                    && p.NameString == assetName
                    && Vector3.Distance(p.transform.position, near) < 1.2f)
                .Select(n => n.GetComponent<PlacedTileObject>())
                .FirstOrDefault();

        private static string ResolveItemId(string name) => name switch
        {
            "SteelSheet" => Items.SteelSheet,
            "SteelRod" => Items.SteelRod,
            "ElectricalCable" => Items.ElectricalCable,
            "GlassShard" => Items.GlassShard,
            "CircuitBoardCellCharger" => Items.CircuitBoardCellCharger,
            "Capacitor" => Items.Capacitor,
            "Wrench" => Items.Wrench,
            "ScrewdriverBlue" => Items.ScrewdriverBlue,
            _ => throw new InvalidOperationException($"Unknown supply item: {name}"),
        };

        private static void GiveHeld(Entity body, string itemId)
        {
            Hands hands = body.GetComponent<Hands>();
            foreach (Hand h in hands.PlayerHands)
            {
                h.ItemInHand?.Delete();
            }

            Item spawned = SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(itemId, hands.SelectedHand.Container);
            if (spawned == null)
            {
                throw new InvalidOperationException($"GiveHeld: failed to spawn {itemId} into selected hand");
            }

            if (itemId == Items.SteelRod && spawned.IsStackable && spawned.StackCount < 4)
            {
                spawned.SetStackCount(4);
            }
        }

        private static bool Holds(Hand hand, string expectedAssetName) =>
            hand != null && hand.ItemInHand != null
            && string.Equals(AssemblyToolCheck.ResolveAssetName(hand.ItemInHand), expectedAssetName, StringComparison.Ordinal);

        private static Item FindServerItem(string assetName, Vector3 near) =>
            InstanceFinder.ServerManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out Item item) && !item.IsInContainer()
                    && string.Equals(AssemblyToolCheck.ResolveAssetName(item), assetName, StringComparison.Ordinal)
                    && Vector3.Distance(item.transform.position, near) < 2f)
                .Select(n => n.GetComponent<Item>())
                .FirstOrDefault();

        private static FrameAssembly FindServerFrame(Vector3 near) =>
            InstanceFinder.ServerManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out FrameAssembly f)
                    && Vector3.Distance(f.transform.position, near) < 1.5f)
                .Select(n => n.GetComponent<FrameAssembly>())
                .FirstOrDefault();

        private static bool TryFindClientItem(string assetName, Vector3 near, out Item found)
        {
            found = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out Item item) && !item.IsInContainer()
                    && string.Equals(AssemblyToolCheck.ResolveAssetName(item), assetName, StringComparison.Ordinal)
                    && Vector3.Distance(item.transform.position, near) < 2f)
                .Select(n => n.GetComponent<Item>())
                .FirstOrDefault();
            return found != null;
        }

        private static bool TryFindClientFrame(Vector3 near, out FrameAssembly found)
        {
            found = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out FrameAssembly frame)
                    && Vector3.Distance(frame.transform.position, near) < 1.5f)
                .Select(n => n.GetComponent<FrameAssembly>())
                .FirstOrDefault();
            return found != null;
        }

        private static GameObject FindClientCharger(Vector3 near) =>
            InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out PlacedTileObject p)
                    && p.NameString == AssemblyNames.PowerCellCharger
                    && Vector3.Distance(p.transform.position, near) < 1.5f)
                .Select(n => n.gameObject)
                .FirstOrDefault();

        private static PlacedTileObject FindClientFloor(Vector3 near)
        {
            PlacedTileObject floor = InstanceFinder.ClientManager.Objects.Spawned.Values
                .Where(n => n != null && n.TryGetComponent(out PlacedTileObject p)
                    && p.Layer == TileLayer.Turf && p.GenericType == TileObjectGenericType.Floor
                    && Vector3.Distance(p.transform.position, near) < 0.75f)
                .Select(n => n.GetComponent<PlacedTileObject>())
                .FirstOrDefault();
            return floor != null ? floor : throw new InvalidOperationException($"No floor tile near {near}");
        }

        private static IEnumerator Click(Entity own, GameObject target, string interaction)
        {
            float start = Time.time;
            string refusal;
            while ((refusal = Run(own, target, interaction)) != null)
            {
                if (Time.time - start > ClickSeconds)
                {
                    throw new InvalidOperationException($"{interaction} on {target.name}: {refusal}");
                }

                yield return null;
            }
        }

        private static string Run(Entity own, GameObject target, string interaction)
        {
#if UNITY_EDITOR
            Vector3 point = target.transform.position + Vector3.up * 0.25f;
            return own.GetComponent<InteractionController>().RunInteractionForTesting(target, point, interaction, IntentType.Help);
#else
            return "RunInteractionForTesting is editor-only";
#endif
        }

        private static bool TryGetOwnBody(out Entity body) =>
            SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out body);

        private static Entity OwnBody() => TryGetOwnBody(out Entity body)
            ? body
            : throw new InvalidOperationException("AssemblyAutomation: this process has no body");

        private static bool TryGetRemoteBody(out Entity found)
        {
            foreach (Entity body in SubSystems.Get<EntitySubSystem>().SpawnedPlayers)
            {
                if (body != null && !body.IsOwner && body.Owner.IsValid)
                {
                    found = body;
                    return true;
                }
            }

            found = null;
            return false;
        }

        private static Entity RemoteBody(string step) =>
            TryGetRemoteBody(out Entity body)
                ? body
                : throw new InvalidOperationException($"{step}: no remote body");

        private static IEnumerator Wait(Func<bool> condition, float timeoutSeconds, Func<string> label)
        {
            float start = Time.time;
            while (!condition())
            {
                if (Time.time - start > timeoutSeconds)
                {
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for {label()}");
                }

                yield return null;
            }
        }
    }
}
