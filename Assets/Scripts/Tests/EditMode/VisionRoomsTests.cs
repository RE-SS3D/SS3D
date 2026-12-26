using System.Collections.Generic;
using NUnit.Framework;
using SS3D.Systems.Tile;
using SS3D.Systems.Vision;
using UnityEngine;

namespace EditorTests
{
    /// <summary>
    /// The rooms of the field of view (systems/fov.md Rooms): what each tile of a small plan is. A plan is drawn with
    /// north up: <c>#</c> wall or shut door, <c>w</c> window, <c>d</c> open door, <c>g</c> open glass door, <c>.</c> floor,
    /// <c>@</c> the eye.
    /// </summary>
    public class VisionRoomsTests
    {
        private const int Size = 11;

        private readonly byte[] _tiles = new byte[Size * Size];
        private readonly SightTileKind[] _kinds = new SightTileKind[Size * Size];
        private Vector2Int _eye;

        private void See(Vector2 offset, params string[] plan) => Draw(offset, false, plan);

        private void Draw(Vector2 offset, bool shade, string[] plan, float spread = 0f)
        {
            System.Array.Clear(_kinds, 0, _kinds.Length);
            for (int row = 0; row < plan.Length; row++)
            {
                for (int x = 0; x < plan[row].Length; x++)
                {
                    int z = plan.Length - 1 - row;
                    char c = plan[row][x];
                    _kinds[x + (z * Size)] = c == '#' ? SightTileKind.Solid : c == 'w' ? SightTileKind.Pane
                        : c == 'd' ? SightTileKind.Doorway : c == 'g' ? SightTileKind.GlassDoorway : SightTileKind.Clear;
                    if (c == '@')
                        _eye = new Vector2Int(x, z);
                }
            }

            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, offset, shade, spread);
        }

        private byte State(int x, int z) => VisionRooms.State(_tiles[x + (z * Size)]);

        private bool Seen(int x, int z) => State(x, z) == VisionRooms.Seen;

        [TestCase(0f), TestCase(10f), TestCase(30f), TestCase(45f), TestCase(70f), TestCase(90f), TestCase(200f)]
        public void AnotherMapsWalls_LieWhereItIsTurned_AndLetNoSightThrough(float turn)
        {
            // The eye stands in the middle of a room of another map, 7 tiles across with its walls.
            const int reach = 3;
            Vector2 middle = new(5f, 5f);
            Quaternion turned = Quaternion.Euler(0f, turn, 0f);
            List<Vector2Int> covered = new();
            for (int x = -reach; x <= reach; x++)
            {
                for (int z = -reach; z <= reach; z++)
                {
                    if (Mathf.Max(Mathf.Abs(x), Mathf.Abs(z)) != reach)
                        continue;

                    Vector3 at = turned * new Vector3(x, 0f, z);
                    SightTileGrid.Cover(middle + new Vector2(at.x, at.z), turn, covered);
                }
            }

            System.Array.Clear(_kinds, 0, _kinds.Length);
            foreach (Vector2Int wall in covered)
                _kinds[wall.x + (wall.y * Size)] = SightTileKind.Solid;

            new VisionRooms().Fill(_kinds, _tiles, Size, new Vector2Int(5, 5), Vector2.zero, false, 0f);
            for (int x = 0; x < Size; x++)
            {
                for (int z = 0; z < Size; z++)
                {
                    Vector3 own = Quaternion.Inverse(turned) * new Vector3(x - middle.x, 0f, z - middle.y);
                    float away = Mathf.Max(Mathf.Abs(own.x), Mathf.Abs(own.z));
                    bool isWall = _kinds[x + (z * Size)] == SightTileKind.Solid;
                    if (Mathf.Abs(away - reach) < 0.49f)
                        Assert.IsTrue(isWall, $"({x}, {z}) lies on a wall");
                    else if (Mathf.Abs(away - reach) > 0.51f)
                        Assert.IsFalse(isWall, $"({x}, {z}) lies on no wall");

                    if (!isWall)
                        Assert.AreEqual(away < reach, Seen(x, z), $"({x}, {z}) is {away} tiles out");
                }
            }
        }

