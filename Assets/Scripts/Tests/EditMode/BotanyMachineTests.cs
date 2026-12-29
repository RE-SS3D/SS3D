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
