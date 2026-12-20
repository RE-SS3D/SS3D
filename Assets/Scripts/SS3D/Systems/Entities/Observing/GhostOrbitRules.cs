using UnityEngine;

namespace SS3D.Systems.Entities.Observing
{
    /// <summary>What a pick in the ghost's player list does: move there at once, or follow (/tg/ orbit).</summary>
    public enum GhostPickerMode : byte
    {
        Jump = 0,
        Follow = 1,
    }

    /// <summary>
    /// A ghost following someone (<c>observer.md</c> §3, follow-lock). /tg/ <c>ManualFollow</c> → <c>orbit()</c>
    /// (<c>code/datums/components/orbiter.dm</c>): the ghost circles its target, one turn every 2 seconds
    /// (<c>rotation_speed</c> 20 deciseconds), and is dragged along when the target moves. It ends when the ghost moves
    /// itself or the target is gone. In 3D the camera watches the target, not the circling ghost.
    /// </summary>
    public static class GhostOrbitRules
    {
        /// <summary>Seconds for one turn around the target, /tg/'s default.</summary>
        public const float PeriodSeconds = 2f;

        /// <summary>How far from the target's centre the ghost circles: about a body's width out, so it reads as circling.</summary>
        public const float RadiusMetres = 0.8f;

        public static float RadiansPerSecond => 2f * Mathf.PI / PeriodSeconds;

        /// <summary>Where the ghost is at <paramref name="radians"/> around <paramref name="centre"/>, level with it.</summary>
        public static Vector3 Position(Vector3 centre, float radians, float radius = RadiusMetres) =>
            centre + new Vector3(Mathf.Cos(radians), 0f, Mathf.Sin(radians)) * radius;

        /// <summary>The angle a ghost at <paramref name="position"/> already has around <paramref name="centre"/>, so the circle starts where it is.</summary>
        public static float AngleOf(Vector3 centre, Vector3 position)
        {
            Vector3 offset = position - centre;
            return offset.x * offset.x + offset.z * offset.z < 0.0001f ? 0f : Mathf.Atan2(offset.z, offset.x);
        }

        /// <summary>The next angle after <paramref name="deltaSeconds"/>, kept within one turn.</summary>
        public static float Advance(float radians, float deltaSeconds) =>
            Mathf.Repeat(radians + RadiansPerSecond * deltaSeconds, 2f * Mathf.PI);

        /// <summary>The follow ends: the ghost moved itself, or the target despawned or left this client's view.</summary>
        public static bool ShouldStop(bool hasMovementInput, bool targetExists) => hasMovementInput || !targetExists;

        /// <summary>The ghost's one-line result for a follow pick.</summary>
        public static string ResultLine(GhostJumpOutcome outcome, string targetName)
        {
            string name = string.IsNullOrEmpty(targetName) ? "They" : targetName;
            return outcome switch
            {
                GhostJumpOutcome.Jumped => $"Following {name}",
                GhostJumpOutcome.NoLongerThere => $"{name} is no longer there",
                GhostJumpOutcome.Self => "You can't follow yourself",
                GhostJumpOutcome.RateLimited => "Too many requests, wait a moment",
                _ => "You can't follow right now",
            };
        }
    }
}
