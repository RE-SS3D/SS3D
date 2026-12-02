using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Throw clips and their release timing. The editor rebuild imports and trims the clips from this
    /// table and wires one Upper Body state per entry; the server launches the item at
    /// <see cref="Clip.ReleaseSeconds"/> after the throw starts, so the item leaves when the hand does.
    /// </summary>
    public static class ThrowAnimation
    {
        /// <summary>Mixamo exports at 30 fps; frame numbers below are source FBX frames.</summary>
        public const float ClipFps = 30f;

        /// <summary>Index into <see cref="Variants"/> (sent as AttackVariant with the Throw trigger).</summary>
        public const int Overhand = 0;
        public const int Grenade = 1;
        /// <summary>From below, for a close target. The procedural body poses it; the Animator plays the overhand take.</summary>
        public const int Underhand = 2;

        /// <summary>Targets this close or closer (flat, from the feet) are thrown underhand, metres.</summary>
        public const float UnderhandRange = 3.5f;

        /// <summary>Normalized time the throw states leave for the hold pose, and the blend length.</summary>
        public const float ExitTime = 0.85f;
        public const float ExitSeconds = 0.25f;

        /// <summary>Blend from whatever the upper body was doing into the wind-up.</summary>
        public const float EntrySeconds = 0.1f;

        public readonly struct Clip
        {
            /// <summary>Upper Body state name.</summary>
            public readonly string StateName;
            /// <summary>Path relative to Assets/Art/Animations.</summary>
            public readonly string File;
            public readonly string ClipName;
            public readonly int FirstFrame;
            public readonly int LastFrame;
            /// <summary>Source frame where the item leaves the hand (hand moving forward, in front of the head).</summary>
            public readonly int ReleaseFrame;

            /// <summary>
            /// A take of a hand-keyed multi-take FBX (the Probably Not sets, on SS3D's own avatar): <see cref="ClipName"/>
            /// is the take, frames count from the take's start, and the rebuild leaves the file's import alone.
            /// </summary>
            public readonly bool HandKeyed;

            /// <summary>
            /// Source frame where the arm is back at the side; 0 when unknown. The Upper Body layer fades out from
            /// here, so the state's exit blend into the hold pose never shows.
            /// </summary>
            public readonly int RestFrame;

            public Clip(string stateName, string file, string clipName, int firstFrame, int lastFrame, int releaseFrame,
                bool handKeyed = false, int restFrame = 0)
            {
                HandKeyed = handKeyed;
                RestFrame = restFrame;
                StateName = stateName;
                File = file;
                ClipName = clipName;
                FirstFrame = firstFrame;
                LastFrame = lastFrame;
                ReleaseFrame = releaseFrame;
            }

            public float LengthSeconds => (LastFrame - FirstFrame) / ClipFps;
            public float ReleaseSeconds => (ReleaseFrame - FirstFrame) / ClipFps;
        }

        /// <summary>SS3D's hand-keyed action set (Probably Not, Maya): ThrowItem is the throw Space Station 3D Deluxe plays.</summary>
        private const string HandKeyedActions = "Probably Not/HumanActionSetDEF.fbx";

        public static readonly Clip[] Variants =
        {
            // Hand-keyed overhand throw (the ThrowItem take): wound up behind the head by 7, the hand passes the head
            // moving forward at 8 (release), the arm is back at the side by 20.
            new("Throw", HandKeyedActions, "ThrowItem", 0, 30, 8, handKeyed: true, restFrame: 20),
            // Explosives use the same throw: no hand-keyed lob exists. (Was Mixamo "Throw Grenade While Running",
            // frames 36–64, release 51.)
            new("Throw Grenade", HandKeyedActions, "ThrowItem", 0, 30, 8, handKeyed: true, restFrame: 20),
        };

        /// <summary>The throw for a target <paramref name="distance"/> away: from below up close, else from above.</summary>
        public static int For(bool grenade, float distance) =>
            distance <= UnderhandRange ? Underhand : grenade ? Grenade : Overhand;

        public static bool TryGetClip(int variant, out Clip clip)
        {
            if (variant == Underhand)
            {
                variant = Overhand;
            }

            if (variant >= 0 && variant < Variants.Length)
            {
                clip = Variants[variant];
                return true;
            }

            clip = default;
            return false;
        }

        /// <summary>
        /// A throw releases in this share of the take's own time: the code-posed throw is quicker than the clip (the owner,
        /// 2026-11-30).
        /// </summary>
        public const float ThrowPace = 0.8f;

        /// <summary>Seconds from the throw starting until the item leaves the hand.</summary>
        public static float ReleaseSeconds(int variant) =>
            (TryGetClip(variant, out Clip clip) ? clip.ReleaseSeconds : Variants[Overhand].ReleaseSeconds) * ThrowPace;

        /// <summary>
        /// Seconds the throw keeps the Upper Body layer up before it fades out over
        /// <see cref="InteractionAnimation.LayerFadeOutSeconds"/>. When the clip says when the arm is back at the
        /// side, the fade runs while the arm comes down and ends as it arrives, well before the exit blend (whose
        /// hold pose raised the hands for a moment after a throw); else the clip plus its exit blend.
        /// </summary>
        public static float PlaySeconds(int variant)
        {
            Clip clip = TryGetClip(variant, out Clip found) ? found : Variants[Overhand];
            if (clip.RestFrame <= clip.FirstFrame)
            {
                return (clip.LengthSeconds * ExitTime) + ExitSeconds;
            }

            float fadeEnd = Mathf.Min((clip.RestFrame - clip.FirstFrame) / ClipFps, clip.LengthSeconds * ExitTime);
            return Mathf.Max(clip.ReleaseSeconds + (1f / ClipFps), fadeEnd - InteractionAnimation.LayerFadeOutSeconds);
        }
    }
}
