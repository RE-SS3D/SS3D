using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Assembly;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Atmospherics.Pipes;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    /// <summary>
    /// A wrench takes a real Supply pipe out of a pressurised line under the test room's floor, the gas throws its holder,
    /// and the pipe item laid back on the plating and wrenched down joins the line again (pipe-wrenching plan).
    /// </summary>
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Atmos)]
    public class PipeWrenchScenarios : ScenarioFixture
    {
        private const string SupplyPipe = "AtmosPipesSupply";
        private const float LineKpa = 1500f;

        private static AtmosSubSystem Atmos => SubSystems.Get<AtmosSubSystem>();

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        // Guards: the wrench on a real pipe prefab finds it covered, then takes it out of a pressurised line once the floor is up, which splits the line, throws its holder and hands back the pipe's own item; that item laid on the plating and wrenched down joins the line again (PipeWrench, PipeFitting, PipeWrenchRules, PipeItemRecipe, ConstructionService) · Not cheaper because: the interaction pipeline, the tile placement, the atmos registry's rebuild and the ragdoll's throw only meet in a live round
        [UnityTest]
        public IEnumerator APressurisedPipe_ThrowsItsWrencher_AndGoesBackIn()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            // Row 1 of the test room is floor from x 0 to 2, within a tile of its centre.
            Vector3 left = new(0f, 0f, 1f);
            Vector3 middle = new(1f, 0f, 1f);
            Vector3 right = new(2f, 0f, 1f);
            foreach (Vector3 cell in new[] { left, middle, right })
                Assert.IsTrue(TurfAt(cell) is { GenericType: TileObjectGenericType.Floor }, $"{cell} is floor");

            PlacedTileObject[] pipes = { Place(left), Place(middle), Place(right) };
            yield return WaitFor(() => Network(pipes[0]) != null && Network(pipes[0]) == Network(pipes[2]), "the pipes join", 5f);
            Assert.IsTrue(Atmos.PipeRegistry.TryFillNetwork(GasPipeSegmentKey.From(pipes[1]), AtmosGasMix.Air(), LineKpa));

            PipeWrench wrench = pipes[1].GetComponent<PipeWrench>();
            Assert.IsNotNull(wrench, "the Supply pipe prefab has its wrench");
            Assert.That(wrench.Problem(), Is.EqualTo(PipeFitProblem.FloorInTheWay), "the floor tile covers it");
            PlacedTileObject floor = TurfAt(middle);
            Assert.IsTrue(Tiles.Construction.TryClearTile(middle, TileLayer.Turf, floor.Direction).Success, "the floor tile comes up");
            Assert.That(wrench.Problem(), Is.EqualTo(PipeFitProblem.None));

            Item tool = SubSystems.Get<ItemSubSystem>().SpawnItem(Items.Wrench, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(tool));
            Teleport(Body, middle + Vector3.back + (Vector3.up * Body.transform.position.y));
            yield return Hold(0.25f);
            Ragdoll ragdoll = Body.GetComponent<Ragdoll>();
            Vector3 before = PelvisOf(ragdoll, Body.transform.position);
            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                pipes[1].gameObject, pipes[1].transform.position + (Vector3.up * 0.1f), "TakeOutInteraction", IntentType.Help);
            Assert.IsNull(refusal, $"a wrench takes it out: {refusal}");
            yield return WaitFor(() => pipes[1] == null, "the pipe comes out", PipeWrenchRules.Seconds + 3f);

            Assert.IsTrue(ragdoll.IsKnockedDown, "the gas knocks its wrencher down");
            yield return Hold(1.5f);
            float distance = Vector3.Distance(Flat(before), Flat(PelvisOf(ragdoll, Body.transform.position)));
            Debug.Log($"[PipeWrenchScenarios] thrown {distance:F2} m at {LineKpa} kPa");
            Assert.That(distance, Is.GreaterThan(0.5f), "and throws them");

            Atmos.PipeSimulation.FlushTopology();
            yield return WaitFor(() => Network(pipes[0]) != null && Network(pipes[2]) != null && Network(pipes[0]) != Network(pipes[2]),
                "the line is cut in two", 3f);
            Assert.That(Network(pipes[0]).GetPressure(Atmos.PipeSimulation.GasTypeCount), Is.GreaterThan(LineKpa * 0.9f), "the cut end seals");

            PipeFitting item = Object.FindObjectsByType<PipeFitting>(FindObjectsSortMode.None).SingleOrDefault();
            Assert.IsNotNull(item, "the pipe came back as an item");
            Assert.That(item.Pipe, Is.EqualTo(SupplyPipe), "a Supply pipe item");

            // Hands stay out of use until the body is all the way up.
            yield return WaitFor(() => Body.GetComponent<Hands>().SelectedHand.CanUseHand, "its wrencher gets up", 15f);
            AssemblyItemSpawner.PlaceLooseAt(item.GetComponent<Item>(), middle + (Vector3.up * 0.2f));
            yield return Hold(1f);
            Teleport(Body, middle + Vector3.back + (Vector3.up * Body.transform.position.y));
            yield return Hold(0.25f);
            if (Body.GetComponent<Hands>().SelectedHand.ItemInHand != tool)
            {
                EmptyHands(Body);
                Assert.IsTrue(Body.GetComponent<Hands>().SelectedHand.Container.AddItem(tool));
            }

            Assert.That(item.Problem(), Is.EqualTo(PipeFitProblem.None), "bare plating, its line free");
            refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(
                item.gameObject, item.transform.position, "FitInteraction", IntentType.Help);
            Assert.IsNull(refusal, $"a wrench fits it: {refusal}");
            yield return WaitFor(() => item == null, "the item is used up", PipeWrenchRules.Seconds + 3f);

            Assert.IsTrue(Tiles.QueryService.TryGetOccupant(Tiles.QueryService.WorldToTile(middle, Atmos.Simulation.MapId),
                TileLayer.PipeLeft, Direction.North, out ITileOccupant back), "a Supply pipe is in again");
            Atmos.PipeSimulation.FlushTopology();
            yield return WaitFor(() => Network(pipes[0]) != null && Network(pipes[0]) == Network(pipes[2]), "the line is whole again", 3f);
            Assert.That(((PlacedTileObject)back).NameString, Is.EqualTo(SupplyPipe));
        }

        private static Vector3 Flat(Vector3 v) => new(v.x, 0f, v.z);

        private static Vector3 PelvisOf(Ragdoll ragdoll, Vector3 fallback)
        {
            Animator animator = ragdoll.GetComponentInChildren<Animator>();
            Transform hips = animator != null && animator.isHuman ? animator.GetBoneTransform(HumanBodyBones.Hips) : null;
            return hips != null ? hips.position : fallback;
        }

        private static PlacedTileObject TurfAt(Vector3 cell) =>
            Tiles.QueryService.TryGetOccupant(Tiles.QueryService.WorldToTile(cell, Atmos.Simulation.MapId), TileLayer.Turf,
                Direction.North, out ITileOccupant occupant)
                ? occupant as PlacedTileObject
                : null;

        private static GasPipeNetworkRecord Network(PlacedTileObject pipe) =>
            pipe != null && Atmos.PipeRegistry.TryGetNetworkForSegment(GasPipeSegmentKey.From(pipe), out _, out GasPipeNetworkRecord record)
                ? record
                : null;

        private static PlacedTileObject Place(Vector3 position)
        {
            var tile = (TileObjectSo)Tiles.GetAsset(SupplyPipe);
            Assert.IsTrue(Tiles.CurrentMap.PlaceTileObject(tile, position, Direction.North, true, false, false, out GameObject placed),
                $"{SupplyPipe} places at {position}");
            return placed.GetComponent<PlacedTileObject>();
        }
    }
}
