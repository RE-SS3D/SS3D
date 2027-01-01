using System;
using System.Collections;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.StructuralDamage;
using SS3D.Systems.Tile;
using UnityEngine;
using UnityEngine.TestTools;

namespace SS3D.Tests
{
    // Guards: an empty hand on a window knocks in Help and the glass is unhurt, once per recovery, and never at a spot out of
    // the hand's reach, where the sound would play (construction.md §7) · Not cheaper because: the window is a placed tile and the
    // wait is the hand's own recovery
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Construction)]
    public class WindowKnockScenarios : ScenarioFixture
    {
        [UnityTest]
        public IEnumerator AnEmptyHand_KnocksOnAWindow()
        {
            ChangesRoom = true;
            EmptyHands(Body);
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            Vector3 cell = new(ScenarioAtmos.MainRoom.xMin - 1, 0f, -1f);
            PlaceResult placed = tiles.Construction.TryPlaceTile((TileObjectSo)tiles.GetAsset("DualGridSteelWindow"), cell, Direction.North,
                replaceExisting: true, skipBuildCheck: true);
            Assert.IsTrue(placed.Success, "the window stands in the hull");
            Teleport(Body, new Vector3(cell.x + 1.2f, Body.transform.position.y, cell.z));
            yield return Hold(0.5f);

            GameObject window = placed.Instance;
            Assert.IsNotNull(window.GetComponent<KnockableGlass>());
            float intact = window.GetComponent<PlacedTileObject>().IntegrityRemaining;
            Vector3 glass = new(cell.x + 0.5f, 1.4f, cell.z);
            InteractionController controller = Body.GetComponent<InteractionController>();
            int knocks = 0;
            Action<InteractionNarration> heard = narration => knocks += narration.Key == ActionMessageKeys.Knock ? 1 : 0;
            InteractionNarration.ServerNarrated += heard;
            try
            {
                Assert.IsNotNull(controller.RunInteractionForTesting(window, glass + (Vector3.right * 6f), nameof(KnockOnGlassInteraction), IntentType.Help),
                    "no knock across the room, though the window itself is in reach");
                Assert.AreEqual(nameof(KnockOnGlassInteraction), controller.ClickForTesting(window, glass), "a plain click knocks");
                Assert.IsNull(controller.RunInteractionForTesting(window, glass, nameof(KnockOnGlassInteraction), IntentType.Help));
                yield return WaitFor(() => knocks == 1, "the knock is heard", 2f);
                Assert.IsNotNull(controller.RunInteractionForTesting(window, glass, nameof(KnockOnGlassInteraction), IntentType.Help),
                    "not again until the hand is back");
                yield return WaitFor(() => controller.RunInteractionForTesting(window, glass, nameof(KnockOnGlassInteraction), IntentType.Help) == null,
                    "then it can knock again", 3f);
                yield return WaitFor(() => knocks == 2, "a second knock", 2f);
                Assert.AreEqual(intact, window.GetComponent<PlacedTileObject>().IntegrityRemaining, "the glass takes no harm");
            }
            finally
            {
                InteractionNarration.ServerNarrated -= heard;
            }
        }
    }
}
