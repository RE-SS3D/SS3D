using System;
using SS3D.Systems.Entities;
using SS3D.Systems.Examine;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>Text and fade rules for local speech chips (comms.md §3).</summary>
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
                or SpeechMode.Radio or SpeechMode.Announcement)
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

        /// <summary>
        /// Who a body is to those around it, as examine and action lines name it: the ID it presents, else its look
        /// (<see cref="PresentedIdentity"/>). Never the character's own name, which a disguise hides; only a body with no
        /// inventory (a robot, a ghost) goes by that.
        /// </summary>
        internal static string ResolveSpeakerName(Entity speaker)
        {
            if (speaker.TryGetComponent(out HumanInventory inventory))
            {
                return PresentedIdentity.DisplayName(inventory);
            }

            Mind mind = speaker.Mind;
            if (mind != null && !string.IsNullOrEmpty(mind.DisplayName))
            {
                return mind.DisplayName;
            }

            return "Someone";
        }
    }
}
