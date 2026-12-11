using SS3D.Systems.Entities.Humanoid;
using UnityEngine;
using UnityEngine.InputSystem;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// The spot under the owner's cursor, as the owner's aims read it: a drop's (<see cref="DropAim"/>), the head's look
    /// (<see cref="HeadLookAim"/>) and a point's focus check (<see cref="PointAim"/>). <see cref="CursorSpotSends"/> says when
    /// the others are told. A new aim that follows the cursor uses these, not its own copy.
    /// </summary>
    public static class CursorSpot
    {
        /// <summary>
        /// The game has the player's input: the window is focused, or the input settings keep it without focus (tests and
        /// automation). An aim lets go when it is false, since a key released elsewhere is never heard.
        /// </summary>
        public static bool HasInputFocus =>
            UnityEngine.Application.isFocused || InputSystem.settings.backgroundBehavior == InputSettings.BackgroundBehavior.IgnoreFocus;

        /// <summary>
        /// The spot under the cursor for <paramref name="body"/>: what the camera ray hits first, or the floor where that is
        /// higher than <paramref name="maxHeightAboveFeet"/> (<see cref="ReadPoint"/>). False when there is nothing to read.
        /// </summary>
        public static bool TryRead(HumanoidController body, float maxHeightAboveFeet, out Vector3 point)
        {
            if (!body.TryGetCombatAimRay(out Ray ray, out point))
            {
                return false;
            }

            point = ReadPoint(ray, point, body.transform.position.y, maxHeightAboveFeet);
            return true;
        }

        /// <summary>
        /// The spot a cursor <paramref name="ray"/> that first hit <paramref name="hit"/> means: the hit itself, unless it is
        /// higher than <paramref name="maxHeightAboveFeet"/> above <paramref name="feetY"/>. A wall's top or a lintel says little
        /// about where to, so the ray's crossing of the floor stands in (and the hit, if the ray never reaches the floor).
        /// </summary>
        public static Vector3 ReadPoint(Ray ray, Vector3 hit, float feetY, float maxHeightAboveFeet)
        {
            if (hit.y <= feetY + maxHeightAboveFeet)
            {
                return hit;
            }

            Plane floor = new(Vector3.up, new Vector3(0f, feetY, 0f));
            return floor.Raycast(ray, out float distance) ? ray.GetPoint(distance) : hit;
        }
    }

    /// <summary>
    /// When an owner's aim tells the server where its cursor is: the first spot at once, then no more often than
    /// <see cref="Seconds"/> and only once the spot has moved <see cref="Moved"/>.
    /// </summary>
    public struct CursorSpotSends
    {
        /// <summary>The others hear of a new spot at most this often, seconds.</summary>
        public const float Seconds = 0.1f;

        /// <summary>A spot no further than this from the last one sent is not sent again, metres.</summary>
        public const float Moved = 0.1f;

        private Vector3 _sentPoint;
        private float _nextSend;

        /// <summary>A spot went out since the last <see cref="Reset"/>, so the others have an aim to be told the end of.</summary>
        public bool HasSent { get; private set; }

        /// <summary>Whether <paramref name="point"/> goes out at <paramref name="now"/>; if so it counts as sent.</summary>
        public bool TrySend(Vector3 point, float now)
        {
            if (HasSent && (now < _nextSend || (point - _sentPoint).sqrMagnitude <= Moved * Moved))
            {
                return false;
            }

            HasSent = true;
            _sentPoint = point;
            _nextSend = now + Seconds;
            return true;
        }

        /// <summary>The aim ended: the next spot is a first one again.</summary>
        public void Reset() => this = default;
    }
}
