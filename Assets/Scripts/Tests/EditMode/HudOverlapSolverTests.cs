using System.Collections.Generic;
using NUnit.Framework;
using SS3D.UI.Shell.Hud;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>
    /// <see cref="HudOverlapSolver"/>: anchored elements stay, a pushed one moves off what it overlaps in its own
    /// direction (the other way when its own has no room, nowhere when neither has), and a moved one is in the way of
    /// the ones after it unless it doesn't block (a storage panel). Panel space, y down, on a 1920 × 1080 screen.
    /// </summary>
    public sealed class HudOverlapSolverTests
    {
        private const float Gap = 8f;
        private static readonly Rect Screen = new(0f, 0f, 1920f, 1080f);

        private readonly List<Rect> _placed = new();

        private Vector2[] Solve(params HudOverlapSolver.Box[] boxes)
        {
            Vector2[] offsets = new Vector2[boxes.Length];
            HudOverlapSolver.Solve(boxes, Screen, Gap, offsets, _placed);
            return offsets;
        }

        private static HudOverlapSolver.Box Box(float x, float y, float width, float height, HudPush push) =>
            new(new Rect(x, y, width, height), push);

        [Test]
        public void ElementsThatDontOverlapStayPut()
        {
            Vector2[] offsets = Solve(
                Box(800f, 980f, 320f, 80f, HudPush.Anchored),
                Box(800f, 860f, 320f, 64f, HudPush.Up));

            Assert.That(offsets[1], Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void APushedElementMovesUpOffAnAnchoredOneAndKeepsTheGap()
        {
            Vector2[] offsets = Solve(
                Box(800f, 940f, 320f, 120f, HudPush.Anchored),
                Box(800f, 880f, 320f, 64f, HudPush.Up));

            Assert.That(offsets[0], Is.EqualTo(Vector2.zero), "an anchored element never moves");
            Assert.That(offsets[1].x, Is.EqualTo(0f));
            Assert.That(880f + offsets[1].y + 64f, Is.EqualTo(940f - Gap).Within(0.01f), "its foot sits the gap over the anchor");
        }

        [Test]
        public void AnchoredElementsNeverMoveEvenWhenTheyOverlap()
        {
            Vector2[] offsets = Solve(
                Box(0f, 900f, 400f, 180f, HudPush.Anchored),
                Box(300f, 900f, 400f, 180f, HudPush.Anchored));

            Assert.That(offsets, Is.EqualTo(new[] { Vector2.zero, Vector2.zero }));
        }

        [Test]
        public void WithNoRoomAboveItMovesTheOtherWay()
        {
            Vector2[] offsets = Solve(
                Box(1700f, 0f, 200f, 120f, HudPush.Anchored),
                Box(1700f, 40f, 200f, 60f, HudPush.Up));

            Assert.That(40f + offsets[1].y, Is.EqualTo(120f + Gap).Within(0.01f), "down, under the anchor");
        }

        [Test]
        public void WithNoRoomEitherWayItStaysWhereItIs()
        {
            Vector2[] offsets = Solve(
                Box(0f, 0f, 400f, 1080f, HudPush.Anchored),
                Box(100f, 500f, 100f, 100f, HudPush.Up));

            Assert.That(offsets[1], Is.EqualTo(Vector2.zero));
        }

        [Test]
        public void AMovedElementIsInTheWayOfTheOnesAfterIt()
        {
            Vector2[] offsets = Solve(
                Box(800f, 960f, 320f, 100f, HudPush.Anchored),
                Box(800f, 900f, 320f, 64f, HudPush.Up),
                Box(800f, 850f, 320f, 64f, HudPush.Up));

            float secondTop = 900f + offsets[1].y;
            Assert.That(secondTop, Is.EqualTo(960f - Gap - 64f).Within(0.01f));
            Assert.That(850f + offsets[2].y + 64f, Is.EqualTo(secondTop - Gap).Within(0.01f), "the third clears the moved second");
        }

        [Test]
        public void ItPassesSeveralElementsInOneSweep()
        {
            Vector2[] offsets = Solve(
                Box(1800f, 900f, 100f, 100f, HudPush.Anchored),
                Box(1800f, 780f, 100f, 100f, HudPush.Anchored),
                Box(1800f, 920f, 100f, 40f, HudPush.Up));

            Assert.That(920f + offsets[2].y + 40f, Is.EqualTo(780f - Gap).Within(0.01f));
        }

        [Test]
        public void LeftAndRightMoveSideways()
        {
            Vector2[] offsets = Solve(
                Box(1600f, 40f, 300f, 300f, HudPush.Anchored),
                Box(1500f, 48f, 200f, 64f, HudPush.Left));

            Assert.That(offsets[1].y, Is.EqualTo(0f));
            Assert.That(1500f + offsets[1].x + 200f, Is.EqualTo(1600f - Gap).Within(0.01f));
        }

        [Test]
        public void ElementsLeftOutAndEmptyOnesNeitherMoveNorBlock()
        {
            Vector2[] offsets = Solve(
                Box(800f, 900f, 320f, 180f, HudPush.None),
                Box(800f, 900f, 0f, 0f, HudPush.Anchored),
                Box(800f, 950f, 320f, 64f, HudPush.Up));

            Assert.That(offsets, Is.EqualTo(new[] { Vector2.zero, Vector2.zero, Vector2.zero }));
        }

        [Test]
        public void AStoragePanelClearsTheHudButNotTheOtherPanels()
        {
            Vector2[] offsets = Solve(
                Box(800f, 980f, 320f, 80f, HudPush.Anchored),
                new HudOverlapSolver.Box(new Rect(800f, 900f, 200f, 120f), HudPush.Up, blocks: false),
                new HudOverlapSolver.Box(new Rect(850f, 800f, 200f, 120f), HudPush.Up, blocks: false));

            Assert.That(900f + offsets[1].y + 120f, Is.EqualTo(980f - Gap).Within(0.01f), "the first panel clears the hands");
            Assert.That(offsets[2], Is.EqualTo(Vector2.zero), "the second stays on the first, which doesn't block");
        }
    }
}
