using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Botany;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Liquids;
using SS3D.Systems.Roles;
using SS3D.Systems.Substances;
using SS3D.UI.MachineInterface;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>Botany's machines and job (botany.md §7–§8): the biogenerator's sums, what the two screens say, what is sold and who works there.</summary>
    public sealed class BotanyMachineTests
    {
        [Test]
        public void AGrind_TakesFivePieces_AndGivesTheirNutriment()
        {
            var hopper = new Queue<float>(new[] { 1f, 2f, 3f, 4f, 5f, 6f });
            Assert.That(BiogeneratorRules.Grind(hopper), Is.EqualTo(15f));
            Assert.That(BiogeneratorRules.Grind(hopper), Is.EqualTo(6f));
            Assert.That(BiogeneratorRules.Grind(hopper), Is.Zero);
        }

        [TestCase(10f, 50f, 1f, 0.1f, 10f)]
        [TestCase(10f, 4f, 1f, 0.1f, 4f, Description = "only what fits")]
        [TestCase(10f, 50f, 0.9f, 0.1f, 0f, Description = "it can't pay for the press")]
        [TestCase(10f, 0f, 9f, 0.1f, 0f)]
        public void APour_IsWhatFits_AndIsPaidInFull(float wanted, float room, float biomass, float cost, float poured) =>
            Assert.That(BiogeneratorRules.PourMl(wanted, room, biomass, cost), Is.EqualTo(poured));

        [Test]
        public void ATray_StandsOnTheFloor_WithEveryLensInItsSocket_AndWaterInItsBasin()
        {
            var tray = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Machines/Botany/HydroponicsTray.prefab");
            Transform model = tray.transform.Find("Model");
            // The vertices: the imported mesh's own bounds reach 0.3 m under it.
            float foot = model.GetComponent<MeshFilter>().sharedMesh.vertices.Min(vertex => vertex.y) + model.localPosition.y;
            Assert.That(foot, Is.EqualTo(0f).Within(0.01f), "its foot");

            var data = new SerializedObject(tray.GetComponent<PlantTray>());
            foreach (string lamp in new[] { "_thirstyLight", "_hungryLight", "_unhealthyLight", "_alertLight", "_readyLight" })
            {
                var lens = (Renderer)data.FindProperty(lamp).objectReferenceValue;
                Assert.That(lens != null && lens.gameObject.activeSelf, Is.True, lamp + " shows when it's off");
                Assert.That(lens.sharedMaterial, Is.SameAs(data.FindProperty("_lampOff").objectReferenceValue), lamp);
            }

            Assert.That(data.FindProperty("_lampLit").objectReferenceValue, Is.Not.Null);
            var water = new SerializedObject(tray.GetComponentInChildren<BasinLiquid>());
            Assert.That(water.FindProperty("_container").objectReferenceValue, Is.SameAs(tray.GetComponent<SubstanceContainer>()));
        }

        [Test]
        public void ATraysWeeds_ShowMoreAsTheyGrow([Values("HydroponicsTray", "DirtMound")] string prefab)
        {
            var tray = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Machines/Botany/" + prefab + ".prefab");
            var data = new SerializedObject(tray.GetComponent<PlantTray>());
            Assert.That(data.FindProperty("_weeds").objectReferenceValue, Is.Not.Null);
            SerializedProperty looks = data.FindProperty("_weedLooks");
            int[] sizes = Enumerable.Range(0, looks.arraySize)
                .Select(i => ((Mesh)looks.GetArrayElementAtIndex(i).objectReferenceValue).vertexCount).ToArray();
            Assert.That(sizes, Has.Length.EqualTo(5).And.Ordered.And.Unique);
        }

        [Test]
        public void TheExtractorsMonitor_PlaysItsLoop_OverTheWholeGlass()
        {
            var extractor = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Content/WorldObjects/Furniture/Machines/Botany/SeedExtractor.prefab");
            Transform model = extractor.transform.Find("Model");
            Assert.That(model.GetComponent<MeshRenderer>().sharedMaterials[1].shader.name, Is.EqualTo("SS3D/Station Screen"));
            Mesh mesh = model.GetComponent<MeshFilter>().sharedMesh;
            Vector2[] uv = mesh.uv;
            float[] across = mesh.GetTriangles(1).Select(vertex => uv[vertex].x).ToArray();
            Assert.That(across.Max() - across.Min(), Is.EqualTo(1f).Within(0.01f), "the picture spans the glass");
        }

        [Test]
        public void ASeedStore_PilesTheSameSeeds_AndGivesOutWhatWasPressed()
        {
            SeedGenome shop = PlantCatalog.Instance.NewSeed(1);
            SeedGenome bred = shop;
            bred.Potency += 5;
            var store = new SeedStore();
            Assert.That(store.Add(shop, 3), Is.EqualTo(3));
            Assert.That(store.Add(bred, 1), Is.EqualTo(1));
            Assert.That(store.Add(PlantCatalog.Instance.NewSeed(1), 2), Is.EqualTo(2));
            Assert.That(store.Piles.Select(pile => pile.Count), Is.EqualTo(new[] { 5, 1 }));

            int first = store.Piles[0].Id;
            int second = store.Piles[1].Id;
            Assert.That(store.TryTake(second, out SeedGenome taken), Is.True);
            Assert.That(taken.Potency, Is.EqualTo(bred.Potency));
            Assert.That(store.TryTake(second, out _), Is.False, "that pile is gone, and its number with it");
            store.Add(bred, 1);
            Assert.That(store.Piles[1].Id, Is.Not.EqualTo(second).And.Not.EqualTo(first));
            Assert.That(store.Add(shop, SeedStore.Capacity), Is.EqualTo(SeedStore.Capacity - 6), "only what fits");
            Assert.That(store.Add(shop, 1), Is.Zero);
        }

        [Test]
        public void TheExtractorsPanel_ListsItsPiles_MostPotentFirst()
        {
            SeedGenome weak = PlantCatalog.Instance.NewSeed(1);
            SeedGenome strong = weak;
            strong.Potency += 20;
            SeedExtractorInterfaceViewModel model = SeedExtractorInterfaceSnapshotMapper.ToViewModel(new SeedExtractorInterfaceSnapshot
            {
                Piles = new[] { new SeedPile { Id = 1, Genome = weak, Count = 2 }, new SeedPile { Id = 2, Genome = strong, Count = 1 } },
                Stored = 3,
            });
            Assert.That(model.Rows.Select(row => row.Id), Is.EqualTo(new[] { 2, 1 }));
            Assert.That(model.StatusHeadline, Is.EqualTo("3 packets"));
            Assert.That(SeedExtractorInterfaceSnapshotMapper.ToViewModel(default).StatusHeadline, Is.EqualTo("Empty"));
        }

        [Test]
        public void TheBiogeneratorsPanel_LightsOnlyWhatItCanPayFor()
        {
            var snapshot = new BiogeneratorInterfaceSnapshot
            {
                Products = new[] { new DispenserReagentRow { Name = "Cheap", Ml = 20f }, new DispenserReagentRow { Name = "Dear", Ml = 5f } },
                Biomass = 2f,
                PouredProduct = -1,
                StepsMl = new[] { 5, 10 },
                StepIndex = 1,
                Vessel = new VesselSnapshot { Has = true, CapacityMl = 50f },
            };
            BiogeneratorInterfaceViewModel model = BiogeneratorInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.That(model.CanPour, Is.EqualTo(new[] { true, false }));
            Assert.That(model.StatusHeadline, Is.EqualTo("Ready"));

            snapshot.Vessel = default;
            model = BiogeneratorInterfaceSnapshotMapper.ToViewModel(snapshot);
            Assert.That(model.CanPour, Is.EqualTo(new[] { false, false }));
            Assert.That(model.StatusHeadline, Is.EqualTo("No vessel"));
        }

        [Test]
        public void TheAnalyzer_SaysWhatATrayWants_AndWhatAPlantIs()
        {
            PlantCatalog catalog = PlantCatalog.Instance;
            SeedGenome carrot = catalog.NewSeed(1);
            var snapshot = new PlantAnalyzerInterfaceSnapshot
            {
                Kind = PlantAnalyzerSubjectKind.Tray, Live = true, Genome = carrot, Health = carrot.Endurance, Water = 80f, Nutriment = 10f,
            };
            Assert.That(PlantAnalyzerInterfaceSnapshotMapper.ToViewModel(snapshot).StatusHeadline, Is.EqualTo("Growing"));
            snapshot.Water = 5f;
            Assert.That(PlantAnalyzerInterfaceSnapshotMapper.ToViewModel(snapshot).StatusHeadline, Is.EqualTo("Wants water"));
            snapshot.Water = 80f;
            snapshot.Ready = true;
            Assert.That(PlantAnalyzerInterfaceSnapshotMapper.ToViewModel(snapshot).StatusHeadline, Is.EqualTo("Ready"));
            snapshot.Dead = true;
            Assert.That(PlantAnalyzerInterfaceSnapshotMapper.ToViewModel(snapshot).StatusHeadline, Is.EqualTo("Dead"));

            PlantAnalyzerInterfaceViewModel empty = PlantAnalyzerInterfaceSnapshotMapper.ToViewModel(new PlantAnalyzerInterfaceSnapshot
            {
                Kind = PlantAnalyzerSubjectKind.Tray, Live = true, Water = 80f, Nutriment = 10f,
            });
            Assert.That(empty.StatusHeadline, Is.EqualTo("Empty"));
            Assert.That(empty.HasPlant, Is.False);

            PlantAnalyzerInterfaceViewModel seeds = PlantAnalyzerInterfaceSnapshotMapper.ToViewModel(new PlantAnalyzerInterfaceSnapshot
            {
                Kind = PlantAnalyzerSubjectKind.Seeds, Live = true, Genome = carrot,
            });
            Assert.That(seeds.Subtitle, Is.EqualTo(PlantTray.NameOf(1) + " seeds"));
            Assert.That(seeds.IsTray, Is.False);
        }

        /// <summary>A vendor shows a lost item as "Unknown", with nothing logged.</summary>
        [Test]
        public void TheSeedVendor_SellsAWayToGrowEverythingItCan_ForService()
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Content/WorldObjects/Furniture/Machines/Vendors/VendorMegaSeed.prefab");
            using SerializedObject vendor = new(prefab.GetComponent<VendingMachineController>());
            Assert.AreEqual((int)Department.Service, vendor.FindProperty("_department").intValue);
            SerializedProperty stock = vendor.FindProperty("_productsToDispense");
            string[] sold = Enumerable.Range(0, stock.arraySize)
                .Select(i => stock.GetArrayElementAtIndex(i).FindPropertyRelative("Product").objectReferenceValue)
                .Select(item => item != null ? item.name : "Unknown").ToArray();
            Assert.That(sold, Has.No.Member("Unknown").And.Unique);
            Assert.That(sold, Is.SupersetOf(new[]
            {
                "SeedsWheat", "SeedsPotato", "SeedsCarrot", "SeedsCannabis", "BottleEZNutriment", "BottleWeedKiller", "BottlePestKiller",
                "Cultivator", "Spade", "Secateurs", "PlantAnalyzer", "GeneShears",
            }));
        }

        [Test]
        public void ThreeBotanists_WorkForService()
        {
            RolesAvailable offered = AssetDatabase.LoadAssetAtPath<RolesAvailable>("Assets/Content/Data/Roles/StartingRoles.asset");
            RolesData offer = offered.Roles.Single(role => role.Data.Name == "Botanist");
            Assert.AreEqual(3, offer.AvailableRoles);
            Assert.AreEqual(Department.Service, offer.Data.PayDepartment);
            Assert.AreEqual(Department.Service, IdAccessSubSystem.DepartmentForRole("Botanist"));
            Assert.AreEqual((ulong)(AccessLevel.Service | AccessLevel.Maintenance | AccessLevel.Crew), offer.Data.StartingAccess.Value);
        }
    }
}
