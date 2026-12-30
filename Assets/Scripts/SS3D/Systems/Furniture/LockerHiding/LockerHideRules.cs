using SS3D.Systems.Entities.Humanoid;
using UnityEngine;

namespace SS3D.Systems.Furniture.LockerHiding
{
    /// <summary>What keeps the door of a shut locker from opening for whoever is inside.</summary>
    public enum LockerBar
    {
        None,
        Locked,
        Wrapped,
        InPipe,
    }

    /// <summary>What becomes of someone shoved against a locker.</summary>
    public enum LockerShove
    {
        /// <summary>Knocked down against it, as against any furniture.</summary>
        KnockDown,

        /// <summary>In it, with the door shut on them.</summary>
        GoesIn,

        /// <summary>The shut door flies open and they fall before it.</summary>
        BurstsOpen,
    }

    /// <summary>
    /// The numbers and rules of people in lockers (design inventory-storage.md §8, /tg/ <c>closets.dm</c>), kept apart from
    /// <see cref="LockerOccupants"/> so EditMode can test them.
    /// </summary>
    public static class LockerHideRules
    {
        /// <summary>/tg/ <c>mob_storage_capacity = 3</c>.</summary>
        public const int Room = 3;

        /// <summary>Half of the tile a locker stands on, metres.</summary>
        private const float HalfTile = 0.5f;

        /// <summary>Where someone in it stands, in the locker's space: against its back (<see cref="LockerWalls"/>).</summary>
        public static readonly Vector3 Stand = new(0f, 0f, 0.09f);

        /// <summary>The door hides whoever it shuts on once it is this near its frame, degrees.</summary>
        public const float HidesBelow = 30f;

        /// <summary>/tg/ <c>mouse_drop_receive</c>: <c>do_after(user, 4 SECONDS)</c>.</summary>
        public const float PutInSeconds = 4f;

        /// <summary>/tg/: <c>Paralyze(4 SECONDS)</c>, time enough to lock it.</summary>
        public const float PutInDownSeconds = 4f;

        /// <summary>How long someone Downed goes limp as they are taken in: past the way in and the door's swing.</summary>
        public const float LimpSeconds = 2f;

        /// <summary>/tg/ <c>breakout_time = 1200</c>.</summary>
        public const float LockedSeconds = 120f;

        /// <summary>/tg/ <c>sortingmachinery.dm</c> <c>relay_container_resist_act</c>: 5 seconds.</summary>
        public const float WrappedSeconds = 5f;

        /// <summary>/tg/ <c>relaymove</c>: "won't budge" at most this often.</summary>
        public const float RefusalEverySeconds = 5f;

        public static bool HasRoom(int inside) => inside < Room;

        /// <summary>
        /// Whether a body still stands in it once the door opens: only one on its feet, and only the first. Someone Downed is
        /// awake but lies too, so they fall out before it as the unconscious do.
        /// </summary>
        public static bool StaysIn(BodyPresentationState presentation, bool taken) => !taken && presentation == BodyPresentationState.Locomotion;

        /// <summary>
        /// Whether a body at <paramref name="local"/>, in the locker's space, is in its tile and goes in when the door shuts (/tg/
        /// <c>take_contents</c>). As the locker's back and sides are solid, that is in the open locker or in its mouth. Whoever shuts it
        /// from before it stands further out.
        /// </summary>
        public static bool IsInTile(Vector3 local) =>
            Mathf.Abs(local.x) <= HalfTile && Mathf.Abs(local.z) <= HalfTile && Mathf.Abs(local.y) <= 1f;

        /// <summary>Whether <paramref name="local"/>, in the locker's space, is before its door: within 45° of straight ahead.</summary>
        public static bool IsInFront(Vector3 local) => local.z > 0f && Mathf.Abs(local.x) <= local.z;

        public static LockerBar Bar(bool locked, bool wrapped, bool inPipe) =>
            inPipe ? LockerBar.InPipe : wrapped ? LockerBar.Wrapped : locked ? LockerBar.Locked : LockerBar.None;

        /// <summary>What forcing the door takes; infinite when nothing can be done.</summary>
        public static float BreakOutSeconds(LockerBar bar) => bar switch
        {
            LockerBar.None => 0f,
            LockerBar.Locked => LockedSeconds,
            LockerBar.Wrapped => WrappedSeconds,
            _ => float.PositiveInfinity,
        };

        /// <summary>/tg/ <c>locker_living</c>: into an open one; a shut one that would open flies open.</summary>
        public static LockerShove Shoved(bool open, LockerBar bar, bool inFront)
        {
            if (!inFront || (!open && bar != LockerBar.None))
            {
                return LockerShove.KnockDown;
            }

            return open ? LockerShove.GoesIn : LockerShove.BurstsOpen;
        }
    }
}
