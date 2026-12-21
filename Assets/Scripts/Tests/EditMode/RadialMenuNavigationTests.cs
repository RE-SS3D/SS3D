using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Interactions;
using SS3D.Systems.Interactions.UI;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using UnityEngine;
using UnityEngine.UIElements;

namespace EditorTests
{
    /// <summary>
    /// EditMode tests for generic nested radial interaction menus: tree building, empty-category pruning,
    /// single-item flattening, deterministic ordering, submenu navigation, hub back navigation, unrelated
    /// interaction preservation, tier routing (Instant/Targeted/Combine), and stale-context safety.
    /// </summary>
    public sealed class RadialMenuNavigationTests
    {
        private sealed class FakeInteraction : IInteraction, IRadialCategoryProvider, IInteractionTierProvider
        {
            private readonly string _genericName;
            private readonly string _displayName;
            private readonly IReadOnlyList<RadialCategorySegment> _path;
            private readonly InteractionTier _tier;
            private readonly bool _usesPreviewIcon;

            public int StartCount { get; private set; }

            public FakeInteraction(
                string genericName,
                string displayName,
                IReadOnlyList<RadialCategorySegment> path = null,
                InteractionTier tier = InteractionTier.Instant,
                bool usesPreviewIcon = false)
            {
                _genericName = genericName;
                _displayName = displayName;
                _path = path;
                _tier = tier;
                _usesPreviewIcon = usesPreviewIcon;
            }

            public bool UsesPreviewIcon => _usesPreviewIcon;

            public InteractionId Id => InteractionId.Of(GetType(), _genericName);

            public string GetName(InteractionEvent interactionEvent) => _displayName;

            public Sprite GetIcon(InteractionEvent interactionEvent) => null;

            public bool CanInteract(InteractionEvent interactionEvent) => true;

            public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
            {
                StartCount++;
                return false;
            }

            public IReadOnlyList<RadialCategorySegment> GetRadialCategoryPath(InteractionEvent interactionEvent) => _path;

            public InteractionTier GetTier(InteractionEvent interactionEvent) => _tier;
        }

        private static readonly RadialCategorySegment Build = new("build", "Build", "Construct", 0);
        private static readonly RadialCategorySegment Structures = new("build.structures", "Structures", "Reinforce", 10);
        private static readonly RadialCategorySegment Furniture = new("build.furniture", "Furniture", "Sit", 20);
        private static readonly RadialCategorySegment Chairs = new("build.furniture.chairs", "Office chairs", "Sit", 30);
        private static readonly RadialCategorySegment Machines = new("build.machines", "Machines", "Configure", 30);
        private static readonly RadialCategorySegment Materials = new("build.materials", "Materials", "Crafting", 40);

        [Test]
        public void TreeBuilder_GroupsUnderRootBuild_AndPreservesUnrelatedInteractions()
        {
            FakeInteraction girder = new("ConstructionPlaceGirder", "Steel girder", new[] { Build, Structures }, usesPreviewIcon: true);
            FakeInteraction frame = new("ConstructionBuildMachineFrame", "Machine frame", new[] { Build, Machines }, usesPreviewIcon: true);
            FakeInteraction table = new("AssemblyBuildSteelTableFrame", "Steel table frame", new[] { Build, Furniture }, usesPreviewIcon: true);
            FakeInteraction locker = new("AssemblyBuildLocker", "Locker", new[] { Build, Furniture }, usesPreviewIcon: true);
            FakeInteraction chairBlack = new("AssemblyBuildOfficeChair", "Office chair", new[] { Build, Furniture, Chairs }, usesPreviewIcon: true);
            FakeInteraction chairBlue = new("AssemblyBuildOfficeChairBlue", "Blue office chair", new[] { Build, Furniture, Chairs }, usesPreviewIcon: true);
            FakeInteraction drop = new("Drop", "Drop");

            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { girder, frame, table, locker, chairBlack, chairBlue, drop },
                null,
                resolveCategoryIcon: _ => null);

            // Root has only Build + Drop (unrelated interaction preserved untouched).
            Assert.AreEqual(2, root.Children.Count);
            Assert.IsTrue(root.Children[0].IsCategory);
            Assert.AreEqual("build", root.Children[0].Id);
            Assert.AreEqual("Build", root.Children[0].Label);
            Assert.IsFalse(root.Children[1].IsCategory);
            Assert.AreSame(drop, root.Children[1].Interaction);