        [Test]
        public void ASealedRoomNextDoor_IsHidden_WithTheSharedWallAndCornersSeen()
        {
            See(Vector2.zero,
                "#########",
                "#...#...#",
                "#.@.#...#",
                "#...#...#",
                "#########");

            Assert.IsTrue(Seen(1, 1), "Your own room shows");
            Assert.IsTrue(Seen(4, 2), "So does the wall you share");
            Assert.IsTrue(Seen(0, 0) && Seen(0, 4) && Seen(4, 0), "Corners aren't holes in the room");
            Assert.IsFalse(Seen(5, 2), "The room behind the wall is hidden");
            Assert.IsFalse(Seen(8, 2), "And its far wall");
        }

        [Test]
        public void AnOpenDoorway_ShowsTheWholeRoom_RoundItsCornersToo()
        {
            See(Vector2.zero,
                "#########",
                "#...#...#",
                "#.@.....#",
                "#...#...#",
                "#########");

            Assert.IsTrue(Seen(5, 1) && Seen(7, 3));
        }

        [Test]
        public void AWindow_ShowsTheRoomAcrossIt_ButNoFurtherWindow()
        {
            See(Vector2.zero,
                "###########",
                "#..#..#...#",
                "#.@w..w...#",
                "#..#..#...#",
                "###########");

            Assert.IsTrue(Seen(4, 1) && Seen(5, 3), "The whole room behind the window");
            Assert.IsTrue(Seen(6, 2), "Its window too");
            Assert.IsFalse(Seen(7, 2), "But nothing through a second one");
        }

        [Test]
        public void HuggingAWall_SeesOnlyFromThatSide()
        {
            string[] plan =
            {
                "#########",
                "#...#...#",
                "#...@...#",
                "#...#...#",
                "#########",
            };

            // '@' on the wall line: the eye's tile is the wall itself.
            See(Vector2.zero, plan);
            _kinds[_eye.x + (_eye.y * Size)] = SightTileKind.Solid;
            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, new Vector2(-0.4f, 0f), false);

