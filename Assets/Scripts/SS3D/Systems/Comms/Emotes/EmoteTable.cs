using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;

namespace SS3D.Systems.Comms.Emotes
{
    /// <summary>
    /// Every emote a player can trigger (comms.md §5a), in the order the wheel shows them. The words and lines are /tg/'s
    /// (<c>code/modules/mob/living/emote.dm</c>). There are no recordings yet of a clap, a laugh or a sigh.
    /// </summary>
    public static class EmoteTable
    {
        /// <summary>Seconds before a heard emote may be repeated, and a scream, as /tg/ has them.</summary>
        private const float HeardRepeatSeconds = 5f;
        private const float ScreamRepeatSeconds = 10f;

        private static readonly EmoteDefinition[] Emotes =
        {
            new(EmoteId.Wave, EmoteGroup.Gestures, "waves.", needsHands: true, gesture: EmoteGesture.Wave),
            new(EmoteId.Salute, EmoteGroup.Gestures, "salutes.", needsHands: true, gesture: EmoteGesture.Salute),
            new(EmoteId.Bow, EmoteGroup.Gestures, "bows.", needsHands: true, gesture: EmoteGesture.Bow),
            new(EmoteId.Clap, EmoteGroup.Gestures, "claps.", heard: true, needsHands: true, gesture: EmoteGesture.Clap,
                repeatSeconds: HeardRepeatSeconds),
            new(EmoteId.Nod, EmoteGroup.Gestures, "nods.", gesture: EmoteGesture.Nod),
            new(EmoteId.Shake, EmoteGroup.Gestures, "shakes their head.", gesture: EmoteGesture.Shake),
            new(EmoteId.Shrug, EmoteGroup.Gestures, "shrugs.", gesture: EmoteGesture.Shrug),
            new(EmoteId.Smile, EmoteGroup.Mood, "smiles."),
            new(EmoteId.Frown, EmoteGroup.Mood, "frowns."),
            new(EmoteId.Laugh, EmoteGroup.Mood, "laughs.", heard: true, repeatSeconds: HeardRepeatSeconds),
            new(EmoteId.Sigh, EmoteGroup.Mood, "sighs.", heard: true, repeatSeconds: HeardRepeatSeconds),
            new(EmoteId.Cough, EmoteGroup.Sounds, "coughs!", heard: true, clips: MouthAudio.Cough, repeatSeconds: HeardRepeatSeconds),
            new(EmoteId.Burp, EmoteGroup.Sounds, "burps.", heard: true, clips: MouthAudio.Burp, repeatSeconds: HeardRepeatSeconds),
            new(EmoteId.Gasp, EmoteGroup.Sounds, "gasps!", heard: true, clips: new[] { HealthAudioTrackIds.MaleGasp }, volume: 0.8f,
                repeatSeconds: HeardRepeatSeconds),
            new(EmoteId.Groan, EmoteGroup.Sounds, "groans!", heard: true, clips: new[] { HealthAudioTrackIds.MaleGasp },
                pitch: HealthVocalAudio.GroanPitch, volume: 0.55f, repeatSeconds: HeardRepeatSeconds),
            new(EmoteId.Scream, EmoteGroup.Sounds, "screams!", heard: true, clips: HealthAudioTrackIds.MaleScreams, volume: 0.85f,
                carriesAs: SpeechMode.Shout, repeatSeconds: ScreamRepeatSeconds),
        };

        public static IReadOnlyList<EmoteDefinition> All => Emotes;

        /// <summary>False for a number no emote has, which only a changed client sends.</summary>
        public static bool TryGet(EmoteId id, out EmoteDefinition emote)
        {
            foreach (EmoteDefinition each in Emotes)
            {
                if (each.Id == id)
                {
                    emote = each;
                    return true;
                }
            }

            emote = null;
            return false;
        }

        /// <summary>The emote <paramref name="word"/> plays, in any case.</summary>
        public static bool TryFind(string word, out EmoteDefinition emote)
        {
            foreach (EmoteDefinition each in Emotes)
            {
                if (string.Equals(each.Word, word, System.StringComparison.OrdinalIgnoreCase))
                {
                    emote = each;
                    return true;
                }
            }

            emote = null;
            return false;
        }
    }
}