            // Inside Build: Structures (Order 10 -> flattened to girder), Furniture (Order 20), Machines (Order 30 -> flattened to frame).
            IReadOnlyList<RadialMenuNode> buildChildren = root.Children[0].Children;
            Assert.AreEqual(3, buildChildren.Count);
            Assert.AreSame(girder, buildChildren[0].Interaction);
            Assert.IsTrue(buildChildren[0].IsPreviewIcon);
            Assert.IsTrue(buildChildren[1].IsCategory);
            Assert.AreEqual("build.furniture", buildChildren[1].Id);
            Assert.AreSame(frame, buildChildren[2].Interaction);

            // Inside Furniture: Steel table frame, Locker, and Office chairs subcategory.
            IReadOnlyList<RadialMenuNode> furnitureChildren = buildChildren[1].Children;
            Assert.AreEqual(3, furnitureChildren.Count);
            Assert.AreSame(table, furnitureChildren[0].Interaction);
            Assert.AreSame(locker, furnitureChildren[1].Interaction);
            Assert.IsTrue(furnitureChildren[2].IsCategory);
            Assert.AreEqual("build.furniture.chairs", furnitureChildren[2].Id);

            // Inside Office chairs: both chair variants.
            IReadOnlyList<RadialMenuNode> chairChildren = furnitureChildren[2].Children;
            Assert.AreEqual(2, chairChildren.Count);
            Assert.AreSame(chairBlack, chairChildren[0].Interaction);
            Assert.AreSame(chairBlue, chairChildren[1].Interaction);
        }

        [Test]
        public void TreeBuilder_FlattensSingleViableInteractionAllTheWayToRoot()
        {
            FakeInteraction installGlass = new("AssemblyTableAddGlassTop", "Install glass top", new[] { Build, Furniture });
            FakeInteraction drop = new("Drop", "Drop");

            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { installGlass, drop },
                null,
                resolveCategoryIcon: _ => null);

