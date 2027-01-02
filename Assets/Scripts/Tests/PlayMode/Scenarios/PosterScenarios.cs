using System.Collections;
using System.Linq;
using NUnit.Framework;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Construction;
using SS3D.Systems.Construction.Posters;
using SS3D.Systems.Interactions;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Selection;
using SS3D.Systems.Screens;
using SS3D.Systems.Tile;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.TestTools;
using UnityEngine.UIElements;

namespace SS3D.Tests
{
    // Guards: the rolled poster hangs on the wall face in front of the player, wirecutters roll it back up at its kind, the roll
    // showing its print throughout, and it hangs again, a bare hand rips it to torn edges that wirecutters clear, a diagonal stance hangs nothing, and the cursor picks the hung poster
    // over its wall (construction.md §9c) · Not cheaper because: each verb runs through the client interaction path into
    // the server's tile placement and item spawn, and the hover is the URP selection pick over the live station
    [Category(TestCategories.Scenarios)]
    [Category(TestCategories.Construction)]
    public class PosterScenarios : ScenarioFixture
    {
        private const string PosterItem = "b044d7bdb55405046a9055726a779eb1";
        private const string Wirecutters = "41a1c8c211dc32c4d8ffca5f0892f9dc";
        private const string OtherKind = "PosterAI";

        private static TileSubSystem Tiles => SubSystems.Get<TileSubSystem>();

        [UnityTest]
        public IEnumerator Poster_Hangs_ComesDownWithWirecutters_HangsAgain_AndRips()
        {
            ChangesRoom = true;
            (PlacedTileObject wall, Direction face) = FreeFace();
            yield return StandAt(PosterHangRules.FrontCell(wall.WorldOrigin, face), face);

            // A kind other than the default, so every step below shows the kind carried through.
            Hand hand = HoldNew(PosterItem);
            RolledIn(hand).ServerSetKind(OtherKind);
            yield return Hold(0.3f);
            Material print = PrintOn(RolledPoster.PrefabOfKind(OtherKind));
            Assert.AreNotEqual(PrintOn(RolledPoster.PrefabOfKind(PosterHangRules.DefaultKind)), print, "The two kinds look different");
            Assert.AreEqual(print, PrintOn(RolledIn(hand).gameObject), "The roll shows the print of the poster it holds");
            yield return Hang(wall, face, hand);

            WallPoster hung = PosterOn(wall, face);
            Assert.AreEqual(OtherKind, hung.GetComponent<PlacedTileObject>().NameString, "The poster that goes up is the kind it held");
            Assert.AreEqual(print, PrintOn(hung.gameObject), "with the same print");

            HoldNew(Wirecutters);
            yield return Hold(0.3f);
            yield return Run(hung.gameObject, "TakeDownInteraction");
            yield return Hold(PosterHangRules.TakeDownSeconds * 0.5f);
            Assert.IsNotNull(PosterOn(wall, face), "Halfway through the work the poster is still up");
            yield return WaitFor(() => PosterOn(wall, face) == null, "wirecutters take the poster down",
                PosterHangRules.TakeDownSeconds + 3f);
            Hand free = Body.GetComponent<Hands>().PlayerHands.FirstOrDefault(h => RolledIn(h) != null);
            Assert.IsNotNull(free, "The poster rolls up into the free hand");
            Assert.AreEqual(OtherKind, RolledIn(free).Kind, "and keeps its kind");
            yield return WaitFor(() => PrintOn(RolledIn(free).gameObject) == print, "and its print, not the default poster's", 2f);

            // Hang it again from the hand it came back to.
            Hand cutters = Body.GetComponent<Hands>().SelectedHand;
            cutters.ItemInHand.Delete();
            yield return Hold(0.3f);
            Body.GetComponent<Hands>().ServerSelectHand(free);
            yield return Hold(0.3f);
            yield return Hang(wall, face, free);
            Assert.AreEqual(print, PrintOn(PosterOn(wall, face).gameObject), "Hung again, it is the same poster");

            EmptyHands(Body);
            yield return Hold(0.3f);
            yield return Run(PosterOn(wall, face).gameObject, "RipInteraction");
            yield return Hold(PosterHangRules.RipSeconds * 0.5f);
            Assert.IsNotNull(PosterOn(wall, face), "Halfway through the rip the poster is still up");
            yield return WaitFor(() => PosterOn(wall, face) == null, "a bare hand rips the poster down", PosterHangRules.RipSeconds + 3f);
            yield return WaitFor(() => RemnantOn(wall, face) != null, "and leaves its torn edges on the wall", 3f);
            Assert.AreEqual(OtherKind, RemnantOn(wall, face).Torn, "The strips show the torn poster's print");
            PosterScraps scraps = Object.FindObjectsByType<PosterScraps>(FindObjectsSortMode.None).SingleOrDefault();
            Assert.IsNotNull(scraps, "and its scraps on the floor");
            Vector3 fromFeet = scraps.transform.position - Body.transform.position;
            Assert.Less(new Vector2(fromFeet.x, fromFeet.z).magnitude, 0.3f, "at the player's feet");
            yield return WaitFor(() => PrintOn(scraps.gameObject) == print, "with the torn poster's print", 2f);
            Assert.IsEmpty(Object.FindObjectsByType<RolledPoster>(FindObjectsSortMode.None), "Nothing is left to roll up");

            // The remnant keeps the face: a new poster can't go up until it is cleared.
            Hand again = HoldNew(PosterItem);
            yield return Hold(0.3f);
            yield return Run(wall.gameObject, "HangInteraction");
            yield return Hold(PosterHangRules.HangSeconds + 1f);
            Assert.IsNull(PosterOn(wall, face), "No poster goes up over the remnant");
            Assert.IsNotNull(RemnantOn(wall, face), "which stays on the wall");
            Assert.IsNotNull(RolledIn(again), "and the poster stays in the hand");

            HoldNew(Wirecutters);
            yield return Hold(0.3f);
            yield return Run(RemnantOn(wall, face).gameObject, "ClearInteraction");
            yield return WaitFor(() => RemnantOn(wall, face) == null, "wirecutters clear the remnants", 3f);
            Assert.IsEmpty(Object.FindObjectsByType<RolledPoster>(FindObjectsSortMode.None), "Clearing them leaves nothing either");
        }

