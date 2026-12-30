using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// The gestures a body does with what it holds (drinking, opening a can, smoking), a hug and a pat. None has a captured take or an Animator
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
            // SS3D-Art's smoking set (Smoke_Start, a little of Smoke_Loop, Smoke_End): at the lips from 14 to 34.
            Gesture("Interact Smoke", 59, 14),
            // Smoke_Loop and Smoke_End, from the lips: played again each second the drag goes on, so it takes effect at once.
            Gesture("Interact Smoke Hold", 61, 0),
            // Zippo_LightHeldCigarette, at 1.25 times its speed: flame and tip meet from 15 to 22.
            Gesture("Interact Light Held", 50, 18),
            // Zippo_UpLightCigarette and Zippo_DownLightCigarette, at 1.25 times their speed: the flame is up from 16 to 26.
            Gesture("Interact Light Mouth", 52, 21),
            // Cigarette_Equip up to the arm being back.
            Gesture("Interact Smoke To Mouth", 30, 11),
            // Cigarette_Unequip up to the arm being back.
            Gesture("Interact Smoke From Mouth", 34, 13),
            // CigarettePack_Open and CigarettePack_TakeCigarette, at 1.3 times their speed: the fingers are at the pack from 20 to 26.
            Gesture("Interact Take Cigarette", 46, 24),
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
