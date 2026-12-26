using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// Melee AttackSwing clips and their strike timing. The editor rebuild imports and trims the clips
    /// from this table; <see cref="AnimationOrchestrator"/> uses it to play each swing's wind-up so the
    /// strike frame lands when the server applies damage (the weapon's effective windup), then plays
    /// the follow-through at natural speed.
    /// </summary>
    public static class MeleeSwingAnimation
    {
        /// <summary>Mixamo exports at 30 fps; frame numbers below are source FBX frames.</summary>
        public const float ClipFps = 30f;

        /// <summary>
        /// Wind-up playback bounds. The top one leaves room for the quickest swing, the light one's
        /// <see cref="LightSwingWindupSeconds"/>; a weapon's or a fist's windup is its profile's (the owner, 2026-12-25: a hit
        /// lands almost at once).
        /// </summary>
        public const float MinWindupRate = 0.6f;
        public const float MaxWindupRate = 9f;

        /// <summary>Snapshot carries the windup in 20 ms steps over 5 bits (0 = unknown → natural speed).</summary>
        public const float WindupQuantumSeconds = 0.02f;
        public const int WindupQuantizedMax = 31;

        /// <summary>A Flinch event's windup, which it has no other use for: the hit was a melee blow, so the body holds as it gives way.</summary>
        public const byte StruckFlinchCode = 1;

        public readonly struct Swing
        {
            /// <summary>Upper Body state name (HumanoidIkController matches these).</summary>
            public readonly string StateName;
            /// <summary>Path relative to Assets/Art/Animations.</summary>
            public readonly string File;
            public readonly string ClipName;
            public readonly int FirstFrame;
            public readonly int LastFrame;
            /// <summary>Source frame where the weapon connects (peak hand speed through the target).</summary>
            public readonly int StrikeFrame;

            public Swing(string stateName, string file, string clipName, int firstFrame, int lastFrame, int strikeFrame)
            {
                StateName = stateName;
                File = file;
                ClipName = clipName;
                FirstFrame = firstFrame;
                LastFrame = lastFrame;
                StrikeFrame = strikeFrame;
            }

            public float LengthSeconds => (LastFrame - FirstFrame) / ClipFps;
            public float StrikeSeconds => (StrikeFrame - FirstFrame) / ClipFps;
            public float StrikeNormalizedTime => StrikeSeconds / LengthSeconds;
        }

        /// <summary>
        /// Indexed by AttackVariant (2 bits on the snapshot). Compact one-handed attacks from Pro Sword
        /// and Shield Pack: they keep the feet planted and return to the ready pose, unlike the axe
        /// pack's 2.3–3.2 s swings that struck at ~1 s and corkscrewed the torso over the legs.
        /// </summary>
        public static readonly Swing[] Variants =
        {
            // Mixamo "slash (5)": forehand sweep right → left. First frames are idle, trimmed.
            new("Attack Swing", "Pro Sword and Shield Pack/slash horizontal.fbx",
                "Mix_SwordShieldSlashHorizontal", 3, 41, 17),
            // Mixamo "attack (4)": short overhead chop.
            new("Attack Swing Downward", "Pro Sword and Shield Pack/chop overhead.fbx",
                "Mix_SwordShieldChopOverhead", 0, 30, 13),
            // Mixamo "slash (3)": cross-body wind-up then backhand sweep left → right.
            new("Attack Swing Backhand", "Pro Sword and Shield Pack/slash backhand.fbx",
                "Mix_SwordShieldSlashBackhand", 9, 50, 24),
        };

        /// <summary>
        /// The unarmed punch (the owner, 2026-12-08): SS3D's hand-keyed Punch take (Probably Not, Maya), a right jab, cocked back
        /// by frame 5 and out at 7 (strike). The procedural body plays it, mirrored for the left hand, for every swing of an empty
        /// hand whatever the variant (<see cref="PunchRestFrame"/> ends it); the Animator body keeps the swings above.
        /// </summary>
        public static readonly Swing Punch = new("Punch", "Probably Not/HumanActionSetDEF.fbx", "Punch", 0, 30, 7);

        /// <summary>Source frame of <see cref="Punch"/> where the arm is back at the side: the action blends out from here.</summary>
        public const int PunchRestFrame = 20;

        /// <summary>
        /// The light swing (the owner, 2026-12-20: "a lighter version" of the hit, for the stun baton's Help stun): an AttackSwing
        /// trigger with this variant, the one the three swings above leave free. It plays the overhead chop
        /// (<see cref="OverheadChopClip"/>) at <see cref="LightSwingAmplitude"/> of its arc: a quick tap.
        /// </summary>
        public const byte LightSwingVariant = 3;

        /// <summary>
        /// The overhead chop's place in <see cref="Variants"/>. The procedural body plays it for every swing of a held weapon (the
        /// owner, 2026-12-25: "item goes above the head then hits forward"), its arm from the action library's clip of that name; the
        /// Animator body keeps the three.
        /// </summary>
        public const int OverheadChopClip = 1;

        /// <summary>How much of the chop's arc a light swing makes (the procedural body; the Animator body plays all of it).</summary>
        public const float LightSwingAmplitude = 0.5f;

        /// <summary>
        /// Where in the chop a light swing starts, seconds: raised in front of the body, on the way down. Part of the way to over the
        /// head is an arm swung behind the back.
        /// </summary>
        public const float LightSwingStartSeconds = 0.34f;

        /// <summary>
        /// How long the body faces what a swing was clicked at, seconds: round to it, past the strike, and most of the way to a
        /// fist's next swing, so a walking fighter doesn't turn back and forth between blows.
        /// </summary>
        public const float FacingSeconds = 0.5f;

        /// <summary>The stun has already landed when a light swing plays, so it strikes as soon as the chop can.</summary>
        public const float LightSwingWindupSeconds = 0.06f;

        /// <summary>The swing clip a variant plays: its own, or the chop for a light swing.</summary>
        public static int ClipVariant(int variant) => variant == LightSwingVariant ? OverheadChopClip : variant;

        public static bool TryGetSwing(int variant, out Swing swing)
        {
            variant = ClipVariant(variant);
            if (variant >= 0 && variant < Variants.Length)
            {
                swing = Variants[variant];
                return true;
            }

            swing = default;
            return false;
        }

        /// <summary>Playback rate that puts the strike frame at <paramref name="windupSeconds"/> after the trigger.</summary>
        public static float ComputeWindupRate(int variant, float windupSeconds)
        {
            if (windupSeconds <= 0f || !TryGetSwing(variant, out Swing swing))
            {
                return 1f;
            }

            return Mathf.Clamp(swing.StrikeSeconds / windupSeconds, MinWindupRate, MaxWindupRate);
        }

        public static byte QuantizeWindup(float windupSeconds)
        {
            if (windupSeconds <= 0f)
            {
                return 0;
            }

            int steps = Mathf.RoundToInt(windupSeconds / WindupQuantumSeconds);
            return (byte)Mathf.Clamp(steps, 1, WindupQuantizedMax);
        }

        public static float DequantizeWindup(byte quantized)
        {
            return (quantized & WindupQuantizedMax) * WindupQuantumSeconds;
        }
    }
}
