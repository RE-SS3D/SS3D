using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using NUnit.Framework;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEngine;
using Script = EditorTests.ProceduralBodyProbe.Script;

namespace EditorTests
{
    /// <summary>
    /// No pose jump (<see cref="PoseJumpDetector"/>) in what bodies do most: the staged half of what <see cref="PoseJumpRecorder"/>
    /// watches for while playing in the Editor. A jump it logs that gets fixed belongs here.
    /// </summary>
    public class PoseJumpScenarioTests
    {
        private static readonly Vector3 Ahead = new(0.1f, 1.25f, 0.6f);

        private static IEnumerable<string> Names => Scenarios().Select(script => script.Name);

        [Test]
        public void Body_NeverJumps([ValueSource(nameof(Names))] string scenario, [Values(30f, 60f, 144f)] float framesPerSecond)
        {
            using ProceduralBodyProbe probe = new();
            Assert.That(JumpsIn(probe, Scenarios().First(script => script.Name == scenario), framesPerSecond), Is.Empty);
        }

        // Guards: a variation that jumps failing only the runs that happen to draw it (PR 2024): 30 punches, each different
        [Test]
        public void Punch_NeverJumps_HoweverItVaries([Values(0.6f, 0.7f, 0.8f)] float distance, [Values(60f, 144f)] float framesPerSecond)
        {
            using ProceduralBodyProbe probe = new();
            Script punches = Standing("Punches", 45f, time => Acting(time, ProceduralAction.Swing, 0, new Vector3(0.1f, 1.3f, distance)));
            Assert.That(JumpsIn(probe, punches, framesPerSecond), Is.Empty);
        }

        /// <summary>The jumps of a run after its warm-up: when, which point, how far.</summary>
        internal static string JumpsIn(ProceduralBodyProbe probe, Script script, float framesPerSecond)
        {
            PoseJumpDetector detector = new();
            StringBuilder jumps = new();
            script.Observe = (time, body) =>
            {
                if (detector.Step(body.Rig, 1f / framesPerSecond, PoseJumpDetector.Strikes(body)) && time > script.Warmup)
                {
                    jumps.Append($"{time:F2} s: {PoseJumpDetector.Points[detector.Worst].Name} {detector.Jumps[detector.Worst]:F1}. ");
                }
            };
            probe.Run(script, framesPerSecond);
            return jumps.ToString();
        }

        internal static IEnumerable<Script> Scenarios()
        {
            foreach (Script walk in ProceduralBodyProbe.TurningWalks())
            {
                yield return walk;
            }

            yield return Standing("AimAndLetGo", 3f, time => Aiming(time % 1f < 0.5f, new Vector3(3f, 1.3f, 1f)));
            // Five taps a second turn the head just past the limit at the game's own rates, which are the owner's choice (2026-12-24).
            // Slower ones keep this on what it guards: an aim cut off half way carries on from where it is.
            Script taps = Standing("AimTaps", 3f, time => Aiming(time % 0.2f < 0.1f, new Vector3(-3f, 1.3f, 1f)));
            taps.Configure = body =>
            {
                body.BodySettings.AimBlendRate = 5f;
                body.BodySettings.HeadTurnSeconds = 0.1f;
            };
            yield return taps;
            yield return Standing("AimPassingBehind", 4f, time =>
                Aiming(true, (Quaternion.Euler(0f, 90f * time, 0f) * Vector3.forward * 4f) + (Vector3.up * 1.3f)));
            yield return Standing("PunchInReach", 4f, time => Acting(time, ProceduralAction.Swing, 0, Ahead));
            yield return Standing("PunchOutOfReach", 4f, time => Acting(time, ProceduralAction.Swing, 0, new Vector3(0.1f, 1.3f, 0.8f)));
            // Heavier than any weapon there is, on a wall: the kick back up the arm is quick, never a snap.
            yield return Standing("PunchOnWall", 4f, time => Landing(time, ArmHoldPose.Default, Ahead));
            yield return Standing("ChopOnWall", 4f, time => Landing(time, ArmHoldPose.Weapon, Ahead));
            yield return Standing("PunchAtNothing", 4f, time => Missing(time, ArmHoldPose.Default));
            yield return Standing("ChopAtNothing", 4f, time => Missing(time, ArmHoldPose.Weapon));
            Script stops = Standing("RunAndStop", 6f, _ => default);
            stops.Run = true;
            stops.Input = time => time % 1.5f < 0.9f ? Vector2.up : Vector2.zero;
            yield return stops;
            Script chops = Walking("ChopOnWallWalking", false, null);
            Vector3 walked = default;
            chops.Roots = position => walked = position;
            chops.CombatAt = time => Landing(time, ArmHoldPose.Weapon, walked + Ahead);
            yield return chops;
            yield return Standing("Pickup", 4f, time => Acting(time, ProceduralAction.Interact, InteractionAnimation.Reach, new Vector3(0.2f, 1.1f, 0.45f)));
            yield return Standing("Shove", 4f, time => Acting(time, ProceduralAction.Interact, InteractionAnimation.Shove, Ahead));
            yield return Standing("FloorPickup", 5f, time =>
                Acting(time, ProceduralAction.Interact, InteractionAnimation.FloorPickup, new Vector3(0.2f, 0.05f, 0.45f)));
            // Where the owner's log has them (2026-12-24): the arm runs out on the way, and the torso leans for the rest.
            yield return Standing("ReachFar", 4f, time => Acting(time, ProceduralAction.Interact, InteractionAnimation.Reach, new Vector3(0.3f, 0.8f, 1f)));
            yield return Standing("ReachFarAcross", 4f, time => Acting(time, ProceduralAction.Interact, InteractionAnimation.Reach, new Vector3(-0.7f, 0.9f, 0.7f)));
            yield return Standing("ReachFarBehind", 4f, time => Acting(time, ProceduralAction.Interact, InteractionAnimation.Reach, new Vector3(0.8f, 0.8f, -0.3f)));
            foreach (bool run in new[] { false, true })
            {
                Script places = Walking(run ? "PlaceRunning" : "PlaceWalking", run, null);
                places.CombatAt = PlacingInStride(places, 0.9f, InteractionAnimation.Reach);
                yield return places;
                // On the floor: the standing reach, landing when the server lands the bend.
                Script low = Walking(run ? "PlaceOnFloorRunning" : "PlaceOnFloorWalking", run, null);
                low.CombatAt = PlacingInStride(low, 0.05f, InteractionAnimation.FloorPutDown);
                yield return low;
            }

            // Setting off out of a floor bend, at its lowest.
            Script leaves = Standing("WalkOutOfBend", 4f, time =>
                Acting(Mathf.Min(time, 2f), ProceduralAction.Interact, InteractionAnimation.FloorPutDown, new Vector3(0.2f, 0.05f, 0.45f)));
            leaves.Input = time => time > 1.35f ? Vector2.up : Vector2.zero;
            yield return leaves;
            // Off the deck and back at every part of a step: the cycles don't line up.
            yield return Walking("FloatOffWalking", false, time => time % 0.93f > 0.45f);
            yield return Walking("FloatOffRunning", true, time => time % 0.93f > 0.45f);
            Script rises = Standing("FloatOffStanding", 3f, _ => default);
            rises.FloatsAt = time => time % 0.5f > 0.25f;
            yield return rises;
            yield return Standing("ThrowOverPunch", 4f, time => Interrupted(time, ProceduralAction.Swing, ProceduralAction.Throw));
            yield return Standing("PunchOverThrow", 4f, time => Interrupted(time, ProceduralAction.Throw, ProceduralAction.Swing));
        }