            Assert.AreEqual(2, root.Children.Count);
            Assert.IsFalse(root.Children[0].IsCategory, "A category with only one viable interaction flattens to that interaction");
            Assert.AreSame(installGlass, root.Children[0].Interaction);
            Assert.AreSame(drop, root.Children[1].Interaction);
        }

        [Test]
        public void TreeBuilder_CollapsesSingleSubcategoryHop_WhileKeepingOuterBuildCategory()
        {
            FakeInteraction rods = new("AssemblyCraftSteelRods", "Steel rods", new[] { Build, Materials }, usesPreviewIcon: true);
            FakeInteraction tiles = new("AssemblyCraftFloorTiles", "Floor tiles", new[] { Build, Materials }, usesPreviewIcon: true);
            FakeInteraction drop = new("Drop", "Drop");

            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { rods, tiles, drop },
                null,
                resolveCategoryIcon: _ => null);

            Assert.AreEqual(2, root.Children.Count);
            Assert.IsTrue(root.Children[0].IsCategory);
            Assert.AreEqual("build", root.Children[0].Id, "Outer Build petal stays at root");
            Assert.AreEqual(2, root.Children[0].Children.Count, "Single Materials child hoists its leaves into Build");
            Assert.AreSame(rods, root.Children[0].Children[0].Interaction);
            Assert.AreSame(tiles, root.Children[0].Children[1].Interaction);
        }

        [Test]
        public void TreeBuilder_NeverEmitsEmptyCategories_AndIgnoresInvalidSegments()
        {
            FakeInteraction valid = new("ValidVerb", "Valid", new[] { default(RadialCategorySegment), Build });
            FakeInteraction plain = new("PlainVerb", "Plain");

            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { null, valid, plain },
                null,
                resolveCategoryIcon: _ => null);

            Assert.AreEqual(2, root.Children.Count);
            Assert.IsFalse(root.Children.Any(c => c.IsCategory && c.Children.Count == 0));
            Assert.AreSame(valid, root.Children[0].Interaction);
            Assert.AreSame(plain, root.Children[1].Interaction);
        }

        [Test]
        public void TreeBuilder_OrdersCategoriesDeterministicallyByExplicitOrder()
        {
            FakeInteraction m1 = new("M1", "Machine 1", new[] { Build, Machines });
            FakeInteraction m2 = new("M2", "Machine 2", new[] { Build, Machines });
            FakeInteraction f1 = new("F1", "Furniture 1", new[] { Build, Furniture });
            FakeInteraction f2 = new("F2", "Furniture 2", new[] { Build, Furniture });

            // Even if Machines appears first in the input list, Furniture (Order 20) sorts before Machines (Order 30).
            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { m1, m2, f1, f2 },
                null,
                resolveCategoryIcon: _ => null);

            Assert.AreEqual(1, root.Children.Count);
            IReadOnlyList<RadialMenuNode> categories = root.Children[0].Children;
            Assert.AreEqual(2, categories.Count);
            Assert.AreEqual("build.furniture", categories[0].Id);
            Assert.AreEqual("build.machines", categories[1].Id);
        }

        [Test]
        public void Navigator_OpensNestedCategories_GoesBack_AndOnlySelectsLeavesWithoutExecutingCategories()
        {
            FakeInteraction chair1 = new("Chair1", "Office chair", new[] { Build, Furniture, Chairs });
            FakeInteraction chair2 = new("Chair2", "Blue office chair", new[] { Build, Furniture, Chairs });
            FakeInteraction table = new("Table", "Steel table frame", new[] { Build, Furniture });
            FakeInteraction drop = new("Drop", "Drop");

            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { table, chair1, chair2, drop },
                null,
                resolveCategoryIcon: _ => null);

            RadialMenuNavigator nav = new();
            nav.Reset(root);
            Assert.IsTrue(nav.IsAtRoot);
            Assert.AreEqual(0, nav.Depth);
            Assert.AreEqual(string.Empty, nav.CurrentCategoryLabel);
            Assert.IsFalse(nav.TryGoBack(), "Going back at root signals close");

            // Select Build category -> navigates without executing any interaction.
            RadialSelectResult enterBuild = nav.Select(0);
            Assert.AreEqual(RadialSelectKind.OpenedCategory, enterBuild.Kind);
            Assert.IsNull(enterBuild.Interaction);
            Assert.IsFalse(nav.IsAtRoot);
            Assert.AreEqual(1, nav.Depth);
            Assert.AreEqual("Build", nav.CurrentCategoryLabel);

            // Inside Build (hoisted Furniture): [Steel table frame, Office chairs]. Select Office chairs.
            Assert.AreEqual(2, nav.CurrentNodes.Count);
            RadialSelectResult enterChairs = nav.Select(1);
            Assert.AreEqual(RadialSelectKind.OpenedCategory, enterChairs.Kind);
            Assert.IsNull(enterChairs.Interaction);
            Assert.AreEqual(2, nav.Depth);
            Assert.AreEqual("Office chairs", nav.CurrentCategoryLabel);

            // Pick a leaf chair -> returns SelectedInteraction.
            RadialSelectResult pickChair = nav.Select(1);
            Assert.AreEqual(RadialSelectKind.SelectedInteraction, pickChair.Kind);
            Assert.AreSame(chair2, pickChair.Interaction);
            Assert.AreEqual(0, chair1.StartCount);
            Assert.AreEqual(0, chair2.StartCount);

            // Navigate back step by step to root.
            Assert.IsTrue(nav.TryGoBack());
            Assert.AreEqual(1, nav.Depth);
            Assert.AreEqual("Build", nav.CurrentCategoryLabel);

            Assert.IsTrue(nav.TryGoBack());
            Assert.IsTrue(nav.IsAtRoot);
            Assert.AreEqual(0, nav.Depth);
            Assert.IsFalse(nav.TryGoBack());
        }

        [Test]
        public void LeafInteractions_PreserveInstantTargetedAndCombineTiers()
        {
            FakeInteraction instant = new("Instant", "Instant", new[] { Build }, InteractionTier.Instant);
            FakeInteraction targeted = new("Targeted", "Targeted", new[] { Build }, InteractionTier.Targeted);
            FakeInteraction combine = new("Combine", "Combine", new[] { Build }, InteractionTier.Combine);

            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { instant, targeted, combine },
                null,
                resolveCategoryIcon: _ => null);

            RadialMenuNavigator nav = new();
            nav.Reset(root);
            Assert.AreEqual(RadialSelectKind.OpenedCategory, nav.Select(0).Kind);

            Assert.AreEqual(InteractionTier.Instant, nav.Select(0).Interaction.GetInteractionTier(null));
            Assert.AreEqual(InteractionTier.Targeted, nav.Select(1).Interaction.GetInteractionTier(null));
            Assert.AreEqual(InteractionTier.Combine, nav.Select(2).Interaction.GetInteractionTier(null));
        }

        [Test]
        public void MenuView_AttachesShowsNestedTreeAndResetsOnHide()
        {
            VisualElement host = new();
            RadialInteractionMenuView view = new(null, null, 12);
            view.Attach(host);

            int selectedCount = 0;
            view.InteractionSelected += _ => selectedCount++;

            FakeInteraction a = new("A", "Alpha", new[] { Build });
            FakeInteraction b = new("B", "Beta", new[] { Build });
            RadialMenuNode root = RadialMenuTreeBuilder.Build(new IInteraction[] { a, b }, null, _ => null);

            view.ShowTree(root, Vector2.zero, null);
            Assert.IsTrue(view.IsShown);
            Assert.AreEqual(0, view.NavigationDepth);
            Assert.AreEqual(0, selectedCount);

            view.Hide();
            Assert.IsFalse(view.IsShown);
            Assert.AreEqual(0, selectedCount);

            view.Detach();
        }

        [Test]
        public void StaleTargetOrNullEvent_InvalidatesRadialSelection()
        {
            Assert.IsFalse(RadialInteractionSubSystem.CanRunSelection(null));
            Assert.IsTrue(RadialInteractionSubSystem.IsHeldContextStillValid(null, null));
        }

        [Test]
        public void IsHeldContextStillValid_DetectsChangedOrDestroyedHeldItem()
        {
            GameObject handGo = new("TestHand");
            GameObject itemAGo = new("TestItemA");
            GameObject itemBGo = new("TestItemB");
            try
            {
                Hand hand = handGo.AddComponent<Hand>();
                Item itemA = itemAGo.AddComponent<Item>();
                Item itemB = itemBGo.AddComponent<Item>();

                // Same held item (or both empty) stays valid.
                Assert.IsTrue(RadialInteractionSubSystem.IsHeldContextStillValid(hand, null));
                Assert.IsTrue(RadialInteractionSubSystem.IsHeldItemSnapshotValid(null, null));
                Assert.IsTrue(RadialInteractionSubSystem.IsHeldItemSnapshotValid(itemA, itemA));

                // Dropped, picked up, or swapped held item invalidates context.
                Assert.IsFalse(RadialInteractionSubSystem.IsHeldContextStillValid(hand, itemA));
                Assert.IsFalse(RadialInteractionSubSystem.IsHeldItemSnapshotValid(null, itemA));
                Assert.IsFalse(RadialInteractionSubSystem.IsHeldItemSnapshotValid(itemA, null));
                Assert.IsFalse(RadialInteractionSubSystem.IsHeldItemSnapshotValid(itemB, itemA));

                // Destroyed expected item must invalidate context even though Unity's == equates destroyed with null.
                Object.DestroyImmediate(itemAGo);
                Assert.IsFalse(RadialInteractionSubSystem.IsHeldContextStillValid(hand, itemA));
                Assert.IsFalse(RadialInteractionSubSystem.IsHeldContextStillValid(null, itemA));
                Assert.IsFalse(RadialInteractionSubSystem.IsHeldItemSnapshotValid(null, itemA));
            }
            finally
            {
                if (itemAGo != null)
                {
                    Object.DestroyImmediate(itemAGo);
                }

                if (itemBGo != null)
                {
                    Object.DestroyImmediate(itemBGo);
                }

                if (handGo != null)
                {
                    Object.DestroyImmediate(handGo);
                }
            }
        }

        [Test]
        public void MixedLeavesAndExplicitOrderCategories_UseConsistentStrictWeakOrdering()
        {
            RadialCategorySegment subLate = new("build.sub_late", "Late", order: 20);
            RadialCategorySegment subEarly = new("build.sub_early", "Early", order: 10);

            FakeInteraction lateA = new("LateA", "Late A", new[] { Build, subLate });
            FakeInteraction lateB = new("LateB", "Late B", new[] { Build, subLate });
            FakeInteraction directA = new("DirectA", "Direct A", new[] { Build });
            FakeInteraction earlyA = new("EarlyA", "Early A", new[] { Build, subEarly });
            FakeInteraction earlyB = new("EarlyB", "Early B", new[] { Build, subEarly });
            FakeInteraction directB = new("DirectB", "Direct B", new[] { Build });

            // Interleaved input that previously violated strict weak ordering transitivity.
            RadialMenuNode root = RadialMenuTreeBuilder.Build(
                new IInteraction[] { lateA, directA, earlyA, lateB, directB, earlyB },
                null,
                _ => null);

            Assert.AreEqual(1, root.Children.Count);
            IReadOnlyList<RadialMenuNode> children = root.Children[0].Children;
            Assert.AreEqual(4, children.Count);

            // Direct leaves come first in source order, followed by explicit-order categories sorted by Order.
            Assert.AreEqual("DirectA", children[0].Id);
            Assert.AreEqual("DirectB", children[1].Id);
            Assert.AreEqual("build.sub_early", children[2].Id);
            Assert.AreEqual("build.sub_late", children[3].Id);
        }
    }
}
