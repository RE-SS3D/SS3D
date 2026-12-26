using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The gestures a body does with what it holds (drinking, opening a can), a hug and a pat. None has a captured take or an Animator
    /// state (they are not in <see cref="InteractionAnimation.All"/>): the procedural body plays each one's action clip over a
    /// take that moves nothing, so an arm the clip has no keys for keeps walking. A clip here takes effect when it shows it,
    /// later than <see cref="InteractionAnimation.MaxContactSeconds"/> allows a captured take.
    /// </summary>
    public static class HeldItemGestures
    {
        private const int First = InteractionAnimation.Drink;

        /// <summary>In index order from <see cref="First"/>; frames at <see cref="InteractionAnimation.ClipFps"/>.</summary>
        private static readonly InteractionAnimation.Clip[] Table =
        {
            // The can is at the mouth after 1 s.
            Gesture(InteractionAnimation.DrinkActionName, Mathf.RoundToInt(InteractionAnimation.DrinkSeconds * InteractionAnimation.ClipFps), 30),
            // The tab is pulled after 0.9 s.
            Gesture(InteractionAnimation.OpenCanActionName, Mathf.RoundToInt(InteractionAnimation.OpenCanSeconds * InteractionAnimation.ClipFps), 27),
            // Both arms are round them from 16 to 36.
            Gesture("Interact Hug", 52, 16),
            // Three pats, at 16, 22 and 28: the head nods at the same times (TouchReaction).
            Gesture("Interact Pat Head", 46, 16),
        };

        public static bool TryGet(int index, out InteractionAnimation.Clip clip)
        {
            bool found = index >= First && index < First + Table.Length;
            clip = found ? Table[index - First] : default;
            return found;
        }

        /// <summary>Seconds of the gesture whose take and shared clip are named <paramref name="actionName"/>.</summary>
        public static bool TryGetLength(string actionName, out float seconds)
        {
            foreach (InteractionAnimation.Clip clip in Table)
            {
                if (clip.StateName == actionName)
                {
                    seconds = clip.LengthSeconds;
                    return true;
                }
            }

            seconds = 0f;
            return false;
        }

        private static InteractionAnimation.Clip Gesture(string name, int frames, int contactFrame) =>
            new(name, null, null, 0, frames, 1f, contactFrame);
    }
}
