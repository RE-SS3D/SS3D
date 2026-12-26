using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Entities.Humanoid.Driving;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid
{
    /// <summary>
    /// The cartoon slip (cleaning.md §3): a short knockdown that throws the feet out forward and up while the head goes
    /// back, so the body flips onto its back with a moment of air under it, instead of toppling the way a hit does. The
    /// server runs the ragdoll's physics and floors the body at once, so it throws the bones right after the knockdown;
    /// clients see the pose it makes through the body's timeline. No two slips look alike: each one picks a
    /// <see cref="SlipStyle"/>, and the arms flail at random. Kept off <see cref="Ragdoll"/>, which is over the class size
    /// cap. The launch lands on top of <see cref="KnockdownPush"/>, which <see cref="Ragdoll.ServerKnockdown"/> has already
    /// applied: the body's movement carried on, the same on every bone (about 3 m/s at a run). That carries the body
    /// further but doesn't change the turn, which comes from the legs and head going opposite ways and the spin on the hips.
    /// </summary>
    public static class SlipLaunch
    {
        /// <summary>The knockdown, inside combat.md §5's 2–3 s range.</summary>
        public const float MinSeconds = 2.1f;
        public const float MaxSeconds = 2.9f;

        /// <summary>The range of an ordinary slip's strength, and the rarer huge one that sends the body flying.</summary>
        public const float MinStrength = 0.85f;
        public const float MaxStrength = 1.2f;
        public const float BigStrength = 1.45f;
        public const float BigChance = 0.12f;

        /// <summary>How far (degrees) the feet can go off the line the body was moving along, left or right.</summary>
        public const float MaxVeer = 35f;

        /// <summary>Spin (rad/s) about the line of travel, either way: the body lands on a side or corkscrews.</summary>
        public const float MaxRoll = 5f;

        /// <summary>The backward flip's range, as a share of <see cref="HipsSpin"/>.</summary>
        public const float MinFlip = 0.7f;
        public const float MaxFlip = 1.4f;

        /// <summary>Random velocity change (m/s) on each part above the hips: the arms and head flail.</summary>
        public const float Flail = 1.2f;

        /// <summary>Velocity change (m/s) of the legs: forward, the way the body was going, and up.</summary>
        public const float LegsForward = 3.5f;
        public const float LegsUp = 5f;

        /// <summary>The hips leave the floor too, so the whole body hangs in the air for a moment.</summary>
        public const float HipsForward = 1.5f;
        public const float HipsUp = 3.2f;

        /// <summary>The upper body goes back against the motion: with the legs going forward, the body flips onto its back.</summary>
        public const float UpperBack = 1.5f;
        public const float UpperUp = 1.8f;

        /// <summary>Backward spin of the hips, rad/s, about the body's right.</summary>
        public const float HipsSpin = 8f;

        /// <summary>Parts within this height of the hips (m) count as the hips' level, neither legs nor upper body.</summary>
        private const float HipsBand = 0.1f;

        /// <summary>Whether a slip can floor this body now: standing, alive, up, and on a floor (no slipping in zero-g).</summary>
        public static bool CanSlip(Ragdoll ragdoll) =>
            ragdoll != null
            && ragdoll.Presentation == BodyPresentationState.Locomotion
            && !ragdoll.IsGettingUp
            && HumanoidSpaceSupport.GetSupportAt(ragdoll.transform.position) != HumanoidSupportState.Unsupported;

        /// <summary>
        /// Server: knocks the body down and throws its feet out along <paramref name="forward"/> (the way it was moving),
        /// in a random style. False when it can't slip now (<see cref="CanSlip"/>).
        /// </summary>
        public static bool ServerSlip(Ragdoll ragdoll, Vector3 forward) => ServerSlip(ragdoll, forward, PickStyle());

        public static bool ServerSlip(Ragdoll ragdoll, Vector3 forward, SlipStyle style)
        {
            if (ragdoll == null || !ragdoll.IsServerInitialized || !CanSlip(ragdoll))
            {
                return false;
            }

            // Off a vehicle the feet go to its side or back, never over it. Asked first: the knockdown lets go of the seat.
            if (VehicleFall.TryGetAhead(ragdoll.gameObject, out Vector3 ahead))
            {
                forward = VehicleFall.Off(forward, ahead);
            }

            ragdoll.ServerKnockdown(style.Seconds);
            if (!ragdoll.IsKnockedDown)
            {
                return false;
            }

            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f)
            {
                forward = ragdoll.transform.forward;
            }

            RagdollPart[] parts = ragdoll.GetComponentsInChildren<RagdollPart>();
            Transform[] bones = new Transform[parts.Length];
            Transform hips = null;
            for (int i = 0; i < parts.Length; i++)
            {
                bones[i] = parts[i].transform;
                // The hips are the ragdoll's root bone: the one whose parent is no part.
                if (hips == null && parts[i].transform.parent.GetComponent<RagdollPart>() == null)
                {
                    hips = bones[i];
                }
            }

            Apply(bones, hips, forward, true, style);
            return true;
        }

        /// <summary>A random slip style.</summary>
        public static SlipStyle PickStyle() =>
            PickStyle(Random.value, Random.value, Random.value, Random.value, Random.value);

        /// <summary>The slip style for five samples in [0, 1]: strength (the top <see cref="BigChance"/> is a huge one),
        /// veer, roll, flip and seconds down.</summary>
        public static SlipStyle PickStyle(float strength, float veer, float roll, float flip, float seconds)
        {
            float ordinary = 1f - BigChance;
            bool big = strength >= ordinary;
            return new SlipStyle(
                big ? BigStrength : Mathf.Lerp(MinStrength, MaxStrength, strength / ordinary),
                Mathf.Lerp(-MaxVeer, MaxVeer, veer),
                Mathf.Lerp(-MaxRoll, MaxRoll, roll),
                Mathf.Lerp(MinFlip, MaxFlip, flip),
                Mathf.Lerp(MinSeconds, MaxSeconds, seconds),
                big);
        }

        /// <param name="forward">Flat direction the body was moving in; the legs keep going that way.</param>
        /// <param name="lift">False without gravity under the body: lift there would carry it off the station's plane.</param>
        public static void Apply(Transform[] parts, Transform hips, Vector3 forward, bool lift, SlipStyle style)
        {
            if (parts == null)
            {
                return;
            }

            forward.y = 0f;
            if (forward.sqrMagnitude < 1e-4f)
            {
                return;
            }

            forward.Normalize();
            float up = lift ? 1f : 0f;
            float hipsHeight = hips != null ? hips.position.y : float.NegativeInfinity;
            foreach (Transform part in parts)
            {
                if (part == null || !part.TryGetComponent(out Rigidbody body) || body.isKinematic)
                {
                    continue;
                }

                Vector3 change = Change(part.position.y, hipsHeight, part == hips, forward, up, style);
                if (hips != null && part.position.y > hipsHeight + HipsBand)
                {
                    // The arms and head flail their own way each time; the legs keep the launch.
                    Vector3 flail = Random.insideUnitSphere * (Flail * style.Strength);
                    flail.y *= up;
                    change += flail;
                }

                body.AddForce(change, ForceMode.VelocityChange);
                if (part == hips)
                {
                    // Feet forward and head back is a turn about the body's left: -right in Unity's left-handed frame.
                    // The roll about the line of travel tips it onto a side.
                    Vector3 right = Vector3.Cross(Vector3.up, forward);
                    body.AddTorque(-right * (HipsSpin * style.Flip) + forward * style.Roll, ForceMode.VelocityChange);
                }
            }
        }

        /// <summary>The velocity change for one part at <paramref name="height"/>, with the hips at <paramref name="hipsHeight"/>,
        /// in a plain slip.</summary>
        public static Vector3 Change(float height, float hipsHeight, bool isHips, Vector3 forward, float up) =>
            Change(height, hipsHeight, isHips, forward, up, SlipStyle.Plain);

        /// <summary>The velocity change for one part, in <paramref name="style"/>: the legs veer off the line of travel while
        /// the head still goes back along it, so a veer twists the body as it goes over.</summary>
        public static Vector3 Change(float height, float hipsHeight, bool isHips, Vector3 forward, float up, SlipStyle style)
        {
            Vector3 change;
            if (isHips || Mathf.Abs(height - hipsHeight) <= HipsBand)
            {
                change = forward * HipsForward + Vector3.up * (HipsUp * up);
            }
            else if (height < hipsHeight)
            {
                Vector3 feet = Quaternion.AngleAxis(style.Veer, Vector3.up) * forward;
                change = feet * LegsForward + Vector3.up * (LegsUp * up);
            }
            else
            {
                change = -forward * UpperBack + Vector3.up * (UpperUp * up);
            }

            return change * style.Strength;
        }
    }

    /// <summary>How one slip goes (<see cref="SlipLaunch.PickStyle()"/>).</summary>
    public readonly struct SlipStyle
    {
        /// <summary>The launch as it was tuned: no veer, no roll.</summary>
        public static readonly SlipStyle Plain = new(1f, 0f, 0f, 1f, (SlipLaunch.MinSeconds + SlipLaunch.MaxSeconds) / 2f, false);

        /// <summary>Scales every throw.</summary>
        public readonly float Strength;

        /// <summary>Degrees the feet go off the line of travel; positive is to the right.</summary>
        public readonly float Veer;

        /// <summary>Spin (rad/s) about the line of travel.</summary>
        public readonly float Roll;

        /// <summary>Scales the backward flip.</summary>
        public readonly float Flip;

        /// <summary>How long the body stays down.</summary>
        public readonly float Seconds;

        /// <summary>A huge one: the body goes flying.</summary>
        public readonly bool Big;

        public SlipStyle(float strength, float veer, float roll, float flip, float seconds, bool big)
        {
            Strength = strength;
            Veer = veer;
            Roll = roll;
            Flip = flip;
            Seconds = seconds;
            Big = big;
        }
    }
}
