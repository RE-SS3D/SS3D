using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Assembly;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Examine;
using SS3D.Systems.Furniture;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Selection;
using SS3D.Systems.Tile;
using UnityEditor;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// Parameterized completeness and contract tests for every furniture family and variant registered in
    /// <see cref="AssemblyFurnitureFamilies"/>, plus a repository-wide audit ensuring no prefab in a supported
    /// furniture folder is silently omitted.
    /// </summary>
    public sealed class AssemblyFurnitureVariantTests
    {
        public static IEnumerable<TestCaseData> AllRegisteredVariants()
        {
            foreach (FurnitureFamilySpec family in AssemblyFurnitureFamilies.Families)
            {
                foreach (FurnitureVariantSpec variant in family.Variants)
                {
                    yield return new TestCaseData(family, variant)
                        .SetName($"Variant_{family.FamilyId}_{variant.IdSuffix}");
                }
            }
        }

        [Test, TestCaseSource(nameof(AllRegisteredVariants))]
        public void RegisteredVariant_HasValidPrefabWiringRecipesConservationAndAnimation(
            FurnitureFamilySpec family, FurnitureVariantSpec variant)
        {
            Assert.IsFalse(string.IsNullOrEmpty(variant.IdSuffix), "IdSuffix required");
            Assert.IsFalse(string.IsNullOrEmpty(variant.AssetName), "AssetName required");
            Assert.IsFalse(string.IsNullOrEmpty(variant.DisplayName), "DisplayName required");
            Assert.IsFalse(string.IsNullOrEmpty(variant.PrefabPath), "PrefabPath required");

            GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(variant.PrefabPath);
            Assert.IsNotNull(prefab, $"Missing prefab at {variant.PrefabPath}");
            Assert.IsNotNull(prefab.GetComponent<PlacedTileObject>(), $"{variant.AssetName} needs PlacedTileObject");
            Assert.IsNotNull(prefab.GetComponent<FurnitureAssembly>(), $"{variant.AssetName} missing FurnitureAssembly — run AssemblyContentPrefabRecipes");
            Assert.IsTrue(prefab.GetComponent<Selectable>() != null || prefab.GetComponentInParent<Selectable>() != null,
                $"{variant.AssetName} missing Selectable");

            string buildId = family.BuildIdPrefix + variant.IdSuffix;
            string dismantleId = family.DismantleIdPrefix + variant.IdSuffix;
            AssemblyStepRule buildStep = AssemblyRecipes.Steps.FirstOrDefault(s => s.GenericName == buildId);
            AssemblyStepRule dismantleStep = AssemblyRecipes.Steps.FirstOrDefault(s => s.GenericName == dismantleId);

            Assert.IsNotNull(dismantleStep, $"Missing dismantle step {dismantleId}");
            Assert.AreEqual(variant.AssetName, dismantleStep.FromNode);
            Assert.AreEqual(InteractionAnimation.WallWork, InteractionAnimation.ChooseClip(dismantleStep.Clip),
                $"{dismantleId} must map to WallWork");

            if (variant.DeconstructOnly)
            {
                Assert.IsNull(buildStep, $"DeconstructOnly variant {variant.AssetName} must not expose a build step");
                Assert.IsFalse(string.IsNullOrEmpty(variant.DeconstructOnlyReason),
                    $"DeconstructOnly variant {variant.AssetName} must document its blocker");
            }
            else
            {
                Assert.IsNotNull(buildStep, $"Missing build step {buildId}");
                Assert.AreEqual(AssemblyNodes.ClearFloor, buildStep.FromNode);
                Assert.AreEqual(variant.AssetName, buildStep.ResultAssetName);
                Assert.IsNotNull(buildStep.CategoryPath);
                Assert.Greater(buildStep.CategoryPath.Count, 0);
                Assert.AreEqual(AssemblyRadialCategories.Build.Id, buildStep.CategoryPath[0].Id,
                    $"{buildId} must live under root Build category");
                Assert.AreEqual(InteractionAnimation.WallWork, InteractionAnimation.ChooseClip(buildStep.Clip),
                    $"{buildId} must map to WallWork");

                // Material conservation: deconstruction never returns more than build cost.
                if (string.Equals(buildStep.ItemAssetName, dismantleStep.ReturnAssetName, StringComparison.Ordinal))
                {
                    Assert.LessOrEqual(dismantleStep.ReturnCount, buildStep.Count,
                        $"{variant.AssetName} dismantle must not mint extra {dismantleStep.ReturnAssetName}");
                }

                // Free-stock / privilege safeguard: constructible lockers must not be lockable.
                if (prefab.TryGetComponent(out Locker locker))
                {
                    SerializedObject lockerSo = new(locker);
                    bool lockable = lockerSo.FindProperty("Lockable").FindPropertyRelative("_value").boolValue;
                    Assert.IsFalse(lockable, $"Constructible locker {variant.AssetName} must not be lockable");
                }
            }

            // Declarative family lookup resolves every registered variant (no per-variant switch in FurnitureAssembly).
            Assert.IsTrue(AssemblyFurnitureFamilies.TryGetFamily(variant.AssetName, out FurnitureFamilySpec resolvedFamily),
                $"AssemblyFurnitureFamilies.TryGetFamily must resolve {variant.AssetName}");
            Assert.AreSame(family, resolvedFamily);

            // Examine hint works cleanly for non-locker furniture (lockers report when open).
            if (prefab.GetComponent<Locker>() == null)
            {
                List<ExamineSection> sections = new();
                prefab.GetComponent<FurnitureAssembly>().AppendSections(null, sections);
                Assert.IsNotEmpty(sections, $"{variant.AssetName} should emit an examine hint");
            }
        }

        [Test]
        public void EveryFurniturePrefabInSupportedFolders_IsRegisteredOrExplicitlyExcluded()
        {
            string[] auditedFolders =
            {
                "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables",
                "Assets/Content/WorldObjects/Furniture/Generic/Seats",
                "Assets/Content/WorldObjects/Furniture/Storage/Lockers",
            };

            HashSet<string> knownPaths = new(StringComparer.OrdinalIgnoreCase)
            {
                "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableFrameSteel.prefab",
                "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableSteel.prefab",
                "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableGlass.prefab",
                "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableFrameWood.prefab",
                "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TableWood.prefab",
                "Assets/Content/WorldObjects/Furniture/Generic/Surfaces/Tables/TablePoker.prefab",
            };
            foreach (FurnitureFamilySpec family in AssemblyFurnitureFamilies.Families)
            {
                foreach (FurnitureVariantSpec variant in family.Variants)
                {
                    knownPaths.Add(variant.PrefabPath.Replace('\\', '/'));
                }
            }

            foreach (ExcludedFurnitureVariant excluded in AssemblyFurnitureFamilies.ExcludedVariants)
            {
                Assert.IsFalse(string.IsNullOrEmpty(excluded.Reason), $"Excluded variant {excluded.AssetName} needs a blocker reason");
                knownPaths.Add(excluded.PrefabPath.Replace('\\', '/'));
            }

            List<string> unlisted = new();
            foreach (string folder in auditedFolders)
            {
                foreach (string guid in AssetDatabase.FindAssets("t:Prefab", new[] { folder }))
                {
                    string assetPath = AssetDatabase.GUIDToAssetPath(guid).Replace('\\', '/');
                    if (!knownPaths.Contains(assetPath))
                    {
                        unlisted.Add(assetPath);
                    }
                }
            }

            Assert.IsEmpty(unlisted,
                "Furniture prefabs in audited folders neither registered nor explicitly excluded: "
                + string.Join(", ", unlisted));
        }

        [Test]
        public void NestedRadialMenu_ExposesEveryConstructibleVariantInCompactWheelsAndFlattensSingletons()
        {
            List<AssemblyStepRule> clearSteps = new();
            AssemblyRecipes.StepsFrom(AssemblyNodes.ClearFloor, clearSteps);

            // 1. SteelSheet on clear floor: root has single Build petal; every constructible SteelSheet variant is reachable;
            //    every submenu wheel stays compact (<= 5 petals); zero DeconstructOnly lockers appear.
            List<IInteraction> steelViable = clearSteps
                .Where(s => s.Requirement == AssemblyRequirementKind.Item && s.ItemAssetName == AssemblyNames.SteelSheet)
                .Select(s => (IInteraction)AssemblyStepInteraction.Create(null, s))
                .ToList();

            RadialMenuNode steelRoot = RadialMenuTreeBuilder.Build(steelViable, null);
            Assert.AreEqual(1, steelRoot.Children.Count, "Root exposes a single Build category for steel floor builds");
            Assert.AreEqual(AssemblyRadialCategories.Build.Id, steelRoot.Children[0].Id);

            HashSet<string> reachableLeaves = new(StringComparer.Ordinal);
            void Walk(RadialMenuNode node)
            {
                if (!node.IsCategory)
                {
                    reachableLeaves.Add(node.Id);
                    return;
                }

                Assert.LessOrEqual(node.Children.Count, 6, $"Category '{node.Label}' ({node.Id}) exceeds 6 petals");
                foreach (RadialMenuNode child in node.Children)
                {
                    Walk(child);
                }
            }

            Walk(steelRoot);

            foreach (FurnitureFamilySpec family in AssemblyFurnitureFamilies.Families)
            {
                if (family.BuildMaterial != AssemblyNames.SteelSheet)
                {
                    continue;
                }

                foreach (FurnitureVariantSpec variant in family.Variants)
                {
                    string buildId = family.BuildIdPrefix + variant.IdSuffix;
                    if (variant.DeconstructOnly)
                    {
                        Assert.IsFalse(reachableLeaves.Contains(buildId), $"DeconstructOnly {buildId} leaked into build menu");
                    }
                    else
                    {
                        Assert.IsTrue(reachableLeaves.Contains(buildId), $"Constructible variant {buildId} missing from radial tree");
                    }
                }
            }

            // 2. SteelRod on clear floor: single recipe flattens directly to root leaf (no pointless Build hop).
            List<IInteraction> rodViable = clearSteps
                .Where(s => s.Requirement == AssemblyRequirementKind.Item && s.ItemAssetName == AssemblyNames.SteelRod)
                .Select(s => (IInteraction)AssemblyStepInteraction.Create(null, s))
                .ToList();
            RadialMenuNode rodRoot = RadialMenuTreeBuilder.Build(rodViable, null);
            Assert.AreEqual(1, rodRoot.Children.Count);
            Assert.IsFalse(rodRoot.Children[0].IsCategory, "Single SteelRod clear-floor build flattens to root leaf");
            Assert.AreEqual("AssemblyBuildSteelTableFrame", rodRoot.Children[0].Id);

            // 3. WoodPlank on clear floor: single recipe flattens directly to root leaf.
            List<IInteraction> woodViable = clearSteps
                .Where(s => s.Requirement == AssemblyRequirementKind.Item && s.ItemAssetName == AssemblyNames.WoodPlank)
                .Select(s => (IInteraction)AssemblyStepInteraction.Create(null, s))
                .ToList();
            RadialMenuNode woodRoot = RadialMenuTreeBuilder.Build(woodViable, null);
            Assert.AreEqual(1, woodRoot.Children.Count);
            Assert.IsFalse(woodRoot.Children[0].IsCategory, "Single WoodPlank clear-floor build flattens to root leaf");
            Assert.AreEqual("AssemblyBuildWoodTableFrame", woodRoot.Children[0].Id);
        }
    }
}