        private static Script Walking(string name, bool run, Func<float, bool> floatsAt) =>
            new() { Name = name, Seconds = 4f, Input = _ => Vector2.up, Run = run, FloatsAt = floatsAt };

        private static Script Standing(string name, float seconds, Func<float, ProceduralCombatState> combat) =>
            new() { Name = name, Seconds = seconds, CombatAt = combat };

        /// <summary>Harm with an empty hand, or not.</summary>
        private static ProceduralCombatState Aiming(bool aims, Vector3 target) => new()
        {
            Mode = HumanoidCombatMode.Peaceful,
            FollowsAim = aims,
            HasAimPoint = aims,
            AimPoint = target,
            ArmHold = ArmHoldPose.Default,
        };

        /// <summary>
        /// A place every second and a half at a spot ahead of the walking body as it clicks, <paramref name="height"/> up, which it
        /// then walks past. A <paramref name="clip"/> for the floor plays the standing reach, as the game's body does.
        /// </summary>
        private static Func<float, ProceduralCombatState> PlacingInStride(Script script, float height, int clip)
        {
            Vector3 spot = default;
            Vector3 root = default;
            int last = -1;
            script.Roots = position => root = position;
            return time =>
            {
                ProceduralCombatState state = Acting(time, ProceduralAction.Interact, InteractionAnimation.Reach, spot);
                if (state.ActionSequence != last)
                {
                    last = state.ActionSequence;
                    spot = root + new Vector3(0.35f, height, 0.9f);
                }

                state.ActionTarget = spot;
                state.ActionWindup = InteractionAnimation.ContactSeconds(clip);
                return state;
            };
        }

        /// <summary>One action a second and a half, from the first second on.</summary>
        private static ProceduralCombatState Acting(float time, ProceduralAction action, int variant, Vector3 target)
        {
            ProceduralCombatState state = Aiming(false, target);
            state.Action = action;
            state.ActionVariant = (byte)variant;
            state.ActionSequence = (byte)Mathf.Max(0, Mathf.FloorToInt((time + 0.5f) / 1.5f));
            state.ActionWindup = action == ProceduralAction.Swing ? MeleeWeaponProfile.Fists.WindupSeconds : 0f;
            state.HasActionTarget = true;
            state.ActionTarget = target;
            state.Contact = new SwingContact(target, StruckKind.Nothing);
            return state;
        }

        /// <summary>A heavy swing a second and a half that lands on something solid.</summary>
        private static ProceduralCombatState Landing(float time, ArmHoldPose hold, Vector3 target)
        {
            ProceduralCombatState state = Acting(time, ProceduralAction.Swing, 0, target);
            state.ArmHold = hold;
            state.ActionWindup = hold == ArmHoldPose.Default ? MeleeWeaponProfile.Fists.WindupSeconds : MeleeWeaponProfile.Crowbar.WindupSeconds;
            state.Contact = new SwingContact(target, StruckKind.Solid);
            state.StrikeHeft = 1.5f;
            return state;
        }

        /// <summary>The same swing at the air.</summary>
        private static ProceduralCombatState Missing(float time, ArmHoldPose hold)
        {
            ProceduralCombatState state = Landing(time, hold, Ahead);
            state.Contact = default;
            state.HasActionTarget = false;
            return state;
        }

        /// <summary>At one second <paramref name="first"/>, and <paramref name="then"/> 0.2 s into it.</summary>
        private static ProceduralCombatState Interrupted(float time, ProceduralAction first, ProceduralAction then)
        {
            ProceduralCombatState state = Acting(0f, time < 1.2f ? first : then, 0, Ahead);
            state.ActionSequence = (byte)(time < 1f ? 0 : time < 1.2f ? 1 : 2);
            return state;
        }
    }
}
