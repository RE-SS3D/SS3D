using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Driving
{
    /// <summary>
    /// How a vehicle finds its way through a doorway it meets off its middle or at an angle (cleaning.md §4a), pure so EditMode
    /// tests it. Walls run along the axes and so do the gaps between them, so when the way the keys point is shut close ahead it
    /// lines up with the nearest open axis, a little to one side if need be, and goes on along that. It only ever takes room
    /// that is free: the walls stop it as before.
    /// </summary>
    public static class WayRound
    {
        /// <summary>How fast it shifts sideways, or back to make room to turn, m/s.</summary>
        public const float ShiftSpeed = 0.8f;

        /// <summary>The furthest an axis may be from where the keys point, degrees.</summary>
        public const float MostOff = 50f;

        private const float ShiftStep = 0.07f;
        /// <summary>How many of those it looks to either side, and to the side the keys lean to, where the driver is headed anyway.</summary>
        private const int ShiftSteps = 5;
        private const int LeanSteps = 11;

        /// <summary>Keys less than this off an axis, degrees, don't lean.</summary>
        private const float LeastLean = 3f;

        /// <summary>What a full shift (<see cref="ShiftSteps"/>), and a quarter turn from the heading, cost against an axis that is <see cref="MostOff"/> away.</summary>
        private const float ShiftCost = 0.12f;
        private const float TurnCost = 0.05f;

        /// <summary>What a doorway saves over following a wall, so keys halfway between take the door; and how close its sides are, metres.</summary>
        private const float GapGain = 0.2f;
        private const float GapSide = 0.3f;

        /// <summary>
        /// Where along the way the keys point it must fit for that to be open, metres; and, once it goes along an axis, to leave
        /// it: further, or beside a corner it would turn off and back again every step.
        /// </summary>
        private static readonly float[] Near = { 0.06f, 0.2f };
        private static readonly float[] Far = { 0.06f, 0.2f, 0.4f, 0.6f, 0.8f, 1f };

        /// <summary>Where along an axis it must fit: a wall alone fails the last, so it never turns off along nothing.
        /// The first lets it be pressed against the wall already.</summary>
        private static readonly float[] Ahead = { -0.12f, 0.1f, 0.3f, 0.5f };

        /// <summary>How far it must be free to slide off toward the keys, metres.</summary>
        private static readonly float[] Off = { 0.1f, 0.3f };

        private static readonly float[] TurnShares = { 1f, 0.5f, 0.25f };

        /// <summary>How far it would give ground to get sideways past something, metres.</summary>
        private static readonly float[] BackOff = { 0.05f, 0.1f, 0.15f };

        /// <summary>It fits a little further along <paramref name="toward"/>, pointing that way, or away from it <paramref name="back"/>.
        /// <paramref name="far"/>: a good way further.</summary>
        public static bool IsOpen(IVehicleRoom room, Vector3 position, float toward, bool back, bool far) =>
            Fits(room, position, toward, back, far ? Far : Near);

        /// <summary>
        /// The keys point off whatever it stands against: there is room that way as it stands, before it turns, so it needs no
        /// doorway and doesn't follow the wall.
        /// </summary>
        public static bool PullsAway(IVehicleRoom room, Vector3 position, float yaw, float keys)
        {
            foreach (float distance in Off)
            {
                if (room == null || !room.Clear(position + (DriveRules.Heading(keys) * distance), yaw))
                {
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// Beside a wall it has no room to turn off it, for its back swings into the wall: it eases over toward the
        /// <paramref name="keys"/> until it has. Zero where there is no room that way either.
        /// </summary>
        public static Vector3 EaseOff(IVehicleRoom room, Vector3 position, float yaw, float keys, float deltaTime)
        {
            Vector3 along = DriveRules.Heading(keys);
            Vector3 move = along * (ShiftSpeed * deltaTime);
            return room != null && room.Clear(position + (along * Off[0]), yaw) && DriveRules.MayStand(room, position, yaw, position + move, yaw) ? move : Vector3.zero;
        }

        /// <summary>
        /// The open axis to go along, <paramref name="toward"/>, and how far to its right it lies, <paramref name="shift"/>; false
        /// when there is none within <paramref name="most"/> degrees of where the <paramref name="keys"/> point.
        /// </summary>
        public static bool TryFind(IVehicleRoom room, Vector3 position, float yaw, float keys, float most, bool back, out float toward, out float shift)
        {
            toward = 0f;
            shift = 0f;
            float best = float.MaxValue;
            for (int axis = 0; axis < 360; axis += 90)
            {
                float lean = Mathf.DeltaAngle(axis, keys);
                float off = Mathf.Abs(lean);
                if (off > most)
                {
                    continue;
                }

                float turn = Mathf.Abs(Mathf.DeltaAngle(yaw, Pointing(axis, back))) / 90f;
                Vector3 right = DriveRules.Heading(axis + 90f);
                for (int i = 0; i <= 2 * LeanSteps; i++)
                {
                    int steps = (i + 1) / 2;
                    bool toRight = i % 2 == 1;
                    if (steps > ShiftSteps && (off < LeastLean || toRight != lean > 0f))
                    {
                        continue;
                    }

                    float cost = (off / MostOff) + (TurnCost * turn) + (ShiftCost * steps / ShiftSteps);
                    float side = (toRight ? steps : -steps) * ShiftStep;
                    Vector3 at = position + (right * side);
                    if (cost - GapGain >= best || !Fits(room, at, axis, back, Ahead))
                    {
                        continue;
                    }

                    cost -= IsGap(room, at, axis, back) ? GapGain : 0f;
                    if (cost < best)
                    {
                        best = cost;
                        toward = axis;
                        shift = side;
                    }
                }
            }

            return best < float.MaxValue;
        }

        /// <summary>
        /// One step of lining up: the new heading, and <paramref name="nudge"/>, the move that goes with it. Where it can't turn on
        /// the spot it turns less; a corner caught behind a door's post, it backs off until it is free to go sideways.
        /// </summary>
        public static float LineUp(IVehicleRoom room, Vector3 position, float yaw, float toward, float shift, bool back, float turnRate, float deltaTime, out Vector3 nudge)
        {
            float pointing = Pointing(toward, back);
            float most = ShiftSpeed * deltaTime;
            Vector3 side = DriveRules.Heading(toward + 90f) * Mathf.Clamp(shift, -most, most);
            Vector3 away = -DriveRules.Heading(toward);
            nudge = side;
            if (TryTurn(room, position, yaw, pointing, turnRate * deltaTime, side, false, out float turned))
            {
                return turned;
            }

            nudge = Vector3.zero;
            if (Mathf.Abs(Mathf.DeltaAngle(yaw, pointing)) > 1f && TryTurn(room, position, yaw, pointing, turnRate * deltaTime, nudge, false, out turned))
            {
                return turned;
            }

            nudge = away * most;
            turned = DriveRules.Turn(yaw, pointing, turnRate * deltaTime);
            foreach (float distance in BackOff)
            {
                if (room.Clear(position + side + (away * distance), turned))
                {
                    return room.Clear(position + nudge, turned) ? turned : yaw;
                }
            }

            if (TryTurn(room, position, yaw, pointing, turnRate * deltaTime, nudge, true, out turned))
            {
                return turned;
            }

            nudge = Vector3.zero;
            return yaw;
        }

        /// <summary>The most of a turn it has room for after <paramref name="move"/>; <paramref name="clear"/>: only into free room.</summary>
        private static bool TryTurn(IVehicleRoom room, Vector3 position, float yaw, float pointing, float most, Vector3 move, bool clear, out float turned)
        {
            foreach (float share in TurnShares)
            {
                turned = DriveRules.Turn(yaw, pointing, most * share);
                if (room.Clear(position + move, turned) || (!clear && DriveRules.MayStand(room, position, yaw, position + move, turned)))
                {
                    return true;
                }
            }

            turned = yaw;
            return false;
        }

        /// <summary>It is shut a little to either side of <paramref name="at"/>: a doorway, not the length of a wall.</summary>
        private static bool IsGap(IVehicleRoom room, Vector3 at, float toward, bool back)
        {
            Vector3 beside = DriveRules.Heading(toward + 90f) * GapSide;
            at += DriveRules.Heading(toward) * Ahead[Ahead.Length - 1];
            return !room.Clear(at + beside, Pointing(toward, back)) && !room.Clear(at - beside, Pointing(toward, back));
        }

        private static float Pointing(float toward, bool back) => back ? toward + 180f : toward;

        private static bool Fits(IVehicleRoom room, Vector3 position, float toward, bool back, float[] distances)
        {
            Vector3 along = DriveRules.Heading(toward);
            foreach (float distance in distances)
            {
                if (!room.Clear(position + (along * distance), Pointing(toward, back)))
                {
                    return false;
                }
            }

            return true;
        }
    }
}
