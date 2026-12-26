using UnityEngine;

namespace SS3D.Systems.Vehicles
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
        private const float MostOff = 50f;

        private const float ShiftStep = 0.07f;
        private const int ShiftSteps = 5;

        /// <summary>What a full shift, and a full turn from the heading, cost against an axis that is <see cref="MostOff"/> away.</summary>
        private const float ShiftCost = 0.3f;
        private const float TurnCost = 0.05f;

        /// <summary>Where along the way the keys point it must fit for that to be open, metres.</summary>
        private static readonly float[] Near = { 0.06f, 0.2f };

        /// <summary>Where along an axis it must fit: a wall alone fails the last, so it never turns off along nothing.</summary>
        private static readonly float[] Ahead = { -0.06f, 0.1f, 0.3f, 0.5f };

        private static readonly float[] TurnShares = { 1f, 0.5f, 0.25f };

        /// <summary>It fits a little further along <paramref name="toward"/>, pointing that way, or away from it <paramref name="back"/>.</summary>
        public static bool IsOpen(IVehicleRoom room, Vector3 position, float toward, bool back) =>
            Fits(room, position, toward, back, Near);

        /// <summary>
        /// The open axis to go along, <paramref name="toward"/>, and how far to its right it lies, <paramref name="shift"/>; false
        /// when there is none near where the <paramref name="keys"/> point.
        /// </summary>
        public static bool TryFind(IVehicleRoom room, Vector3 position, float yaw, float keys, bool back, out float toward, out float shift)
        {
            toward = 0f;
            shift = 0f;
            float best = float.MaxValue;
            for (int axis = 0; axis < 360; axis += 90)
            {
                float off = Mathf.Abs(Mathf.DeltaAngle(keys, axis));
                if (off > MostOff)
                {
                    continue;
                }

                float turn = Mathf.Abs(Mathf.DeltaAngle(yaw, Pointing(axis, back))) / 90f;
                Vector3 right = DriveRules.Heading(axis + 90f);
                for (int i = 0; i <= 2 * ShiftSteps; i++)
                {
                    int steps = (i + 1) / 2;
                    float cost = (off / MostOff) + (TurnCost * turn) + (ShiftCost * steps / ShiftSteps);
                    float side = (i % 2 == 1 ? steps : -steps) * ShiftStep;
                    if (cost < best && Fits(room, position + (right * side), axis, back, Ahead))
                    {
                        best = cost;
                        toward = axis;
                        shift = side;
                        break;
                    }
                }
            }

            return best < float.MaxValue;
        }

        /// <summary>
        /// One step of lining up: the new heading, and <paramref name="nudge"/>, the move that goes with it. Where it can't turn on
        /// the spot it turns less, or gives a little ground first.
        /// </summary>
        public static float LineUp(IVehicleRoom room, Vector3 position, float yaw, float toward, float shift, bool back, float turnRate, float deltaTime, out Vector3 nudge)
        {
            float most = ShiftSpeed * deltaTime;
            Vector3 side = DriveRules.Heading(toward + 90f) * Mathf.Clamp(shift, -most, most);
            Vector3 away = DriveRules.Heading(toward) * -most;
            foreach (float share in TurnShares)
            {
                float turned = DriveRules.Turn(yaw, Pointing(toward, back), turnRate * share * deltaTime);
                for (int i = 0; i < 4; i++)
                {
                    bool backs = i > 1;
                    nudge = (i % 2 == 0 ? side : Vector3.zero) + (backs ? away : Vector3.zero);
                    if (room.Clear(position + nudge, turned) || (!backs && DriveRules.MayStand(room, position, yaw, position + nudge, turned)))
                    {
                        return turned;
                    }
                }
            }

            nudge = side;
            return yaw;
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
