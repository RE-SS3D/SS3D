using SS3D.Systems.Health;

namespace SS3D.Systems.Entities.Humanoid.Body
{
    /// <summary>
    /// A hug, a pat or a shake as the body that gets it replicates it: a flinch (<see cref="AnimationTriggerId.Flinch"/>) whose
    /// windup says which touch and with which hand, past a hit's own codes (<see cref="MeleeSwingAnimation.StruckFlinchCode"/>).
    /// </summary>
    public static class TouchCode
    {
        private const byte First = MeleeSwingAnimation.StruckFlinchCode + 1;
        private const byte Touches = 3;

        /// <summary>The first code past the touches.</summary>
        internal const byte End = First + (Touches * 2);

        public static byte Encode(HelpTouch touch, bool leftHand) => (byte)(First + ((byte)touch * 2) + (leftHand ? 1 : 0));

        /// <summary>The touch in a flinch's <paramref name="windup"/>; false for a hit.</summary>
        public static bool TryDecode(byte windup, out HelpTouch touch, out bool leftHand)
        {
            int code = windup - First;
            touch = (HelpTouch)(code / 2);
            leftHand = code % 2 == 1;
            return code >= 0 && code < Touches * 2;
        }
    }
}