        [UnityTest]
        public IEnumerator StandingDiagonal_HangsNothing_AndKeepsThePosterInHand()
        {
            ChangesRoom = true;
            (PlacedTileObject wall, Direction face) = FreeFace();
            Vector2Int front = PosterHangRules.FrontCell(wall.WorldOrigin, face);
            Vector2Int along = face is Direction.North or Direction.South ? Vector2Int.right : Vector2Int.up;
            yield return StandAt(front + along, face);

            Hand hand = HoldNew(PosterItem);
            yield return Hold(0.3f);
            yield return Run(wall.gameObject, "HangInteraction");
            yield return Hold(PosterHangRules.HangSeconds + 1f);
            Assert.IsNull(PosterOn(wall, face), "Out of line, no poster goes up");
            Assert.IsNotNull(RolledIn(hand), "and the poster stays in the hand");
        }

        [UnityTest]
        public IEnumerator HungPoster_IsWhatTheCursorPicks_OverItsWall()
        {
            ChangesRoom = true;
            (PlacedTileObject wall, Direction face) = FreeFace();
            yield return StandAt(PosterHangRules.FrontCell(wall.WorldOrigin, face), face);
            Hand hand = HoldNew(PosterItem);
            yield return Hold(0.3f);
            yield return Hang(wall, face, hand);
            WallPoster poster = PosterOn(wall, face);
            Assert.AreEqual(PosterHangRules.DefaultKind, poster.GetComponent<PlacedTileObject>().NameString,
                "An unset rolled poster is the Lusty Xenomorph");
            yield return Hold(1f);

            // The pick is a render pass: a batchmode editor renders no camera unless asked, and the pick skips the world under
            // any HUD element, so hide the HUD (as SelectionHoverScenarios does).
            using System.IDisposable rendering = BatchModeCameraDriver.Render();
            VisualElement hud = SubSystems.TryGet(out UiShellSubSystem shell) && shell.TryGetLayer(UiLayer.Hud, out VisualElement layer)
                ? layer
                : null;
            StyleEnum<DisplayStyle> hudDisplay = hud != null ? hud.style.display : default;
            Mouse mouse = InputSystem.AddDevice<Mouse>("PosterScenarioMouse");
            try
            {
                if (hud != null)
                {
                    hud.style.display = DisplayStyle.None;
                }

                yield return Hold(0.3f);
                Camera camera = Camera.main;
                Assert.IsNotNull(camera, "The player camera is up");
                Renderer art = poster.GetComponentsInChildren<Renderer>().FirstOrDefault(r => r.enabled);
                Assert.IsNotNull(art, "The poster has a visible renderer");

                yield return ExpectHover(mouse, camera, wall.gameObject, TopOf(wall.gameObject), "its wall's top");
                yield return ExpectHover(mouse, camera, poster.gameObject, art.bounds.center, "the poster");
            }
            finally
            {
                if (hud != null)
                {
                    hud.style.display = hudDisplay;
                }

                InputSystem.RemoveDevice(mouse);
            }
        }

        private static IEnumerator ExpectHover(Mouse mouse, Camera camera, GameObject target, Vector3 point, string what)
        {
            Vector3 screen = camera.WorldToScreenPoint(point);
            Assert.Greater(screen.z, 0f, $"{what} is in front of the camera");
            SelectionSubSystem selection = SubSystems.Get<SelectionSubSystem>();
            float start = Time.time;
            Selectable hovered = null;
            while (Time.time - start < 3f)
            {
                // Every frame: in a batchmode editor another mouse becomes Mouse.current again, at (0, 0).
                InputSystem.QueueStateEvent(mouse, new MouseState { position = screen });
                InputSystem.Update();
                mouse.MakeCurrent();
                yield return null;
                hovered = selection.GetCurrentSelectable();
                if (hovered != null && hovered.transform.IsChildOf(target.transform))
                {
                    yield break;
                }
            }

            Assert.Fail($"Hovering {what} at {screen} picks {(hovered != null ? hovered.name : "nothing")}, not {target.name}");
        }

