using System;
using SS3D.Systems.Entities;
using SS3D.Systems.IdAccess;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>Text and fade rules for local speech and action chips (comms.md §3, action-messages.md §5).</summary>
    internal static class LocalSpeechChipText
    {
        private const float FadeOutTailSeconds = 1f;

        private const string DepartmentClassPrefix = "comms-subtitle--dept-";

        /// <summary>Class per <see cref="Department"/> value (null for none), built once so a frame allocates no strings.</summary>
        private static readonly string[] DepartmentClasses = BuildDepartmentClasses();

        /// <summary>
        /// The class that gives a chip its department colour (the name and the 2 px edge under it, LocalSpeechBubble.uss);
        /// null for none, which keeps the grey frame line (the speaker shows no job: a ghost, an unnamed body).
        /// </summary>
        internal static string DepartmentClass(Department department)
        {
            int index = (int)department;
            return index > 0 && index < DepartmentClasses.Length ? DepartmentClasses[index] : null;
        }

        /// <summary>
        /// Splits an action line ("Maria Santos waves at you.") into the speaker's name and the rest, so the chip can
        /// colour the name as a label of its own: never a rich-text tag, since the name is whatever the player chose.
        /// Only a name that opens the line and ends at a word edge counts ("Bob" is not found in "Bobby waves.").
        /// <paramref name="rest"/> comes back without the space after the name.
        /// </summary>
        internal static bool TrySplitActionName(string text, string actorName, out string name, out string rest)
        {
            name = null;
            rest = text;
            if (string.IsNullOrEmpty(text) || string.IsNullOrEmpty(actorName)
                || !text.StartsWith(actorName, StringComparison.Ordinal))
            {
                return false;
            }

            if (text.Length > actorName.Length && char.IsLetterOrDigit(text[actorName.Length]))
            {
                return false;
            }

            name = actorName;
            rest = text.Substring(actorName.Length).TrimStart();
            return true;
        }

        private static string[] BuildDepartmentClasses()
        {
            Array values = Enum.GetValues(typeof(Department));
            int length = 0;
            foreach (Department each in values)
            {
                length = Math.Max(length, (int)each + 1);
            }

            string[] classes = new string[length];
            foreach (Department each in values)
            {
                if (each != Department.None)
                {
                    classes[(int)each] = DepartmentClassPrefix + each.ToString().ToLowerInvariant();
                }
            }

            return classes;
        }

        internal static string ResolveNameLabel(SpeechMode mode, string speakerName, bool isNewest)
        {
            // Local-chat head chips only. Radio / announcements use other UI surfaces and never
            // supply a name label through this path.
            if (!isNewest || mode is SpeechMode.Whisper or SpeechMode.Emote
                or SpeechMode.Radio or SpeechMode.Announcement or SpeechMode.Action)
            {
                return string.Empty;
            }

            return speakerName;
        }

        /// <summary>What a bystander past a whisper's clear range sees of it.</summary>
        internal const string WhisperCue = "…";

        internal static string FormatDisplayText(string text, SpeechMode mode, int garbleSeed, AudibilityTier tier, string speakerName, bool _)
        {
            if (mode == SpeechMode.Whisper && tier != AudibilityTier.Clear)
            {
                // A whisper has no garbled tier (comms.md §8): a bystander sees that something is said, never its shape.
                return WhisperCue;
            }

            string body = tier == AudibilityTier.Clear
                ? text
                : TextGarbler.Garble(text, garbleSeed);

            return mode switch
            {
                // Mock 1a: name folded into the line, italic via CSS, no asterisks.
                SpeechMode.Emote => $"{speakerName} {body}",
                SpeechMode.Radio => body,
                SpeechMode.Announcement => body,
                SpeechMode.Whisper => body,
                SpeechMode.Action => body,
                SpeechMode.Shout => body.ToUpperInvariant(),
                _ => body,
            };
        }

        internal static float StackOpacity(int fromNewest)
        {
            return fromNewest switch
            {
                0 => 1f,
                1 => 0.65f,
                _ => 0.4f,
            };
        }

        internal static float ComputeFadeOpacity(float expiryTime)
        {
            float remaining = expiryTime - Time.time;
            if (remaining >= FadeOutTailSeconds)
            {
                return 1f;
            }

            return Mathf.Clamp01(remaining / FadeOutTailSeconds);
        }

        internal static string ResolveSpeakerName(Entity speaker)
        {
            Mind mind = speaker.Mind;
            if (mind != null && mind != Mind.Empty && !string.IsNullOrEmpty(mind.DisplayName))
            {
                return mind.DisplayName;
            }

            return "Someone";
        }
    }
}
