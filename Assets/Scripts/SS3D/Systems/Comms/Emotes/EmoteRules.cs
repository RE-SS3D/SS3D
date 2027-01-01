using SS3D.Systems.Health;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>The state of a body that decides which emotes it can do, as the server sees it.</summary>
    public readonly struct EmoteBody
    {
        public readonly HealthState State;
        public readonly bool IsAwake;
        public readonly bool HasHands;
        public readonly bool HandsBound;

        /// <param name="state">Its health; a body with none (a borg) is healthy.</param>
        /// <param name="isAwake">Conscious, with a beating heart.</param>
        /// <param name="hasHands">It has hands at all.</param>
        /// <param name="handsBound">They are cuffed, or someone holds the body.</param>
        public EmoteBody(HealthState state, bool isAwake, bool hasHands, bool handsBound)
        {
            State = state;
            IsAwake = isAwake;
            HasHands = hasHands;
            HandsBound = handsBound;
        }
    }

    /// <summary>What stops a body emoting (comms.md §5a). Pure, for the server's check and the tests.</summary>
    public static class EmoteRules
    {
        /// <summary>
        /// Why <paramref name="body"/> can't do <paramref name="emote"/>, or <see cref="EmoteRefusal.None"/>. A critical body only
        /// gasps, as /tg/ has it. Full hands stop nothing; bound ones stop what is done with them.
        /// </summary>
        public static EmoteRefusal Judge(EmoteDefinition emote, EmoteBody body)
        {
            if (body.State is HealthState.Dead or HealthState.CardiacArrest || !body.IsAwake)
            {
                return EmoteRefusal.Unconscious;
            }

            if (body.State == HealthState.Critical && emote.Id != EmoteId.Gasp)
            {
                return EmoteRefusal.Critical;
            }

            if (!emote.NeedsHands)
            {
                return EmoteRefusal.None;
            }

            if (!body.HasHands)
            {
                return EmoteRefusal.NoHands;
            }

            return body.HandsBound ? EmoteRefusal.HandsBound : EmoteRefusal.None;
        }
    }
}
