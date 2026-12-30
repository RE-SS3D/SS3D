#if UNITY_EDITOR
using System;
using System.Collections;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Entities;
using SS3D.Tests.Recording;
using UnityEngine;

namespace SS3D.Tests.Recordings
{
    /// <summary>
    /// The weight in a body's own movement: the kickback of a blow that lands, the body behind a swing, the arm settling after
    /// it, and the lean and arms of a stop or a turn (entities-procedural-poses.md).
    /// </summary>
    public sealed class BodyInertiaRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: lit from every wall, open from x 5 to 15 and z -12 to -2. The east wall is bare at z -11,
        // and its face is at x 16.5.
        private static readonly Vector3 OpenFloor = new(9.5f, 0f, -7f);
        private static readonly Vector3 AtWall = new(15.75f, 0f, -11f);
        private static readonly Vector3 CloseToWall = new(16f, 0f, -11f);
        private static readonly Vector3 RunStart = new(6f, 0f, -6f);
        // Nothing in front of the body but wall, and from square on the side the cursor would graze along it and land off the target.
        private static readonly Shot[] WallShots = { new("Side", 125f, 10f, 2.7f, 0.2f), Shot.Behind, Shot.GameView };

        // From square on the side the cursor lies on the person's arm, which the blow only grazes: a little to the front it is on the chest.
        private static readonly Shot[] PersonShots = { new("Side", 62f, 8f, 2.9f), Shot.Behind, Shot.GameView };

        private Entity _person;
        private Transform _box;

        protected override void Script()
        {
            Scene("Fists on a wall", CloseToWall, () => Armed(null), () => Swings(3, "Punch lands on the wall", () => Wall(1.35f)), WallShots);
            Scene("Crowbar on a wall", AtWall, () => Armed(Items.Crowbar), () => Swings(3, "Crowbar lands on the wall", () => Wall(1.3f)), WallShots);
            Scene("Fists on a person", OpenFloor, () => Armed(null, () => _person = Person(0.95f)),
                () => Swings(3, "Punch lands on a person", Chest, StepUp), PersonShots);
            Scene("Crowbar on a person", OpenFloor, () => Armed(Items.Crowbar, () => _person = Person(1f)),
                () => Swings(3, "Crowbar lands on a person", Chest, StepUp), PersonShots);
            Scene("Crowbar on a loose toolbox", OpenFloor, () => Armed(Items.Crowbar, () => _box = OnFloor(Items.ToolboxBlue, 0.8f).transform),
                () => Swings(1, "Crowbar knocks a toolbox away", () => _box.position + (Vector3.up * 0.12f)));
            Scene("Fists hit nothing", OpenFloor, () => Armed(null), () => Swings(3, "Punch meets only air", PastReach));
            Scene("Crowbar hits nothing", OpenFloor, () => Armed(Items.Crowbar), () => Swings(3, "Crowbar meets only air", PastReach));
            Scene("Run and stop", RunStart, () => SetIntent(IntentType.Help), RunAndStop);
            Scene("Sharp turns at a run", RunStart, () => SetIntent(IntentType.Help), Turns);
        }

        private IEnumerator Armed(string weapon, Action place = null)
        {
            yield return SetIntent(IntentType.Harm);
            UseRightHand();
            if (weapon != null)
            {
                Give(weapon);
            }

            place?.Invoke();
        }

        private IEnumerator Swings(int count, string text, Func<Vector3> target, Func<IEnumerator> before = null)
        {
            Player.Aim = target;
            yield return Hold(0.3f);
            for (int swing = 1; swing <= count; swing++)
            {
                if (swing > 1 && before != null)
                {
                    yield return before();
                }

                Say(count > 1 ? $"{text} ({swing} of {count})" : text, replay: swing == 1);
                yield return Player.Click();
                yield return Hold(1.5f);
            }
        }

        /// <summary>A struck person gives ground: walk after them, back into reach.</summary>
        private IEnumerator StepUp()
        {
            Say("Steps back up");
            Player.Move = Forward;
            yield return WaitFor(() => Vector3.Dot(_person.transform.position - Body.transform.position, Forward) < 1.05f, "back in reach");
            Player.Move = Vector3.zero;
            yield return Hold(0.4f);
        }

        private IEnumerator RunAndStop()
        {
            foreach (Vector3 way in new[] { Forward, -Forward })
            {
                Player.Run = true;
                Player.Move = way;
                Say("Starts to run");
                yield return RunFor(way, 6f);
                Player.Move = Vector3.zero;
                Say("Lets go of the keys", replay: way == Forward);
                yield return Hold(1.3f);
            }
        }

        private IEnumerator Turns()
        {
            Player.Run = true;
            foreach ((Vector3 way, float metres, string text) in new[]
            {
                (Vector3.right, 3f, "Runs"),
                (Vector3.back, 2.5f, "Turns right"),
                (Vector3.right, 3f, "Turns left"),
                (Vector3.left, 4f, "Turns back"),
            })
            {
                Say(text, replay: text == "Turns back");
                Player.Move = way;
                yield return RunFor(way, metres);
            }

            Player.Move = Vector3.zero;
            Say("Stops", replay: true);
            yield return Hold(1f);
        }

        /// <summary>Until the body has gone <paramref name="metres"/> that way, or 3 seconds have passed.</summary>
        private IEnumerator RunFor(Vector3 way, float metres)
        {
            Vector3 from = Body.transform.position;
            float start = Time.time;
            while (Vector3.Dot(Body.transform.position - from, way) < metres && Time.time - start < 3f)
            {
                yield return null;
            }
        }

        private Vector3 Chest() => _person.transform.position + (Vector3.up * 1.25f);

        private static Vector3 Wall(float height) => new(16.5f, height, AtWall.z);

        // On the floor past a swing's reach: a cursor in mid-air would aim at whatever the camera sees behind it.
        private Vector3 PastReach() => OpenFloor + (Forward * 2.2f);
    }
}
#endif