        private static Vector3 TopOf(GameObject target)
        {
            Bounds bounds = target.GetComponentsInChildren<Renderer>().Where(r => r.enabled)
                .Aggregate((Bounds?)null, (sum, r) => sum is Bounds b ? Grow(b, r.bounds) : r.bounds) ?? new Bounds(target.transform.position, Vector3.zero);
            return new Vector3(bounds.center.x, bounds.max.y - 0.01f, bounds.center.z);
        }

        private static Bounds Grow(Bounds bounds, Bounds other)
        {
            bounds.Encapsulate(other);
            return bounds;
        }

        private IEnumerator Hang(PlacedTileObject wall, Direction face, Hand hand)
        {
            yield return Run(wall.gameObject, "HangInteraction");
            yield return WaitFor(() => PosterOn(wall, face) != null, "the poster goes up on the wall face",
                PosterHangRules.HangSeconds + 3f);
            yield return WaitFor(() => hand.ItemInHand == null, "and leaves the hand", 2f);
        }

        private IEnumerator Run(GameObject target, string genericName)
        {
            string refusal = Body.GetComponent<InteractionController>().RunInteractionForTesting(target,
                target.transform.position + (Vector3.up * 0.1f), genericName, IntentType.Help);
            Assert.IsNull(refusal, refusal);
            yield return null;
        }

        /// <summary>A finished wall face nearest the body with open floor in front and room for a poster.</summary>
        private (PlacedTileObject Wall, Direction Face) FreeFace()
        {
            TileObjectSo poster = RolledPoster.ResolveKind(PosterHangRules.DefaultKind);
            TileMap map = Tiles.CurrentMap;
            Direction[] faces = { Direction.North, Direction.East, Direction.South, Direction.West };
            var found = Object.FindObjectsByType<PlacedTileObject>(FindObjectsSortMode.None)
                .Where(tile => tile.Layer == TileLayer.Turf && PosterHangRules.IsFinishedWall(tile.GenericType, tile.NameString))
                .OrderBy(tile => (tile.transform.position - Body.transform.position).sqrMagnitude)
                .SelectMany(tile => faces.Select(face => (Wall: tile, Face: face)))
                .FirstOrDefault(pair => OpenFloor(PosterHangRules.FrontCell(pair.Wall.WorldOrigin, pair.Face))
                    && map.EvaluateBuild(poster, ConstructionApply.GridWorld(pair.Wall), pair.Face, false).Length == 0);
            Assert.IsNotNull(found.Wall, "The test room has a bare wall face with open floor in front");
            return found;
        }

        private static bool OpenFloor(Vector2Int cell) =>
            Tiles.QueryService.TryGetOccupancy(Tiles.QueryService.WorldToTile(new Vector3(cell.x, 0f, cell.y), Tiles.CurrentMap.MapId),
                out TileOccupancy tile)
            && tile.HasPlenum && tile.BlockedEdges == 0;

        private IEnumerator StandAt(Vector2Int cell, Direction face)
        {
            Teleport(Body, new Vector3(cell.x, Body.transform.position.y, cell.y));
            Vector2Int toward = -TileHelper.CoordinateDifferenceInFrontFacingDirection(face);
            Body.transform.rotation = Quaternion.LookRotation(new Vector3(toward.x, 0f, toward.y));
            yield return Hold(0.5f);
            Physics.SyncTransforms();
        }

        private Hand HoldNew(string itemId)
        {
            EmptyHands(Body);
            Hand hand = Body.GetComponent<Hands>().SelectedHand;
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(itemId, Body.transform.position, Quaternion.identity);
            Assert.IsTrue(hand.Container.AddItem(item), $"{item.name} goes in the hand");
            return hand;
        }

        private static RolledPoster RolledIn(Hand hand) =>
            hand.ItemInHand != null ? hand.ItemInHand.GetComponent<RolledPoster>() : null;

        private static Material PrintOn(GameObject poster) => poster.GetComponentInChildren<MeshRenderer>().sharedMaterial;

        private static RippedPoster RemnantOn(PlacedTileObject wall, Direction face) =>
            Object.FindObjectsByType<RippedPoster>(FindObjectsSortMode.None).FirstOrDefault(remnant =>
            {
                PlacedTileObject placed = remnant.GetComponent<PlacedTileObject>();
                return placed.WorldOrigin == wall.WorldOrigin && placed.Direction == face;
            });

        private static WallPoster PosterOn(PlacedTileObject wall, Direction face) =>
            Object.FindObjectsByType<WallPoster>(FindObjectsSortMode.None).FirstOrDefault(poster =>
            {
                PlacedTileObject placed = poster.GetComponent<PlacedTileObject>();
                return placed.WorldOrigin == wall.WorldOrigin && placed.Direction == face;
            });
    }
}
