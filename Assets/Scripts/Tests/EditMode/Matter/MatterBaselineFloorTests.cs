using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Liquids;
using SS3D.Systems.Substances;
using SS3D.Systems.Substances.Editor;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode.Matter
{
    /// <summary>
    /// The matter model's floor liquid baselines (2026-12_matter-model.md, phase 0): the catalog's owner-tuned numbers, how
    /// each liquid dries, how long the real liquids take to, and a sealed floor that keeps every litre of every kind. Phase 4
    /// rebuilds the floor's step on the atmos index and must land on the same numbers.
    /// </summary>
    public sealed class MatterBaselineFloorTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        // Every reagent liquid at room temperature can lie on a floor: how it dries, and its DrySeconds (#1786, owner-tuned).
        // Untuned ones dry up in the default 120 s.
        private static readonly (string Id, FloorLiquidDrying Drying, float Seconds)[] Drying =
        {
            ("water", FloorLiquidDrying.DriesUp, 120f),
            ("blood", FloorLiquidDrying.Stains, 300f),
            ("vomit", FloorLiquidDrying.Stains, 300f),
            ("urine", FloorLiquidDrying.Stains, 180f),
            ("feces", FloorLiquidDrying.Stains, 400f),
            ("space_cola", FloorLiquidDrying.Stains, 240f),
            ("oil", FloorLiquidDrying.Stays, 300f),
            ("lube", FloorLiquidDrying.DriesUp, 120f),
            ("welding_fuel", FloorLiquidDrying.Stays, 300f),
            ("plasma", FloorLiquidDrying.DriesUp, 120f),
            ("precursor_a", FloorLiquidDrying.DriesUp, 120f),
            ("precursor_b", FloorLiquidDrying.DriesUp, 120f),
            ("product_c", FloorLiquidDrying.DriesUp, 120f),
            ("heat_precursor", FloorLiquidDrying.DriesUp, 120f),
            ("heat_product", FloorLiquidDrying.DriesUp, 120f),
            ("volatile_x", FloorLiquidDrying.DriesUp, 120f),
            ("volatile_y", FloorLiquidDrying.DriesUp, 120f),
            ("toxin", FloorLiquidDrying.DriesUp, 120f),
            ("antitoxin", FloorLiquidDrying.DriesUp, 120f),
            ("space_cleaner", FloorLiquidDrying.DriesUp, 120f),
        };

        private ReagentRegistry _registry;
        private FloorLiquidCatalog _catalog;
        private FloorLiquidKinds _kinds;
        private FakeFloorTerrain _terrain;
        private FloorLiquidTiles _tiles;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _catalog = Resources.Load<FloorLiquidCatalog>(nameof(FloorLiquidCatalog));
            Assert.That(_registry, Is.Not.Null);
            Assert.That(_catalog, Is.Not.Null);
            _kinds = new FloorLiquidKinds(_registry.Definitions);
            _terrain = new FakeFloorTerrain();
            _tiles = new FloorLiquidTiles(_terrain, new FakeFloorLiquidGrid(_terrain), _kinds.Traits, _catalog.FilmLitres, _catalog.Flow, _catalog.WindFrom, _catalog.WindPull);
        }

        [TearDown]
        public void TearDown() => _tiles.Dispose();

        [Test]
        public void TheCatalog_KeepsItsTunedNumbers()
        {
            Assert.That(_catalog.FilmLitres, Is.EqualTo(1.2f));
            Assert.That(_catalog.Flow, Is.EqualTo(0.12f));
            Assert.That(_catalog.WindFrom, Is.EqualTo(0.4f));
            Assert.That(_catalog.WindPull, Is.EqualTo(0.5f));
        }

        [Test]
        public void EveryFloorLiquid_DriesAsItDoesToday()
        {
            var listed = new HashSet<string>();
            foreach ((string id, FloorLiquidDrying drying, float seconds) in Drying)
            {
                listed.Add(id);
                Assert.That(_kinds.TryGetKind(id, out byte kind), Is.True, id);
                FloorLiquidTraits traits = _kinds.TraitsOf(kind);
                Assert.That(traits.Drying, Is.EqualTo(drying), id);
                Assert.That(traits.DrySeconds, Is.EqualTo(seconds), id);
            }

            // The bar's drinks, the Chemist's chemicals and botany's are untuned, all alike: they dry up as water does.
            foreach (ReagentDefinition reagent in _registry.Definitions)
            {
                bool chemical = MedicineSeeds.Chemicals.Concat(BotanySeeds.Chemicals).Any(c => c.Id == reagent.Id) && _kinds.TryGetKind(reagent.Id, out _);
                if ((reagent.Category == ReagentCategory.Drink || chemical) && !listed.Contains(reagent.Id))
                {
                    Assert.That(reagent.Floor.Drying, Is.EqualTo(FloorLiquidDrying.DriesUp), reagent.Id);
                    Assert.That(reagent.Floor.DrySeconds, Is.EqualTo(120f), reagent.Id);
                    listed.Add(reagent.Id);
                }
            }

            Assert.That(_kinds.Ids, Is.EquivalentTo(listed), "a floor liquid was added or removed: pin it here");
        }

        // /tg/'s lube wets a floor for 15 s, which wet_floor.dm runs down in 22.5 s at 20 °C. A film slips until it is three quarters dry.
        [Test]
        public void AFilmOfLube_IsSlickForAboutAsLongAsInTg()
        {
            Assert.That(_kinds.TryGetKind("lube", out byte lube), Is.True);
            var marks = new FloorMarks(_kinds.Traits);
            marks.Add(FloorMark.At(Vector3.zero, 0f, FloorMarkShape.Film, 1.1f, 0.45f, new FloorLiquidMix(lube, 1f)), 0f);

            Assert.That(marks.TryGetFilm(new TileCoord(0, 0, 0), 22.5f, out _, out float dryness), Is.True);
            Assert.That(dryness, Is.EqualTo(0.75f).Within(0.05f));
            marks.Recheck(31f, _ => true);
            Assert.That(marks.Count, Is.EqualTo(0), "Nothing is left of it");
        }

        // Water dries off its surface, so a litre (under its film) outlasts its DrySeconds; what stains dries in exactly its own.
        [TestCase("water", 147f)]
        [TestCase("blood", 300f)]
        [TestCase("urine", 180f)]
        [TestCase("space_cola", 240f)]
        public void ALitreOnOneTile_DriesInTheSecondsItDoesToday(string id, float seconds)
        {
            Assert.That(_kinds.TryGetKind(id, out byte kind), Is.True, id);
            bool driesUp = _kinds.TraitsOf(kind).Drying == FloorLiquidDrying.DriesUp;
            _terrain.Floor(0, 0, 0, 0);
            _terrain.WallRing(-1, -1, 1, 1);
            var tile = new TileCoord(0, 0, 0);
            Assert.That(_tiles.Pour(tile, Vector2.zero, 0f, new FloorLiquidMix(kind, 1f)), Is.True);

            float passed = 0f;
            while (passed < 2000f && (driesUp ? _tiles.Count > 0 : _tiles.DrynessAt(tile) < 0.999f))
            {
                _tiles.Age(1f);
                passed++;
            }

            MatterPin.Within($"dry.{id}", passed, seconds, 1f);
        }

        [Test]
        public void ASealedFloor_KeepsEveryLitreOfEveryKind()
        {
            _terrain.Floor(0, 0, 9, 9);
            _terrain.WallRing(-1, -1, 10, 10);
            var poured = new Dictionary<byte, float>();
            PourKind("water", 0, 0, 20f, poured);
            PourKind("blood", 9, 9, 12f, poured);
            PourKind("oil", 0, 9, 8f, poured);
            PourKind("welding_fuel", 9, 0, 6f, poured);
            PourKind("water", 5, 5, 10f, poured);

            for (int step = 0; step < 1500; step++)
            {
                _tiles.Step();
            }

            float total = 0f;
            foreach (KeyValuePair<byte, float> kind in poured)
            {
                float left = 0f;
                for (int y = 0; y <= 9; y++)
                {
                    for (int x = 0; x <= 9; x++)
                    {
                        left += _tiles.MixAt(new TileCoord(0, x, y)).LitresOf(kind.Key);
                    }
                }

                // Today each kind drifts by up to 0.21 % as tiles mix, while the total holds: phase 4 must do no worse.
                TestContext.WriteLine($"[matter-pin] floor.{_kinds.Reagent(kind.Key).Id}={left:R} of {kind.Value}");
                Assert.That(left, Is.EqualTo(kind.Value).Within(0.25f).Percent, _kinds.Reagent(kind.Key).Id);
                total += kind.Value;
            }

            TestContext.WriteLine($"[matter-pin] floor.total={_tiles.TotalLitres:R} of {total}");
            Assert.That(_tiles.TotalLitres, Is.EqualTo(total).Within(0.01f).Percent);
        }

        private void PourKind(string id, int x, int y, float litres, Dictionary<byte, float> poured)
        {
            Assert.That(_kinds.TryGetKind(id, out byte kind), Is.True, id);
            Assert.That(_tiles.Pour(new TileCoord(0, x, y), Vector2.zero, 0f, new FloorLiquidMix(kind, litres)), Is.True, id);
            poured[kind] = (poured.TryGetValue(kind, out float before) ? before : 0f) + litres;
        }
    }
}
