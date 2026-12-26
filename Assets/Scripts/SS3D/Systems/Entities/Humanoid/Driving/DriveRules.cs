using System;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Driving
{
    /// <summary>What a vehicle's driving carries from one step to the next.</summary>
    public struct DriveState
    {
        /// <summary>Speed along the heading, m/s; below 0 it backs up.</summary>
        public float Speed;

        /// <summary>It had no room to turn, so it backs up the way the keys point (<see cref="ReverseYaw"/>).</summary>
        public bool Reversing;

        /// <summary>Where the keys pointed when it began to back up, degrees.</summary>
        public float ReverseYaw;

        /// <summary>It goes along <see cref="Axis"/> through a gap, until the way the keys point is open well past it (<see cref="WayRound"/>).</summary>
        public bool LinesUp;
        public float Axis;
    }

    /// <summary>One step's controls.</summary>
    public struct DriveInput
    {
        /// <summary>A move key is held, pointing along <see cref="Yaw"/>.</summary>
        public bool HasKeys;
        public float Yaw;
        public bool Brakes;
    }

    /// <summary>How a vehicle drives (<see cref="VehicleProfile"/>).</summary>
    [Serializable]
    public struct DriveSpec
    {
        [Tooltip("The fastest it goes, m/s.")]
        public float Speed;

        [Tooltip("How fast it turns, degrees a second.")]
        public float TurnRate;

        [Tooltip("How fast it speeds up, m/s squared.")]
        public float Acceleration;

        [Tooltip("How fast it slows with no key held, m/s squared.")]
        public float Coast;

        [Tooltip("How fast it slows with the run key held, m/s squared.")]
        public float Brake;

        [Tooltip("The share of its speed it backs up at.")]
        [Range(0f, 1f)]
        public float ReverseShare;
    }

    /// <summary>The room round a vehicle: how many of its checked spots stand in something fixed.</summary>
    public interface IVehicleRoom
    {
        int Blocked(Vector3 position, float yaw);

        /// <summary>None of those does, nor the vehicle's own circle, which only its move stops otherwise.</summary>
        bool Clear(Vector3 position, float yaw);
    }

    /// <summary>
    /// How a vehicle drives (cleaning.md §4a), pure so EditMode tests it. It swings toward the way the keys point and goes where
    /// it points, slower the further it still has to turn. Off the middle of a doorway or at an angle to it, it lines up with
    /// the gap (<see cref="WayRound"/>). Where it has no room to turn round it backs up, and goes on backing
    /// up until the keys are let go or point elsewhere, so it doesn't waver between the two beside a wall. /tg/ steps a
    /// vehicle any way at once (<c>riding_vehicle.dm</c> <c>handle_ride</c>).
    /// </summary>
    public static class DriveRules
    {
        /// <summary>Only keys pointing further than this from the heading back it up, degrees: less, and it noses round.</summary>
        public const float ReverseFrom = 100f;

        /// <summary>Keys pointing further than this from where they did when it began to back up end that, degrees.</summary>
        public const float ReverseHold = 45f;

        /// <summary>Slower than this it counts as stopped, m/s: the run key gets the rider off.</summary>
        public const float StoppedSpeed = 0.3f;

        /// <summary>Seconds between two lines that it has no key (/tg/ <c>message_cooldown</c>).</summary>
        public const float KeyLineSeconds = 5f;

        /// <summary>
        /// One step from <paramref name="yaw"/>: returns the new heading and sets <see cref="DriveState.Speed"/>. The caller moves
        /// it by <see cref="Velocity"/> and the <paramref name="nudge"/> that lines it up with a gap, then calls <see cref="Settle"/>.
        /// </summary>
        public static float Step(ref DriveState state, float yaw, Vector3 position, in DriveInput input, in DriveSpec spec, IVehicleRoom room, float deltaTime, out Vector3 nudge)
        {
            nudge = Vector3.zero;
            if (!input.HasKeys || input.Brakes)
            {
                state.Reversing = false;
                state.LinesUp = false;
                state.Speed = Mathf.MoveTowards(state.Speed, 0f, (input.Brakes ? spec.Brake : spec.Coast) * deltaTime);
                return yaw;
            }

            if (state.Reversing && Mathf.Abs(Mathf.DeltaAngle(state.ReverseYaw, input.Yaw)) > ReverseHold)
            {
                state.Reversing = false;
            }

            float goal = input.Yaw;
            bool pullsAway = !state.LinesUp && WayRound.PullsAway(room, position, yaw, input.Yaw);
            if (!state.Reversing)
            {
                float turned = Turn(yaw, input.Yaw, spec.TurnRate * deltaTime);
                bool fits = MayStand(room, position, yaw, position, turned);
                bool behind = Mathf.Abs(Mathf.DeltaAngle(yaw, input.Yaw)) > ReverseFrom;
                if (behind || pullsAway || !TryLineUp(ref state, room, position, ref yaw, ref goal, fits, false, spec, deltaTime, out nudge))
                {
                    yaw = fits ? turned : yaw;
                    if (behind && !fits)
                    {
                        state.Reversing = true;
                        state.ReverseYaw = input.Yaw;
                    }
                    else if (!fits)
                    {
                        nudge = WayRound.EaseOff(room, position, yaw, input.Yaw, deltaTime);
                    }
                }
            }

            if (state.Reversing)
            {
                // Its back swings toward the keys, as far as it has room to.
                float turned = Turn(yaw, input.Yaw + 180f, spec.TurnRate * deltaTime);
                bool fits = MayStand(room, position, yaw, position, turned);
                if (pullsAway || !TryLineUp(ref state, room, position, ref yaw, ref goal, fits, true, spec, deltaTime, out nudge))
                {
                    yaw = fits ? turned : yaw;
                    nudge = fits ? Vector3.zero : WayRound.EaseOff(room, position, yaw, input.Yaw, deltaTime);
                }
            }

            float along = Mathf.Cos(Mathf.DeltaAngle(yaw, goal) * Mathf.Deg2Rad);
            float wanted = state.Reversing ? Mathf.Min(0f, along) * spec.Speed * spec.ReverseShare : Mathf.Max(0f, along) * spec.Speed;
            // Backing off a doorpost, it doesn't push on into it.
            wanted = Vector3.Dot(nudge, Heading(goal)) < -1e-4f ? 0f : wanted;
            bool slowing = Mathf.Abs(wanted) < Mathf.Abs(state.Speed) || wanted * state.Speed < 0f;
            state.Speed = Mathf.MoveTowards(state.Speed, wanted, (slowing ? spec.Coast : spec.Acceleration) * deltaTime);
            return yaw;
        }

        /// <summary>
        /// Lines it up with the gap near where <paramref name="goal"/> points, when that way is shut or it doesn't
        /// <paramref name="fits"/> turning to it; <paramref name="goal"/> is then the way through.
        /// </summary>
        private static bool TryLineUp(ref DriveState state, IVehicleRoom room, Vector3 position, ref float yaw, ref float goal, bool fits, bool back, in DriveSpec spec, float deltaTime, out Vector3 nudge)
        {
            nudge = Vector3.zero;
            // Along an axis already, only one no further from the keys takes its place.
            float most = state.LinesUp ? Mathf.Min(WayRound.MostOff, Mathf.Abs(Mathf.DeltaAngle(goal, state.Axis)) + 0.5f) : WayRound.MostOff;
            bool open = room == null || (fits && WayRound.IsOpen(room, position, goal, back, state.LinesUp));
            state.LinesUp = false;
            if (open || !WayRound.TryFind(room, position, yaw, goal, most, back, out float toward, out float shift))
            {
                return false;
            }

            state.LinesUp = true;
            state.Axis = toward;
            goal = toward;
            yaw = WayRound.LineUp(room, position, yaw, toward, shift, back, spec.TurnRate, deltaTime, out nudge);
            return true;
        }

        /// <summary>The way a yaw points along the floor.</summary>
        public static Vector3 Heading(float yaw) => new(Mathf.Sin(yaw * Mathf.Deg2Rad), 0f, Mathf.Cos(yaw * Mathf.Deg2Rad));

        /// <summary>The velocity of <paramref name="state"/> along <paramref name="yaw"/>, m/s.</summary>
        public static Vector3 Velocity(in DriveState state, float yaw) => Heading(yaw) * state.Speed;

        /// <summary>
        /// Someone standing within <paramref name="distance"/> stops it: <paramref name="velocity"/> without its part toward
        /// them. It never pushes them along.
        /// </summary>
        public static Vector3 StopAt(Vector3 velocity, Vector3 self, Vector3 other, float distance)
        {
            Vector3 toward = new(other.x - self.x, 0f, other.z - self.z);
            float apart = toward.magnitude;
            if (apart >= distance || apart < 0.001f)
            {
                return velocity;
            }

            toward /= apart;
            float closing = Vector3.Dot(velocity, toward);
            return closing > 0f ? velocity - (toward * closing) : velocity;
        }

        /// <summary>After the move: a wall or a person took what speed it didn't make.</summary>
        public static void Settle(ref DriveState state, Vector3 moved, float yaw, float deltaTime)
        {
            float made = Vector3.Dot(moved, Heading(yaw)) / Mathf.Max(deltaTime, 1e-5f);
            state.Speed = state.Speed >= 0f ? Mathf.Clamp(made, 0f, state.Speed) : Mathf.Clamp(made, state.Speed, 0f);
        }

        /// <summary>
        /// Whether it may go from one pose to another: nothing fixed is in the way of the new one, or no more than of the old, so
        /// one that already stands in something (a door shut on it) can still get out.
        /// </summary>
        public static bool MayStand(IVehicleRoom room, Vector3 from, float fromYaw, Vector3 to, float toYaw)
        {
            int blocked = room?.Blocked(to, toYaw) ?? 0;
            return blocked == 0 || blocked <= room.Blocked(from, fromYaw);
        }

        /// <summary>The run key gets the rider off only once it has all but stopped; until then it brakes.</summary>
        public static bool MayGetOff(float speed) => Mathf.Abs(speed) <= StoppedSpeed;

        /// <summary>
        /// The angle the turning wheel stands at, degrees, for a vehicle turning <paramref name="turnRate"/> degrees a second. A
        /// rear wheel swings the other way from the bars; the caller mirrors it.
        /// </summary>
        public static float SteerAngle(float turnRate, float fullRate, float fullAngle) =>
            fullRate <= 0f ? 0f : Mathf.Clamp(turnRate / fullRate, -1f, 1f) * fullAngle;

        internal static float Turn(float yaw, float toward, float most) =>
            Mathf.Repeat(yaw + Mathf.Clamp(Mathf.DeltaAngle(yaw, toward), -most, most), 360f);
    }
}
