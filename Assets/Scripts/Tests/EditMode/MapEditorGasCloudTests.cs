using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Data.Persistence;
using SS3D.Systems.Persistence;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Commands;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.UI;
using SS3D.Systems.Tile.TileMapCreator;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The map editor's Substances › Gases tab: clouds of gas that float over a tile while the map is edited and go into its
    /// air once the round runs, kept with the map (creative-mode.md §2).
    /// </summary>
    public sealed class MapEditorGasCloudTests
    {
        private static readonly Vector3 Here = new(3f, 0f, -2f);

        private FakeGases _gases;
        private MapEditorGasSession _session;
        private MapEditorCommandService _service;

        [SetUp]
        public void SetUp()
        {
            _gases = new FakeGases();
            _session = new MapEditorGasSession(_gases, new MapEditorGasCloudView(isShowingReleased: null));
            _session.Begin();
            _service = new MapEditorCommandService();
            _service.Bind(null, null, null);
        }

        [TearDown]
        public void TearDown() => _session.Dispose();

        [Test]
        public void PlacingOnACloud_AddsToIt_AndUndoTakesBackWhatItAdded()
        {
            Assert.IsTrue(Place("plasma", 50f));
            Assert.IsTrue(Place("oxygen", 20f));
            Assert.AreEqual(70f, _gases.MolesAt(Here), 0.001f);

            _service.Undo();
            Assert.AreEqual(50f, _gases.MolesAt(Here), 0.001f);
            _service.Undo();
            Assert.AreEqual(0, _gases.Store.Count);

            _service.Redo();
            Assert.AreEqual(50f, _gases.MolesAt(Here), 0.001f);
        }

        [Test]
        public void AFullCloud_TakesNoMore_AndThatIsNoUndoStep()
        {
            Place("plasma", 600f);
            Place("plasma", 600f);
            Assert.AreEqual(MapEditorSubstances.MostAmount, _gases.MolesAt(Here), 0.001f);

            Assert.IsFalse(Place("plasma", 5f));
            Assert.AreEqual(2, _service.UndoDepth);

            _service.Undo();
            Assert.AreEqual(600f, _gases.MolesAt(Here), 0.001f, "undo takes out the 400 moles that fit, not 600");
        }

        [Test]
        public void Erasing_TakesTheAmountInTheMixesShares_AndUndoPutsItBack()
        {
            Place("plasma", 30f);
            Place("oxygen", 10f);

            Assert.IsTrue(Clear(20f));
            Assert.IsTrue(_gases.Store.TryGet(MapEditorGasCloudStore.TileOf(Here), out MapEditorGasCloud cloud, out _));
            Assert.AreEqual(15f, MolesOf(cloud, "plasma"), 0.001f);
            Assert.AreEqual(5f, MolesOf(cloud, "oxygen"), 0.001f);

            _service.Undo();
            Assert.AreEqual(40f, _gases.MolesAt(Here), 0.001f);
        }

        [TestCase(1000f)]
        [TestCase(float.NaN)]
        [TestCase(0f)]
        public void ErasingMoreThanTheCloud_OrAnAmountNoTileTakes_TakesItAll(float moles)
        {
            Place("plasma", 30f);

            Assert.IsTrue(Clear(moles));
            Assert.AreEqual(0, _gases.Store.Count);

            _service.Undo();
            Assert.AreEqual(30f, _gases.MolesAt(Here), 0.001f);
        }

        [Test]
        public void ErasingWhereThereIsNoCloud_IsNoUndoStep()
        {
            Assert.IsFalse(Clear(10f));
            Assert.AreEqual(0, _service.UndoDepth);
        }

        [Test]
        public void ACloud_IsLetGoOnce_AndStaysPartOfTheMap()
        {
            MapEditorGasCloudStore store = new();
            store.Add(Vector2Int.zero, 0f, "plasma", 40f);
            List<MapEditorGasCloud> going = new();

            Assert.IsTrue(store.Release(going));
            Assert.AreEqual(40f, MolesOf(going.Single(), "plasma"), 0.001f);
            Assert.IsFalse(store.Release(going), "what went into the air goes once");

            Assert.AreEqual(1, store.Count);
            Assert.IsTrue(store.TryGet(Vector2Int.zero, out MapEditorGasCloud kept, out bool isReleased));
            Assert.IsTrue(isReleased);
            Assert.AreEqual(40f, MolesOf(kept, "plasma"), 0.001f);
        }

        [Test]
        public void GasAddedToACloudThatWasLetGo_IsAllThatGoesNext()
        {
            MapEditorGasCloudStore store = new();
            store.Add(Vector2Int.zero, 0f, "plasma", 40f);
            List<MapEditorGasCloud> going = new();
            store.Release(going);

            store.Add(Vector2Int.zero, 0f, "plasma", 10f);
            store.Add(Vector2Int.zero, 0f, "oxygen", 5f);
            Assert.IsTrue(store.Release(going));
            Assert.AreEqual(10f, MolesOf(going.Single(), "plasma"), 0.001f);
            Assert.AreEqual(5f, MolesOf(going.Single(), "oxygen"), 0.001f);
        }

        [Test]
        public void TakingFromACloudThatWasLetGo_NeverFloatsItAgain()
        {
            MapEditorGasCloudStore store = new();
            store.Add(Vector2Int.zero, 0f, "plasma", 40f);
            List<MapEditorGasCloud> going = new();
            store.Release(going);

            store.Take(Vector2Int.zero, "plasma", 15f);
            Assert.IsTrue(store.TryGet(Vector2Int.zero, out _, out bool isReleased));
            Assert.IsTrue(isReleased);
            Assert.IsFalse(store.Release(going));
        }

        [Test]
        public void Clients_AreToldOfACloudThatChanged_AndOneThatWent()
        {
            MapEditorGasCloudStore store = new();
            List<Vector2Int> changed = new();
            store.Add(Vector2Int.one, 0f, "plasma", 5f);
            Assert.IsTrue(store.TakeChanges(changed));
            Assert.AreEqual(Vector2Int.one, changed.Single());
            Assert.IsFalse(store.TakeChanges(changed));

            store.RemoveAll();
            Assert.IsTrue(store.TakeChanges(changed));
            Assert.AreEqual(0f, store.MolesAt(Vector2Int.one));
        }

        [Test]
        public void APutCloud_IsCutToAFullOne_AndLeavesOutEmptyGases()
        {
            MapEditorGasCloudStore store = new();
            store.Put(new MapEditorGasCloud
            {
                Position = new Vector3(2f, 0f, 1f),
                Gases = new[]
                {
                    new MapEditorGasPortion { GasId = "plasma", Moles = 900f },
                    new MapEditorGasPortion { GasId = "oxygen", Moles = 0f },
                    new MapEditorGasPortion { GasId = "nitrogen", Moles = 300f },
                },
            });

            Assert.IsTrue(store.TryGet(new Vector2Int(2, 1), out MapEditorGasCloud cloud, out _));
            Assert.AreEqual(2, cloud.Gases.Length);
            Assert.AreEqual(MapEditorSubstances.MostAmount, store.MolesAt(new Vector2Int(2, 1)), 0.001f);
        }

        [Test]
        public void AStationFile_KeepsEveryCloud()
        {
            Place("plasma", 50f);
            Place("oxygen", 20f);

            GasCloudPersistenceContributor contributor = new();
            string json = JsonUtility.ToJson(contributor.Capture());
            _gases.Store.RemoveAll();
            contributor.Restore(contributor.DeserializePayload(json), new PersistenceContext());

            MapEditorGasCloud cloud = _gases.Store.All().Single();
            Assert.AreEqual(Here, cloud.Position);
            Assert.AreEqual(50f, MolesOf(cloud, "plasma"), 0.001f);
            Assert.AreEqual(20f, MolesOf(cloud, "oxygen"), 0.001f);
        }

        [Test]
        public void AStationFileFromBeforeGasClouds_HasNone()
        {
            GasCloudPersistenceContributor contributor = new();
            Assert.DoesNotThrow(() => contributor.Restore(contributor.DeserializePayload("{}"), new PersistenceContext()));
            Assert.AreEqual(0, _gases.Store.Count);
            Assert.AreEqual("gas-clouds", contributor.ContributorId);
        }

        [TestCase("gas-cloud:plasma", 0f)]
        [TestCase("gas-cloud:plasma", -5f)]
        [TestCase("gas-cloud:plasma", 1001f)]
        [TestCase("gas-cloud:plasma", float.NaN)]
        [TestCase("gas-cloud:", 5f)]
        [TestCase("plasma", 5f)]
        [TestCase(null, 5f)]
        public void APlaceNoEditorSends_MakesNoCommand(string assetName, float moles)
        {
            List<IMapEditorCommand> commands = new();
            Assert.IsFalse(MapEditorCommandFactory.TryCreatePlaceCommands(
                MapEditorGasCatalog.Place(assetName, Here, moles), _service.Context, commands));
            Assert.IsEmpty(commands);
        }

        [Test]
        public void GasCloudEdits_AreOnesAClientMayAskFor()
        {
            Assert.IsTrue(MapEditorCommandFactory.IsClientKind(MapEditorCommandKind.PlaceGasCloud));
            Assert.IsTrue(MapEditorCommandFactory.IsClientKind(MapEditorCommandKind.ClearGasCloud));
            Assert.IsTrue(MapEditorCommandFactory.IsPlaceKind(MapEditorCommandKind.PlaceGasCloud));
        }

        [Test]
        public void TheTab_ListsTheStationsGases_InTheirOrder()
        {
            MapEditorCatalog catalog = new();
            catalog.Build(Array.Empty<GenericObjectSo>(), null);

            string[] labels = catalog.Query(MapEditorMode.Substances, MapEditorSubcategory.Gases, null)
                .Select(MapEditorCatalog.DisplayLabel).ToArray();
            CollectionAssert.AreEqual(new[] { "Oxygen", "Nitrogen", "Plasma" }, labels);
            Assert.IsTrue(MapEditorCatalog.IsVirtualKey(MapEditorGasCatalog.Encode("plasma")));
            Assert.AreEqual("Plasma", MapEditorCatalog.SearchTermFor(MapEditorGasCatalog.Encode("plasma")));
            Assert.AreEqual("Plasma, 50 mol", MapEditorGasCatalog.Label("plasma", 50f));
        }

        [Test]
        public void ASessionThatEnds_DisposesTheGases_RatherThanDroppingThem()
        {
            Assert.AreSame(_gases, MapEditorGases.Current);

            SessionScope.EndSession();

            Assert.IsNull(MapEditorGases.Current);
            Assert.AreEqual(1, _gases.Disposals, "they stop listening");
            Assert.IsTrue(SessionResets().Single().IsLeak, "the editor's hub should have ended them first");
        }

        [Test]
        public void GasesTheEditorEnded_AreNoLeakWhenTheSessionEnds()
        {
            _session.Dispose();

            SessionScope.EndSession();

            Assert.IsNull(MapEditorGases.Current);
            Assert.AreEqual(1, _gases.Disposals);
            Assert.IsEmpty(SessionResets());
        }

        [Test]
        public void AWholeList_DropsTheCloudsItLeavesOut_AndKeepsTheOthers()
        {
            Vector2Int kept = new(1, 1);
            Vector2Int gone = new(2, 2);
            Vector2Int added = new(3, 3);
            MapEditorGasCloudView view = _session.Clouds;
            view.Apply(new MapEditorGasCloudsMessage { Clouds = new[] { Cloud(kept, 10f), Cloud(gone, 20f) } });

            view.Apply(new MapEditorGasCloudsMessage { Clouds = new[] { Cloud(added, 5f) } });
            Assert.AreEqual(3, view.Count, "a change leaves the other clouds alone");

            view.Apply(new MapEditorGasCloudsMessage { Clouds = new[] { Cloud(kept, 15f), Cloud(added, 5f) }, IsAll = true });
            Assert.AreEqual(2, view.Count);
            Assert.IsFalse(view.TryGetAt(gone, out _, out _));
            Assert.IsTrue(view.TryGetAt(kept, out _, out float moles));
            Assert.AreEqual(15f, moles, 0.001f);
        }

        [Test]
        public void ABiggerCloud_IsDrawnBigger_AndFitsItsTile()
        {
            Assert.Less(MapEditorGases.CloudRadius(1f), MapEditorGases.CloudRadius(100f));
            Assert.LessOrEqual(MapEditorGases.CloudRadius(MapEditorSubstances.MostAmount), 0.5f);
        }

        [Test]
        public void TheSubstancesTab_HoldsLiquidsGasesAndTheStartingAir()
        {
            CollectionAssert.AreEqual(
                new[] { MapEditorSubcategory.Liquids, MapEditorSubcategory.Gases, MapEditorSubcategory.StartingAir },
                MapEditorSubTabs.InMode(MapEditorMode.Substances).Select(row => row.Id).ToArray());
            Assert.AreEqual(MapEditorDeleteScope.GasCloud, MapEditorSubTabs.Get(MapEditorSubcategory.Gases).DeleteScope);
            Assert.AreEqual("Substances → Gases", MapEditorSubTabs.PathOf(MapEditorSubcategory.Gases));
        }

        [Test]
        public void TheStartingAirSubTab_ShowsTheScriptMarkers_AndTheOthersDoNot()
        {
            MapEditorViewModel model = new();
            model.EnsureLayerDefaults();
            model.SetMode(MapEditorMode.Substances);
            model.SetSubcategory(MapEditorSubcategory.StartingAir);
            Assert.IsTrue(model.IsLayerCategoryVisible(TileLayerCategory.Scripts));

            model.SetSubcategory(MapEditorSubcategory.Gases);
            Assert.IsFalse(model.IsLayerCategoryVisible(TileLayerCategory.Scripts));
        }

        [Test]
        public void TheAmountPopover_IsTitledAndClosedByItsSubTab()
        {
            Assert.AreEqual("Gas", MapEditorPopoverTitles.Of(MapEditorSubstanceForm.PopoverKey, MapEditorSubcategory.Gases));
            Assert.AreEqual("Liquid", MapEditorPopoverTitles.Of(MapEditorSubstanceForm.PopoverKey, MapEditorSubcategory.Liquids));
            const MapEditorSubcategory liquids = MapEditorSubcategory.Liquids;
            Assert.IsTrue(MapEditorSubstanceForm.IsStale(MapEditorView.GasMarkerPopover, MapEditorSubcategory.Gases, liquids));
            Assert.IsFalse(MapEditorSubstanceForm.IsStale(MapEditorView.GasMarkerPopover, MapEditorSubcategory.StartingAir, liquids));

            // Going from Liquids to Gases closes the amount popover, which says litres; staying on its sub-tab keeps it.
            string amount = MapEditorSubstanceForm.PopoverKey;
            Assert.IsTrue(MapEditorSubstanceForm.IsStale(amount, MapEditorSubcategory.Gases, builtFor: liquids));
            Assert.IsFalse(MapEditorSubstanceForm.IsStale(amount, MapEditorSubcategory.Gases, builtFor: MapEditorSubcategory.Gases));
        }

        private static float MolesOf(in MapEditorGasCloud cloud, string gasId) =>
            cloud.Gases.Where(portion => portion.GasId == gasId).Sum(portion => portion.Moles);

        private bool Clear(float moles) =>
            Run(new MapEditorCommandDto { Kind = MapEditorCommandKind.ClearGasCloud, Position = Here, Moles = moles });

        private bool Place(string gasId, float moles) =>
            Run(MapEditorGasCatalog.Place(MapEditorGasCatalog.Encode(gasId), Here, moles));

        private bool Run(MapEditorCommandDto dto)
        {
            List<IMapEditorCommand> commands = new();
            return MapEditorCommandFactory.TryCreatePlaceCommands(dto, _service.Context, commands) && _service.ExecuteCompound(commands);
        }

        /// <summary>The real store, over floor everywhere, with three gases.</summary>
        private static IEnumerable<ResetCount> SessionResets() =>
            SessionScope.LastSessionReset.Where(count => count.Name == typeof(MapEditorGasSession).FullName);

        private static MapEditorGasCloudSnapshot Cloud(Vector2Int tile, float moles) =>
            new() { Tile = tile, Reagents = new ushort[] { 0 }, Moles = new[] { moles } };

        private sealed class FakeGases : IMapEditorGases, IDisposable
        {
            public int Disposals { get; private set; }

            public MapEditorGasCloudStore Store { get; } = new();

            public IReadOnlyList<MapEditorGas> Kinds { get; } = new MapEditorGas[]
            {
                new("oxygen", "Oxygen", Color.cyan),
                new("nitrogen", "Nitrogen", Color.grey),
                new("plasma", "Plasma", Color.magenta),
            };

            public bool SimulationPaused { get; set; } = true;

            public float MolesAt(Vector3 point) => Store.MolesAt(MapEditorGasCloudStore.TileOf(point));

            public void StepOnce()
            {
            }

            public bool TryGetCloud(Vector3 point, out string gasId, out float moles)
            {
                gasId = "plasma";
                moles = MolesAt(point);
                return moles > 0f;
            }

            public string DescribeTile(Vector3 point) => string.Empty;

            public float ServerAddToCloud(Vector3 point, string gasId, float moles) =>
                Kinds.Any(gas => gas.Id == gasId) ? Store.Add(MapEditorGasCloudStore.TileOf(point), point.y, gasId, moles) : 0f;

            public void ServerTakeFromCloud(Vector3 point, string gasId, float moles) =>
                Store.Take(MapEditorGasCloudStore.TileOf(point), gasId, moles);

            public bool ServerRemoveCloud(Vector3 point, out MapEditorGasCloud cloud) =>
                Store.Remove(MapEditorGasCloudStore.TileOf(point), out cloud);

            public void ServerPutCloud(in MapEditorGasCloud cloud) => Store.Put(cloud);

            public IReadOnlyList<MapEditorGasCloud> ServerClouds() => Store.All();

            public IReadOnlyList<string> ServerLoadClouds(IReadOnlyList<MapEditorGasCloud> clouds)
            {
                Store.RemoveAll();
                foreach (MapEditorGasCloud cloud in clouds)
                    Store.Put(cloud);

                return Array.Empty<string>();
            }

            public void ServerMapCleared() => Store.RemoveAll();

            public void ServerEditorClosed()
            {
            }

            public void ClientEditorOpened()
            {
            }

            public void Dispose() => Disposals++;
        }
    }
}
