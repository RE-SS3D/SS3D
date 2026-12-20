#pragma warning disable SS3D0014 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt N1)
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.Systems.Comms.UI
{
    /// <summary>
    /// The small chip over your own head while voice typing: a microphone and three dots. The dots grow with your voice
    /// while it listens, and ripple while it works out what you said; beside them, the channel and the key that changes it. Drawn like the compose box that takes its place.
    /// </summary>
    public sealed class VoiceTypingChip
    {
        /// <summary>The level that means "listening is over, working it out".</summary>
        public const float Thinking = -1f;

        /// <summary>The level that says it didn't work.</summary>
        public const float Broken = -2f;

        private const int DotCount = 3;

        /// <summary>A dot at its smallest, in this chip and in <see cref="TypingChip"/>.</summary>
        internal const float QuietScale = 0.55f;

        private const float FollowSpeed = 14f;
        private const float RippleSpeed = 7f;

        private readonly VisualElement _root = new() { name = "voice-typing-chip", pickingMode = PickingMode.Ignore };
        private readonly Label _channel = new() { pickingMode = PickingMode.Ignore, enableRichText = false };
        private readonly Label _tab = LocalSpeechBubbleComposeHint.KeyCap("Tab");
        private readonly VisualElement[] _dots = new VisualElement[DotCount];
        private readonly float[] _scales = { QuietScale, QuietScale, QuietScale };

        public VoiceTypingChip()
        {
            _root.AddToClassList("comms-voice");
            VisualElement icon = new() { pickingMode = PickingMode.Ignore };
            icon.AddToClassList("comms-voice__icon");
            _root.Add(icon);
            for (int i = 0; i < DotCount; i++)
            {
                _dots[i] = new VisualElement { pickingMode = PickingMode.Ignore };
                _dots[i].AddToClassList("comms-voice__dot");
                _root.Add(_dots[i]);
            }

            _channel.AddToClassList("comms-draft__name");
            _channel.AddToClassList("comms-voice__channel");
            _root.Add(_channel);

            _tab.AddToClassList("comms-voice__key");
            _root.Add(_tab);
        }

        /// <param name="channel">Where the line goes; Tab, whose key cap stands beside it, picks another.</param>
        /// <param name="colour">An out-of-character channel's own colour, or null.</param>
        /// <param name="radio">A radio, which is drawn in the radio's colour.</param>
        public void SetChannel(string channel, Color? colour, bool radio)
        {
            _channel.text = channel;
            _channel.EnableInClassList("comms-voice__channel--radio", radio);
            _channel.style.color = colour.HasValue ? colour.Value : StyleKeyword.Null;
        }

        /// <param name="head">Where the speaker's head is on <paramref name="overlay"/>, in panel units from its bottom left, or null when it is out of view.</param>
        /// <param name="level">How loud the voice is (0 to 1), <see cref="Thinking"/>, or null when not voice typing.</param>
        public void Show(VisualElement overlay, Vector2? head, float? level)
        {
            bool shown = head.HasValue && level.HasValue;
            if (_root.parent != overlay) overlay.Add(_root);
            _root.EnableInClassList("comms-voice--shown", shown);
            if (!shown) return;

            _root.style.left = head.Value.x;
            _root.style.bottom = head.Value.y;
            bool broken = level.Value <= Broken;
            _root.EnableInClassList("comms-voice--thinking", level.Value < 0f);
            _root.EnableInClassList("comms-voice--broken", broken);
            if (broken)
            {
                _channel.text = "NOT WORKING, SEE SETTINGS";
                _channel.style.color = StyleKeyword.Null;
            }

            for (int i = 0; i < DotCount; i++)
            {
                float target = level.Value < 0f ? Mathf.Lerp(QuietScale, 1f, Ripple(i)) : Listen(i, level.Value);
                _scales[i] = Mathf.Lerp(_scales[i], target, 1f - Mathf.Exp(-FollowSpeed * Time.unscaledDeltaTime));
                _dots[i].style.scale = new Scale(new Vector2(_scales[i], _scales[i]));
            }
        }

        internal static float Ripple(int dot) => 0.5f + (0.5f * Mathf.Sin((Time.unscaledTime * RippleSpeed) - (dot * 1.1f)));

        /// <summary>The middle dot moves most, and the three never quite together.</summary>
        private static float Listen(int dot, float level) =>
            QuietScale + (level * (dot == 1 ? 1f : 0.75f) * Mathf.Lerp(0.6f, 1f, Ripple(dot)));
    }
}
