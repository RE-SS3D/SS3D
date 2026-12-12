using SS3D.Systems.Combat;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The free hand in a pistol's reload, roughly: it comes to the magazine and takes it down out of the grip, dips to the belt for
    /// the next one and brings it up into the grip, then goes to the slide, pulls it back and lets go. The magazine and the slide are
    /// moved by <see cref="FirearmParts"/> on the gun's own timeline (<see cref="FirearmParts.ReloadProgress"/>); the hand is put on
    /// those parts where they are this frame, so it follows them. The arm is solved over the pose it already has, by a weight that
    /// ramps in and out, so a grip on the gun or a cupped support hand gives way and comes back. Presentation only.
    /// </summary>
    internal static class PistolReloadHand
    {
        /// <summary>Seconds the hand takes to come onto the gun at the start of a reload that was joined part of the way through.</summary>
        private const float ArriveSeconds = 0.15f;

        /// <summary>The share of the reload by which the hand is on the magazine.</summary>
        private const float OnMagazineShare = 0.1f;

        /// <summary>The share where the hand starts to let go, and where it is gone.</summary>
        private const float LeaveStartShare = 0.86f;

        private const float LeaveEndShare = 0.98f;

        /// <summary>The hand goes from the magazine to the slide between these shares.</summary>
        private const float ToSlideStartShare = ReloadMotion.SeatedShare;

        private const float ToSlideEndShare = 0.72f;

        /// <summary>The belt: out from the shoulder, below it, and ahead (metres), where the hand fetches the next magazine.</summary>
        private static readonly Vector3 Belt = new(0.1f, -0.5f, 0.12f);

        /// <summary>Poses the free hand for the wielded pistol's reload; false when there is none or no free hand for it.</summary>
        public static bool Pose(ProceduralFrame frame, Hands hands)
        {
            if (hands == null || frame.Combat.DualWield
                || !TwoHandedWeaponRules.TryGetWieldedRangedWeapon(hands, out Hand gunHand, out RangedWeaponItemExtension weapon)
                || !weapon.TryGetComponent(out FirearmParts parts))
            {
                return false;
            }

            float progress = parts.ReloadProgress;
            Transform magazine = parts.Magazine;
            Transform slide = parts.Slide;
            if (progress < 0f || magazine == null || slide == null)
            {
                return false;
            }

            bool gunLeft = gunHand.Side == HandSide.Left;
            Hand freeHand = TwoHandedWeaponRules.FindHand(hands, gunLeft ? HandSide.Right : HandSide.Left);
            if (freeHand == null || freeHand.Container == null || freeHand.ItemInHand != null)
            {
                return false;
            }

            float weight = Mathf.Min(
                ProceduralMath.SmoothStep(0f, OnMagazineShare, progress) * (1f - ProceduralMath.SmoothStep(LeaveStartShare, LeaveEndShare, progress)),
                ProceduralMath.SmoothStep(0f, ArriveSeconds, parts.ReloadElapsedSeconds));
            if (weight <= 0.001f)
            {
                return false;
            }

            ProceduralRig rig = frame.Rig;
            TwoBoneChain arm = gunLeft ? rig.ArmRight : rig.ArmLeft;
            HandAxes axes = gunLeft ? rig.HandAxesRight : rig.HandAxesLeft;
            float bodySide = gunLeft ? 1f : -1f;

            // The hand is on the gun's +X side when the gun is in the left hand (the free hand is the right), else on its -X side.
            float gunSide = gunLeft ? 1f : -1f;
            Transform item = weapon.transform;
            Vector3 onMagazine = magazine.TransformPoint(Mirrored(parts.MagazineGrip, gunSide));
            Vector3 onSlide = slide.TransformPoint(Mirrored(parts.SlideGrip, gunSide));
            float toSlide = ProceduralMath.SmoothStep(ToSlideStartShare, ToSlideEndShare, progress);
            Vector3 target = Vector3.Lerp(onMagazine, onSlide, toSlide);

            // While the old magazine is gone and the new one is not here: down to the belt and back to where it comes up.
            float fetch = Mathf.Sin(Mathf.PI * Mathf.Clamp01((progress - ReloadMotion.OutShare) / (ReloadMotion.InStartShare - ReloadMotion.OutShare)));
            if (fetch > 0f)
            {
                Vector3 belt = arm.Upper.position + (frame.Root.right * (bodySide * Belt.x)) + (Vector3.up * Belt.y) + (frame.Root.forward * Belt.z);
                target = Vector3.Lerp(target, belt, fetch);
            }

            arm.Solve(Vector3.Lerp(arm.End.position, target, weight), frame.ElbowPole(bodySide));
            if (axes.IsValid)
            {
                // Fingers up round the magazine's base, then forward over the slide's rear; the palm toward the gun.
                Vector3 fingersOnMagazine = new(0f, 1f, 0.35f);
                Vector3 fingersOnSlide = new(-gunSide * 0.3f, -0.1f, 1f);
                Vector3 fingers = item.TransformDirection(Vector3.Slerp(fingersOnMagazine.normalized, fingersOnSlide.normalized, toSlide));
                Vector3 palm = item.TransformDirection(new Vector3(-gunSide, 0f, 0f));
                Quaternion turn = axes.TurnToward(arm.End, fingers, palm);
                arm.End.rotation = Quaternion.Slerp(Quaternion.identity, turn, weight) * arm.End.rotation;
            }

            return true;
        }

        /// <summary>A point given for a hand on the +X side, as it is for a hand on the <paramref name="side"/> (+1 or -1) side.</summary>
        private static Vector3 Mirrored(Vector3 point, float side) => new(point.x * side, point.y, point.z);
    }
}
