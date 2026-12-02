using UnityEngine;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// Click and hold turns what is being placed off the grid (items, furniture, machines). Items turn as soon as the
    /// cursor leaves a small circle round the click; furniture waits for a held beat still in its tile, since dragging
    /// out of the tile lays a line of copies. Letting go places it at the heading the cursor points from the click.
    /// </summary>
    internal sealed class ConstructionTurnGesture
    {
        private enum Phase
        {
            None,
            Waiting,
            Turning,
        }

        private const float HoldSeconds = 0.25f;
        private const float ItemRadius = 0.35f;
        private const float Deadzone = 0.3f;
        private const float SnapDegrees = 15f;

        private Phase _phase;
        private float _pressTime;
        private Vector2Int _pressTile;
        private Vector3 _anchor;
        private bool _item;

        /// <summary>A press is being watched or turned: the ghost stays where the click put it.</summary>
        public bool IsActive => _phase != Phase.None;

        /// <summary>Degrees the ghost faces (0 = north, clockwise).</summary>
        public float Heading { get; private set; }

        /// <summary>The click went down at <paramref name="anchor"/> with <paramref name="ghost"/> facing its way.</summary>
        public void Watch(ConstructionHologram ghost, Vector3 anchor, bool item)
        {
            _anchor = new Vector3(anchor.x, 0f, anchor.z);
            _pressTile = Tile(_anchor);
            _pressTime = Time.unscaledTime;
            _item = item;
            // Until the cursor points somewhere, the ghost keeps the way it faced.
            Heading = TileHelper.GetRotationAngle(ghost.Direction) + ghost.YawOffset;
            _phase = Phase.Waiting;
        }

        /// <summary>
        /// Follows the held cursor. False until the hold qualifies, and for good once it turns into a drag;
        /// <paramref name="started"/> is true on the frame the turn begins (the caller drops its drag then).
        /// </summary>
        public bool Track(Vector3 cursor, bool anyAngle, out bool started)
        {
            started = false;
            Vector2 toCursor = new(cursor.x - _anchor.x, cursor.z - _anchor.z);
            if (_phase == Phase.Waiting)
            {
                if (_item)
                {
                    if (toCursor.magnitude < ItemRadius)
                        return false;
                }
                else if (Tile(cursor) != _pressTile)
                {
                    // Out of the tile before the beat: it is a drag laying a line.
                    _phase = Phase.None;
                    return false;
                }
                else if (Time.unscaledTime - _pressTime < HoldSeconds)
                {
                    return false;
                }

                _phase = Phase.Turning;
                started = true;
            }

            if (_phase != Phase.Turning)
                return false;

            if (toCursor.magnitude >= Deadzone)
            {
                float heading = Mathf.Atan2(toCursor.x, toCursor.y) * Mathf.Rad2Deg;
                Heading = Mathf.Repeat(anyAngle ? heading : Mathf.Round(heading / SnapDegrees) * SnapDegrees, 360f);
            }

            return true;
        }

        /// <summary>Stops watching; true when a turn was under way.</summary>
        public bool End()
        {
            bool turning = _phase == Phase.Turning;
            _phase = Phase.None;
            return turning;
        }

        private static Vector2Int Tile(Vector3 world) => new(Mathf.RoundToInt(world.x), Mathf.RoundToInt(world.z));
    }
}
