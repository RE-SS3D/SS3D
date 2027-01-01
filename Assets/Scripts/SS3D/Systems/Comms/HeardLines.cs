namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Client: what this player heard, as lines for the chat window's log (comms.md §9). A line is kept as it was heard, so
    /// reading back never tells more than listening did.
    /// </summary>
    public static class HeardLines
    {
        /// <summary>Ends a line that was only heard garbled.</summary>
        public const string PartlyHeard = "(partially heard)";

        /// <summary>
        /// A spoken line in the words its chip showed when it arrived. False when nothing of it was heard: out of reach, or a
        /// whisper of which only the cue was seen.
        /// </summary>
        internal static bool TryKeepSpeech(string speaker, SpeechEvent speech, AudibilityTier heard, int garbleSeed, out OocChatMessage line)
        {
            line = default;
            bool clear = heard == AudibilityTier.Clear;
            if (heard == AudibilityTier.Inaudible || (speech.Mode == SpeechMode.Whisper && !clear))
            {
                return false;
            }

            string words = LocalSpeechChipText.FormatDisplayText(speech.Text, speech.Mode, garbleSeed, heard, speaker, true);
            line = new OocChatMessage
            {
                Channel = OocChannel.Local,
                Character = speaker,
                Text = clear ? words : $"{words} {PartlyHeard}",
                Heading = speech.Mode switch
                {
                    SpeechMode.Whisper => "WHISPER",
                    SpeechMode.Shout => "SHOUT",
                    _ => null,
                },
            };
            return true;
        }

        /// <summary>A line of the radio feed, under the header it has there. <paramref name="channel"/> is null for one on no channel.</summary>
        public static OocChatMessage Radio(CommsMessage message, string header, CommsChannel channel) => new()
        {
            Channel = OocChannel.Radio,
            Character = message.Sender,
            Text = message.Text,
            Heading = header,
            RadioId = channel != null ? channel.Id : null,
        };
    }
}