            Assert.IsTrue(Seen(2, 2), "The floor on the eye's side");
            Assert.IsFalse(Seen(6, 2), "Not through the wall");
        }

        [Test]
        public void TheFloorBesideASeenWall_BelongsToTheRoomOnThatSide()
        {
            See(Vector2.zero,
                "#########",
                "#...#...#",
                "#.@.#...#",
                "#...#...#",
                "#########");

            Assert.IsTrue(IsVisible(new Vector3(3.6f, 0f, 2f)), "Beside the wall, on your side");
            Assert.IsFalse(IsVisible(new Vector3(4.2f, 1.5f, 2f)), "Nor the far half of the wall");
            Assert.IsFalse(IsVisible(new Vector3(4.45f, 1f, 2f)), "Someone hugging it from the other room");
            Assert.IsFalse(IsVisible(new Vector3(6f, 0f, 2f)), "That room's floor");
        }

        [Test]
        public void OnlyYourHalfOfAWallShows()
        {
            See(Vector2.zero,
                "#########",
                "#...#...#",
                "#.@.#...#",
                "#...#...#",
                "#########");

            Assert.IsTrue(IsVisible(new Vector3(3.9f, 1.5f, 2f)), "Your half of the shared wall");
            Assert.IsFalse(IsVisible(new Vector3(4.1f, 1.5f, 2f)), "Not the other half");
            Assert.IsTrue(IsVisible(new Vector3(4f, 1.5f, 2f)), "Its middle counts");
            Assert.IsTrue(IsVisible(new Vector3(3.9f, 1.5f, 0.1f)), "The same where the walls meet");
            Assert.IsFalse(IsVisible(new Vector3(4.1f, 1.5f, 0.1f)));
        }

        [Test]
        public void TheSightFieldHoldsEachHalfOfAWall()
        {
            See(Vector2.zero,
                "#########",
                "#...#...#",
                "#.@.#...#",
                "#...#...#",
                "#########");

            var field = new byte[2 * Size * Size * VisionField.TexelsPerTile * VisionField.TexelsPerTile];
            VisionField.Write(_tiles, Size, field);

            // Along the shared wall's row, x = 4, from the left of its tile to the right.
            int width = Size * VisionField.TexelsPerTile;
            int row = (2 * VisionField.TexelsPerTile) + 1;
            byte InSight(int column) => field[2 * ((row * width) + (4 * VisionField.TexelsPerTile) + column)];

            Assert.AreEqual(byte.MaxValue, InSight(0));
            Assert.AreEqual(byte.MaxValue, InSight(1), "Your half");
            Assert.AreEqual(0, InSight(2), "The other half");
            Assert.AreEqual(0, InSight(3));
        }

        [Test]
        public void UnderTheTileView_YourRoomIsShaded_AndSightGoesThroughWindows()
        {
            Draw(Vector2.zero, true, new[]
            {
                "#########",
                "#...#...#",
                "#.@.w...#",
                "#...#...#",
                "#########",
            });

            Assert.AreEqual(VisionRooms.Seen, State(1, 1), "In a clear line");
            Assert.AreEqual(VisionRooms.Seen, State(6, 2), "Straight through the window");
            Assert.AreEqual(VisionRooms.Unseen, State(5, 3), "Off to the side behind the wall");
        }

        [Test]
        public void UnderTheTileView_SightFromRoundYou_SeesWiderThroughADoorway()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "#.........#",
                "#####.#####",
                "#.........#",
                "#....@....#",
                "###########",
            };

            Draw(Vector2.zero, true, plan);
            Assert.AreEqual(VisionRooms.Shaded, State(3, 5), "Off to the side of the doorway, from one point");

            Draw(Vector2.zero, true, plan, 1.5f);
            Assert.AreEqual(VisionRooms.Seen, State(3, 5), "Seen from a step to the side");
            Assert.AreEqual(VisionRooms.Shaded, State(1, 5), "Not the whole room");
        }

        [Test]
        public void AnOpenDoorNearby_ShowsTheWholeRoomBehindIt()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "#.........#",
                "#####d#####",
                "#.........#",
                "#....@....#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);
            var rooms = new VisionRooms();

            rooms.Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 1f, 4f);
            Assert.IsTrue(Seen(1, 4) && Seen(9, 4) && Seen(1, 5) && Seen(9, 6), "All of it, its walls too");

            // The same door out of range: nothing of the room, not even straight ahead.
            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 1f, 1f);
            Assert.IsFalse(Seen(5, 4) || Seen(1, 5));
        }

        [Test]
        public void AnOpenDoor_ShowsTheRoomBehindIt_WhenACounterGapJoinsBothSides()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "#.........#",
                "##d####.###",
                "#.........#",
                "#.@.......#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);

            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 0f, 4f);
            Assert.IsTrue(Seen(2, 4) && Seen(1, 5), "The floor behind the door, though you could walk round to it");

            _kinds[2 + (3 * Size)] = SightTileKind.Solid;
            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 0f, 4f);
            Assert.IsFalse(Seen(2, 4) || Seen(1, 5), "Shut, the gap alone doesn't show it");
        }

        [Test]
        public void AnOpenDoor_ShowsNoMoreOfYourOwnSide_WhenACounterGapJoinsBothSides()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "##d####.###",
                "#.@.......#",
                "#.#######.#",
                "#.........#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);

            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 0f, 4f);
            Assert.IsTrue(Seen(1, 5) && Seen(9, 5), "All of the room behind the door");
            Assert.IsFalse(Seen(5, 1), "Not the corridor round the corner on your side");
        }

        [Test]
        public void TwoOpenDoorsInLine_ShowNoMoreOfYourOwnSide_WhenACounterGapJoinsBothSides()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "##d####.###",
                "##d####.###",
                "#.@.......#",
                "#.#######.#",
                "#.........#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);

            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 0f, 4f);
            Assert.IsTrue(Seen(1, 6) && Seen(9, 6), "All of the room behind the second door");
            Assert.IsFalse(Seen(5, 1), "Not the corridor round the corner on your side");
        }

        [Test]
        public void AnOpenFirelock_ChangesNothing_UnlikeAnOpenAirlock()
        {
            Assert.AreEqual(SightTileKind.Clear, ClientSightTiles.KindOf(TileLayer.Firelock, true, false));
            Assert.AreEqual(SightTileKind.Doorway, ClientSightTiles.KindOf(TileLayer.Turf, true, false));
            Assert.AreEqual(SightTileKind.Solid, ClientSightTiles.KindOf(TileLayer.Firelock, false, false));
            Assert.AreEqual(SightTileKind.Pane, ClientSightTiles.KindOf(TileLayer.Firelock, false, true));
            Assert.AreEqual(SightTileKind.GlassDoorway, ClientSightTiles.KindOf(TileLayer.Turf, true, true));
        }

        [Test]
        public void AnOpenGlassDoor_IsStillLookedThroughFromFar_AndShowsTheRoomNearby()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "#.........#",
                "#####g#####",
                "#.........#",
                "#.........#",
                "#.........#",
                "#....@....#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);

            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 0f, 2f);
            Assert.IsTrue(Seen(5, 6) && Seen(5, 7), "Straight through it, four tiles away");
            Assert.IsFalse(Seen(1, 6), "Only what is in line: not the whole room");

            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 0f, 6f);
            Assert.IsTrue(Seen(1, 6) && Seen(9, 7), "Near enough, the whole room");
        }

        [Test]
        public void Glass_IsSeenThroughFromAnyDistance_InALine()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "#.........#",
                "###wwwww###",
                "#.........#",
                "#.........#",
                "#.........#",
                "#....@....#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);
            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 0f, 2f);

            Assert.IsTrue(Seen(5, 6) && Seen(5, 7), "Straight through, four tiles from the glass");
            Assert.IsFalse(Seen(1, 6), "Only what is in line: not the whole room");
        }

        [Test]
        public void ADoorBesideAGlassWall_StillShowsTheWholeRoomNearby()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "#.........#",
                "##wwwwwd###",
                "#.........#",
                "#......@..#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);
            new VisionRooms().Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true, 1f, 4f);

            Assert.IsTrue(Seen(1, 4) && Seen(9, 3) && Seen(9, 4), "Though the glass already showed some of it");
        }

        [Test]
        public void ADoorOnceShown_StaysALittleFurtherOff()
        {
            string[] plan =
            {
                "###########",
                "#.........#",
                "#####d#####",
                "#....@....#",
                "#.........#",
                "#.........#",
                "#.........#",
                "###########",
            };
            Draw(Vector2.zero, true, plan);
            var near = new Vector2Int(5, 4);
            var back = new Vector2Int(5, 2);
            var rooms = new VisionRooms();

            rooms.Fill(_kinds, _tiles, Size, back, Vector2.zero, true, 0f, 2f);
            Assert.IsFalse(Seen(1, 6), "Three tiles off is too far to show it");
            rooms.Fill(_kinds, _tiles, Size, near, Vector2.zero, true, 0f, 2f);
            Assert.IsTrue(Seen(1, 6));
            rooms.Fill(_kinds, _tiles, Size, back, Vector2.zero, true, 0f, 2f);
            Assert.IsTrue(Seen(1, 6), "But near enough to keep it");
        }

        [Test]
        public void TheSameSightAskedAgain_IsTheSame_UntilATileChanges()
        {
            See(Vector2.zero,
                "#########",
                "#...#...#",
                "#.@.#...#",
                "#...#...#",
                "#########");
            var rooms = new VisionRooms();
            rooms.Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true);
            System.Array.Clear(_tiles, 0, _tiles.Length);
            rooms.Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true);
            Assert.IsTrue(Seen(2, 2) && !Seen(6, 2), "Answered again");

            // The door in the shared wall opens.
            _kinds[4 + (2 * Size)] = SightTileKind.Clear;
            rooms.Fill(_kinds, _tiles, Size, _eye, Vector2.zero, true);
            Assert.IsTrue(Seen(6, 2));
        }

        private bool IsVisible(Vector3 point) => VisionRooms.IsVisible(_tiles, Size, Vector2Int.zero, 0f, point);
    }
}
