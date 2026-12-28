using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Entities;
using SS3D.Systems.Inputs;
using SS3D.Systems.Vision;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Three dots over the head of each person the local player can see writing a line (comms.md §5; the UI bible's speech
    /// card). It is seen, not heard: nobody out of sight or past the reach of speech has dots, and there is no muffled
    /// version. It takes what the crowd cap leaves after lines and action lines, and never counts as someone talking.
    /// Nobody sees their own. Driven by <see cref="LocalSpeechBubbleController"/>, which lifts the speaker's last line by
    /// <see cref="LiftOf"/> to make room.
    /// </summary>
    internal sealed class TypingBubbles
    {
        private const float LiftSeconds = 0.12f;
        private const float LandSeconds = 0.14f;

        private readonly LocalSpeechConfig _config;
        private readonly LocalSpeechSpeakerLooks _looks;
        private readonly List<TypingChip> _chips = new();
        private readonly List<LocalSpeechEmitter> _writing = new();
        private VisionSubSystem _vision;
        private float _nextPickTime;

        internal TypingBubbles(LocalSpeechConfig config, LocalSpeechSpeakerLooks looks)
        {
            _config = config;
            _looks = looks;
        }

        /// <summary>
        /// Who gets dots: people whose line is already showing (they hold a place in the cap), then the nearest others while
        /// places are left.
        /// </summary>
        internal static List<T> Pick<T>(IReadOnlyCollection<T> writing, Func<T, bool> talking, Func<T, float> sqrDistance,
            int talkingCount, int maxVisible)
        {
            int both = 0;
            foreach (T each in writing)
            {
                both += talking(each) ? 1 : 0;
            }

            return CrowdCapRanker.RankByTier(writing, each => talking(each) ? 0 : 1, sqrDistance,
                Mathf.Max(both, maxVisible - talkingCount + both), out _);
        }

        /// <summary>How far a line that landed on the dots has popped in: 0 to 1, slowing toward the end.</summary>
        internal static float Landed(float age) => EaseOut(Mathf.Clamp01(age / LandSeconds));

        /// <summary>Places the dots for this frame. <paramref name="talking"/> is who has a line showing.</summary>
        internal void Render(ScreenProjector screen, VisualElement host, Camera camera, Entity viewer, List<Entity> talking, float now)
        {
            if (_vision == null)
            {
                SubSystems.TryGet(out _vision);
            }

            if (now >= _nextPickTime)
            {
                _nextPickTime = now + _config.RerankIntervalSeconds;
                AssignChips(viewer, talking);
            }

            for (int i = 0; i < _chips.Count; i++)
            {
                TypingChip chip = _chips[i];
                LocalSpeechEmitter speaker = chip.Speaker;
                chip.Active = chip.Active && IsSeenWriting(speaker, viewer);
                if (chip.Active && LocalSpeechAnchor.TryGetHostPoint(screen, camera, speaker.Speaker, host, out Vector2 head))
                {
                    chip.Show(host, head, speaker.Typing, _looks.DepartmentOf(speaker.Speaker, now));
                }
                else
                {
                    chip.Hide();
                }

                chip.Lift = Mathf.MoveTowards(chip.Lift, chip.Active ? 1f : 0f, Time.deltaTime / LiftSeconds);
                if (!chip.Active && chip.Lift <= 0f)
                {
                    chip.Speaker = null;
                }
            }
        }

        /// <summary>How far <paramref name="speaker"/>'s lines are lifted above the dots: 0 to 1 of a stack slot.</summary>
        internal float LiftOf(Entity speaker)
        {
            TypingChip chip = ChipOf(speaker);
            return chip != null ? EaseOut(chip.Lift) : 0f;
        }

        /// <summary>
        /// <paramref name="speaker"/>'s line has arrived and takes the place of the dots. True if the dots were showing, so
        /// the line should pop out of them.
        /// </summary>
        internal bool Land(Entity speaker)
        {
            TypingChip chip = ChipOf(speaker);
            if (chip == null || !chip.Active)
            {
                return false;
            }

            // The new line pushes the older ones up by the same slot, so the lift goes at once.
            chip.Active = false;
            chip.Lift = 0f;
            return true;
        }

        private static float EaseOut(float t) => t * (2f - t);

        private void AssignChips(Entity viewer, List<Entity> talking)
        {
            _writing.Clear();
            IReadOnlyList<LocalSpeechEmitter> all = SceneRegistry<LocalSpeechEmitter>.All;
            for (int i = 0; i < all.Count; i++)
            {
                if (IsSeenWriting(all[i], viewer))
                {
                    _writing.Add(all[i]);
                }
            }

            foreach (TypingChip chip in _chips)
            {
                chip.Active = false;
            }

            if (_writing.Count == 0)
            {
                return;
            }

            Vector3 eye = viewer.ViewPoint.transform.position;
            List<LocalSpeechEmitter> picked = Pick(_writing, each => talking.Contains(each.Speaker),
                each => (each.Speaker.ViewPoint.transform.position - eye).sqrMagnitude, talking.Count, _config.MaxVisibleBubbles);
            foreach (LocalSpeechEmitter speaker in picked)
            {
                TypingChip chip = ChipOf(speaker.Speaker) ?? FreeChip();
                chip.Speaker = speaker;
                chip.Active = true;
            }
        }

        /// <summary>
        /// Who has dots on this screen (comms.md §5): someone else who is writing, in sight, and within <paramref name="reach"/>,
        /// the distance where speech stops being heard.
        /// </summary>
        internal static bool ShowsDots(TypingState typing, bool isViewer, bool inSight, float distance, float reach) =>
            typing != TypingState.None && !isViewer && inSight && distance <= reach;

        private bool IsSeenWriting(LocalSpeechEmitter speaker, Entity viewer)
        {
            if (speaker == null || viewer == null || viewer.ViewPoint == null || speaker.Speaker == null
                || speaker.Speaker.ViewPoint == null)
            {
                return false;
            }

            return ShowsDots(speaker.Typing, speaker.Speaker == viewer, _vision == null || _vision.IsShown(speaker.Speaker),
                Vector3.Distance(speaker.Speaker.ViewPoint.transform.position, viewer.ViewPoint.transform.position),
                _config.Speak.Reach);
        }

        private TypingChip ChipOf(Entity speaker)
        {
            foreach (TypingChip chip in _chips)
            {
                if (chip.Speaker != null && chip.Speaker.Speaker == speaker)
                {
                    return chip;
                }
            }

            return null;
        }

        private TypingChip FreeChip()
        {
            foreach (TypingChip chip in _chips)
            {
                if (chip.Speaker == null)
                {
                    return chip;
                }
            }

            TypingChip added = new();
            _chips.Add(added);
            return added;
        }
    }
}
