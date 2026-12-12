using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The geometry of a <see cref="GaitGenerator"/> step: where the root will be when a foot lands, where a landing may go
    /// so the legs do not cross, and the path a swing takes past the other foot.
    /// </summary>
    internal static class FootLanding
    {
        /// <summary>How fast a swing changes its mind about passing on its own side, per second.</summary>
        private const float OwnSideRate = 8f;
        /// <summary>Furthest round the curve it is on the body is expected to go before a foot lands, degrees.</summary>
        private const float MaxPredictedTurn = 90f;
        /// <summary>
        /// The other foot nearer its hip spot than this along the floor, metres, its leg stands straight under the body: a path
        /// across it is the crossing bulge's (<see cref="BulgePast"/>), not the leg's.
        /// </summary>
        private const float MinLegLean = 0.1f;

        /// <summary>The spot beside the root a moving foot's landing is led from.</summary>
        public static Vector3 RestSpot(FootState foot, Vector3 rootPosition, float rootYaw, float halfWidth)
        {
            return rootPosition + (Quaternion.Euler(0f, rootYaw, 0f) * new Vector3(foot.Side * halfWidth, 0f, 0f));
        }

        /// <summary>
        /// How the root will be moving in <paramref name="seconds"/>, and where it will have gone (<paramref name="travel"/>).
        /// Knowing where the body means to go (the owner's input), its velocity eases toward that over
        /// <see cref="GaitSettings.IntentResponse"/>, as the movement's inertia turns it; otherwise it carries on round the
        /// curve it is on. Either way, on a zig-zag or a circle a foot lands where the body will be, not on a straight line
        /// from where it is now.
        /// </summary>
        public static Vector3 PredictTravel(GaitSettings settings, in GaitInput input, float seconds, out Vector3 travel)
        {
            Vector3 velocity = new(input.Velocity.x, 0f, input.Velocity.z);
            if (seconds <= 0f)
            {
                travel = Vector3.zero;
                return velocity;
            }

            if (input.HasIntent)
            {
                Vector3 intended = new(input.IntendedVelocity.x, 0f, input.IntendedVelocity.z);
                float response = Mathf.Max(0.01f, settings.IntentResponse);
                float left = Mathf.Exp(-seconds / response);
                travel = (intended * seconds) + ((velocity - intended) * (response * (1f - left)));
                return intended + ((velocity - intended) * left);
            }

            float turn = Mathf.Clamp(input.VelocityTurnRate * seconds, -MaxPredictedTurn, MaxPredictedTurn);
            if (Mathf.Abs(turn) < 1f)
            {
                travel = velocity * seconds;
                return velocity;
            }

            // Round an arc: ahead by sin, to the side it turns toward by 1 - cos, at radius speed / turn rate.
            float radians = turn * Mathf.Deg2Rad;
            float rate = radians / seconds;
            Vector3 side = Vector3.Cross(Vector3.up, velocity);
            travel = (velocity * (Mathf.Sin(radians) / rate)) + (side * ((1f - Mathf.Cos(radians)) / rate));
            return Quaternion.AngleAxis(turn, Vector3.up) * velocity;
        }

        /// <summary>
        /// Keeps the landing on its own side of the other foot, so a side step does not cross the legs. When that would
        /// pull the step back too far (fast strafing, or a body turned round so the other foot is on this one's side),
        /// the foot crosses over instead, landing clear in front of or behind the other foot, whichever way it was going.
        /// </summary>
        public static Vector3 KeepFeetApart(GaitSettings settings, FootState foot, FootState other, Vector3 point, Vector3 frameOrigin,
            float frameYaw, float maxPull)
        {
            Quaternion frame = Quaternion.Euler(0f, frameYaw, 0f);
            Quaternion inverse = Quaternion.Inverse(frame);
            Vector3 local = inverse * (point - frameOrigin);
            Vector3 otherLocal = inverse * (other.Point - frameOrigin);
            float shortfall = settings.MinFootGap - (foot.Side * (local.x - otherLocal.x));
            if (shortfall <= 0f)
            {
                return point;
            }

            if (shortfall <= maxPull)
            {
                local.x += foot.Side * shortfall;
            }
            else
            {
                float clearance = settings.CrossOverClearance;
                local.z = local.z >= otherLocal.z ? Mathf.Max(local.z, otherLocal.z + clearance) : Mathf.Min(local.z, otherLocal.z - clearance);
            }

            return frameOrigin + (frame * local);
        }

        /// <summary>
        /// A swing that lands on its own side of the other foot also passes it on its own side: while it is beside the other
        /// foot (fore and aft) it is held up to <see cref="GaitSettings.SwingClearance"/> further to its own side, fading in
        /// and out with the swing so it leaves and lands where it planned. The hold changes no faster than
        /// <see cref="GaitSettings.SwingClearanceRate"/>. A swing that crosses over is left to its bulge.
        /// </summary>
        public static Vector3 KeepSwingClear(GaitSettings settings, FootState foot, FootState other, Vector3 point, Vector3 landing, float t,
            float rootYaw, float dt)
        {
            Quaternion frame = Quaternion.Euler(0f, rootYaw, 0f);
            Vector3 right = frame * Vector3.right;
            Vector3 forward = frame * Vector3.forward;
            // How surely it lands on its own side: 0 for a crossing (or level) landing, 1 from 5 cm out. Eased, or a landing
            // that changes sides mid-swing jumps the foot across.
            float ownSide = Mathf.InverseLerp(0f, 0.05f, foot.Side * Vector3.Dot(landing - other.Point, right));
            foot.SwingOwnSide = foot.SwingOwnSide < 0f ? ownSide : Mathf.MoveTowards(foot.SwingOwnSide, ownSide, OwnSideRate * dt);
            ownSide = foot.SwingOwnSide;
            Vector3 fromOther = point - other.Point;
            // Capped: a foot far across the other is not dragged the whole way round.
            float shortfall = Mathf.Clamp(settings.SwingClearance - (foot.Side * Vector3.Dot(fromOther, right)), 0f, settings.SwingClearance);
            float beside = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.35f, Mathf.Abs(Vector3.Dot(fromOther, forward))));
            // Eased: a fast swing passes from clear of the other foot to beside it within a frame or two.
            foot.SwingClear = Mathf.MoveTowards(foot.SwingClear, shortfall * beside * ownSide, settings.SwingClearanceRate * dt);
            return point + (right * (foot.Side * foot.SwingClear * Mathf.Sin(t * Mathf.PI)));
        }

        /// <summary>
        /// How a swing bows on its way to <paramref name="target"/>: round the end of the other leg when its path would cross it
        /// (<see cref="BulgeRoundLeg"/>), otherwise round the other foot when it crosses over (<see cref="BulgePast"/>).
        /// <paramref name="recentRun"/> is the recent top of <paramref name="runBlend"/>. World offset at mid-swing.
        /// </summary>
        public static Vector3 Bulge(GaitSettings settings, FootState foot, FootState other, Vector3 target, Vector3 landingRoot, float landingYaw,
            in GaitInput input, float runBlend, float recentRun)
        {
            Vector3 past = BulgePast(settings, foot, other, target, landingRoot, landingYaw);
            // The bow round the other leg is a running catch-up's (hard stops and 180s at a run, so from the recent run, not this
            // tick's speed). Walking turns and strafes keep the crossing bulge: the bow's quick sideways start and finish brought
            // their shins together (locomotion metrics).
            float running = Mathf.InverseLerp(0.05f, 0.3f, recentRun);
            if (running <= 0f)
            {
                return past;
            }

            float halfWidth = Mathf.Lerp(settings.WalkHalfWidth, settings.RunHalfWidth, runBlend);
            Vector3 ownHip = RestSpot(foot, input.RootPosition, input.RootYaw, halfWidth);
            Vector3 otherHip = RestSpot(other, input.RootPosition, input.RootYaw, halfWidth);
            float t = Mathf.Clamp01(foot.SwingElapsed / Mathf.Max(0.05f, foot.SwingDuration));
            Vector3 roundLeg = BulgeRoundLeg(settings, foot, other, target, ownHip, otherHip, t * t * (3f - (2f * t)));
            return roundLeg != Vector3.zero ? Vector3.Lerp(past, roundLeg, running) : past;
        }

        /// <summary>
        /// A swing whose path would cross the other leg (along the floor, from under its hip out to its foot) bows round the end
        /// of it instead, <see cref="GaitSettings.SwingPassClearance"/> beyond the other foot: the outer arc a running foot
        /// takes catching up after a turn back, where a straight path sweeps one leg through the other (the owner,
        /// 2026-12-08). A leg that lifts crossed over the other goes round behind its hip instead. Zero when the path passes
        /// clear of it, or once the foot's straight path
        /// (<paramref name="travelled"/>, the share of it behind the foot) is that clearance past the leg. World offset at
        /// mid-swing.
        /// </summary>
        private static Vector3 BulgeRoundLeg(GaitSettings settings, FootState foot, FootState other, Vector3 target, Vector3 ownHip,
            Vector3 otherHip, float travelled)
        {
            Vector3 start = Flat(foot.SwingFromPoint);
            Vector3 path = Flat(target) - start;
            Vector3 hip = Flat(otherHip);
            Vector3 leg = Flat(other.Point) - hip;
            float length = leg.magnitude;
            float across = Cross(path, leg);
            if (length < MinLegLean || Mathf.Abs(across) < 1e-6f)
            {
                return Vector3.zero;
            }

            // Where the path meets the leg's line: this far along the path, and along the leg from its hip (1 at the foot).
            Vector3 toHip = hip - start;
            float along = Cross(toHip, leg) / across;
            float up = Cross(toHip, path) / across;
            float beyond = (up - 1f) * length;
            float clearance = settings.SwingPassClearance;
            if (along <= 0f || along >= 1f || up < 0f || beyond >= clearance)
            {
                return Vector3.zero;
            }

            // Past the leg, the bow lets go only once the straight path is clear of it: the bow runs along the leg, so letting go
            // any sooner slides the foot back along it, close beside it.
            if ((travelled - along) * Mathf.Abs(across) / length >= clearance)
            {
                return Vector3.zero;
            }

            // A leg that lifts crossed over the other (its hip on one side of the other leg, its foot on the other, as at the turn
            // into a sideways run) goes round behind the hip: round the foot its shin would slide along the planted one. Chosen
            // once a swing, so the bow never flips sides as the body moves.
            if (foot.SwingRoundEnd == 0f)
            {
                foot.SwingRoundEnd = Cross(leg, Flat(ownHip) - hip) * Cross(leg, start - hip) < 0f ? -1f : 1f;
            }

            float way = foot.SwingRoundEnd < 0f ? -(clearance + (up * length)) : clearance - beyond;

            // The bulge peaks at mid-swing: scale it up when the path meets the leg early or late.
            float swing = InverseSmoothStep(along);
            float cap = 2f * settings.CrossOverClearance;
            float bulge = Mathf.Clamp(way / Mathf.Max(0.5f, Mathf.Sin(swing * Mathf.PI)), -cap, cap);
            return leg / length * bulge;
        }

        /// <summary>The swing's time at which a smoothstep-eased path is <paramref name="share"/> of the way along.</summary>
        private static float InverseSmoothStep(float share)
        {
            return 0.5f - Mathf.Sin(Mathf.Asin(Mathf.Clamp(1f - (2f * share), -1f, 1f)) / 3f);
        }

        private static Vector3 Flat(Vector3 point) => new(point.x, 0f, point.z);

        /// <summary>The upward component of the cross product of two flat vectors.</summary>
        private static float Cross(Vector3 a, Vector3 b) => (a.x * b.z) - (a.z * b.x);

        /// <summary>
        /// A swing that passes the other foot (starts on one side of it and lands on the other) bows round it, in front or
        /// behind, whichever side its path already passes on, by as much as it needs to clear it. World offset at mid-swing.
        /// </summary>
        private static Vector3 BulgePast(GaitSettings settings, FootState foot, FootState other, Vector3 target, Vector3 frameOrigin, float frameYaw)
        {
            Quaternion frame = Quaternion.Euler(0f, frameYaw, 0f);
            Quaternion inverse = Quaternion.Inverse(frame);
            Vector3 start = inverse * (foot.SwingFromPoint - frameOrigin);
            Vector3 end = inverse * (target - frameOrigin);
            Vector3 otherLocal = inverse * (other.Point - frameOrigin);
            float startSide = start.x - otherLocal.x;
            float endSide = end.x - otherLocal.x;
            if (startSide * endSide >= 0f)
            {
                return Vector3.zero;
            }

            // Where along the path it passes the other foot, and how far in front of (or behind) it that is.
            float u = startSide / (startSide - endSide);
            float along = Mathf.Lerp(start.z, end.z, u) - otherLocal.z;
            float need = settings.CrossOverClearance - Mathf.Abs(along);
            if (need <= 0f)
            {
                return Vector3.zero;
            }

            // The bulge peaks at mid-swing; scale it up when the path passes the other foot early or late.
            float bulge = Mathf.Min(need / Mathf.Max(0.5f, Mathf.Sin(u * Mathf.PI)), 2f * settings.CrossOverClearance);
            return frame * new Vector3(0f, 0f, along >= 0f ? bulge : -bulge);
        }
    }
}
