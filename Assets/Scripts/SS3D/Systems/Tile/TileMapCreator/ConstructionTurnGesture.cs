using UnityEngine;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// Click and drag turns what is being placed off the grid (items, and furniture or machines that stand alone): the
    /// turn starts as soon as the cursor leaves a small circle round the click, with no wait. Letting go places it facing
    /// the way the cursor points from the click. Such furniture goes down one at a time, so a drag never lays a line of it.
    /// </summary>
    internal sealed class ConstructionTurnGesture
    {
        private const float StartRadius = 0.25f;
        private const float SnapDegrees = 15f;

        private bool _watching;
        private bool _turning;
        private Vector3 _press;

        /// <summary>A press is being watched or turned: the ghost stays where the click put it.</summary>
        public bool IsActive => _watching;

        /// <summary>Degrees the ghost faces (0 = north, clockwise).</summary>
        public float Heading { get; private set; }

        /// <summary>The click went down at <paramref name="press"/> with <paramref name="ghost"/> facing its way.</summary>
        public void Watch(ConstructionHologram ghost, Vector3 press)
        {
            _press = new Vector3(press.x, 0f, press.z);
            // Until the cursor points somewhere, the ghost keeps the way it faced.
            Heading = TileHelper.GetRotationAngle(ghost.Direction) + ghost.YawOffset;
            _watching = true;
            _turning = false;
        }

        /// <summary>Follows the held cursor; false until it leaves the circle round the click.</summary>
        public bool Track(Vector3 cursor, bool anyAngle)
        {
            if (!_watching)
                return false;

            Vector2 toCursor = new(cursor.x - _press.x, cursor.z - _press.z);
            if (toCursor.magnitude < StartRadius)
                return _turning;

            _turning = true;
            float heading = Mathf.Atan2(toCursor.x, toCursor.y) * Mathf.Rad2Deg;
            Heading = Mathf.Repeat(anyAngle ? heading : Mathf.Round(heading / SnapDegrees) * SnapDegrees, 360f);
            return true;
        }

        /// <summary>Stops watching; true when a turn was under way.</summary>
        public bool End()
        {
            bool turning = _turning;
            _watching = false;
            _turning = false;
            return turning;
        }
    }
}
