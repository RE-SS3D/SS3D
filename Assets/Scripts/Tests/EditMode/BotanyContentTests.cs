using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Botany;
using SS3D.Systems.Substances;
using UnityEditor;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The shipped crops (botany.md §4): each can be planted, grows through its looks, and bears an item that holds what its genes put in.</summary>
    public sealed class BotanyContentTests
    {
        private const string RegistryPath = "Assets/Content/Systems/Substances/CoreReagentRegistry.asset";

        private ReagentRegistry _registry;
        private PlantCatalog _catalog;

        [SetUp]
        public void SetUp()
        {
            _registry = AssetDatabase.LoadAssetAtPath<ReagentRegistry>(RegistryPath);
            _registry.Initialize();
            _catalog = Resources.Load<PlantCatalog>(nameof(PlantCatalog));
        }

        [Test]
        public void EveryCrop_IsInTheCatalogOnce()
        {
            List<PlantSpecies> all = AssetDatabase.FindAssets("t:PlantSpecies")
                .Select(guid => AssetDatabase.LoadAssetAtPath<PlantSpecies>(AssetDatabase.GUIDToAssetPath(guid)))
                .ToList();
            Assert.That(_catalog.Species, Is.EquivalentTo(all));
            Assert.That(_catalog.Species, Is.Unique);
            Assert.That(_catalog.WildSpecies, Is.Not.Empty, "nothing comes up from weeds");
        }

        [Test]
        public void EveryCrop_HasItsLooks()
        {
            foreach (PlantSpecies crop in _catalog.Species)
            {
                Assert.That(crop.DisplayName, Is.Not.Empty, crop.name);
                Assert.That(crop.Stages.Count, Is.EqualTo(4), crop.name);
                foreach (PlantSpecies.Look look in crop.Stages.Append(crop.Ripe).Append(crop.Dead))
                {
                    Assert.That(look.Mesh != null, crop.name);
                    Assert.That(look.Materials, Has.Length.EqualTo(look.Mesh.subMeshCount).And.No.Null, crop.name);
                }
            }
        }

        [Test]
        public void EveryCrop_BearsProduceOfItsOwn_AndHasSeeds()
        {
            foreach (PlantSpecies crop in _catalog.Species)
            {
                Assert.That(Load(crop.Produce.Id).GetComponent<Produce>().Species, Is.SameAs(crop), crop.name);
                Assert.That(Load(crop.Seeds.Id).GetComponent<SeedPacket>().Species, Is.SameAs(crop), crop.name);
            }

            Assert.That(Load(_catalog.Graft.Id).GetComponent<PlantGraft>() != null);
        }

        [Test]
        public void EveryCropsReagents_Exist_AndItsProduceHoldsThemAll()
        {
            foreach (PlantSpecies crop in _catalog.Species)
            {
                foreach (PlantSpecies.AuthoredReagent authored in crop.AuthoredReagents)
                {
                    Assert.That(_registry.TryGetIndex(authored.ReagentId, out ushort _), Is.True, $"{crop.name}: {authored.ReagentId}");
                }

                // Rates past a whole are shared out (GenomeRules.ReagentMl), so the most it is asked to hold is this.
                float most = GenomeRules.CapacityMl(new SeedGenome { Traits = PlantTrait.DensifiedChemicals });
                var vessel = new SerializedObject(Load(crop.Produce.Id).GetComponent<SubstanceContainer>());
                Assert.That(vessel.FindProperty("_defaultVolumeMl").floatValue, Is.GreaterThanOrEqualTo(most), crop.name);
            }
        }

        [Test]
        public void EverythingThatWorksInATray_IsAReagent()
        {
            foreach (string id in TrayChemistry.AuthoredIds)
            {
                Assert.That(_registry.TryGetIndex(id, out ushort _), Is.True, id);
            }

            var chemistry = new TrayChemistry(_registry);
            Assert.That(new[] { chemistry.Water, chemistry.Starter, chemistry.Nutriment }, Has.No.Member(ReagentRegistry.None));
        }

        private static GameObject Load(string id)
        {
            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(id));
            Assert.That(prefab != null, id);
            return prefab;
        }
    }
}
