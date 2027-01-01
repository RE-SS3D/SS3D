using System.Collections.Generic;
using Coimbra;
using SS3D.Core;
using SS3D.Systems.Audio;
using SS3D.Systems.Comms.StationVoice;
using SS3D.Systems.Comms.UI;
using SS3D.Systems.Entities;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inputs;
using UnityEngine;
using UnityEngine.UIElements;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// Client: what devices say out loud (comms.md §3): the station's voice from where the line comes from, and a chip there
    /// that appears as the voice begins. One spoken line at a time; an urgent one cuts in, and one that would come too late
    /// is only read. Driven by <see cref="LocalSpeechBubbleController"/>.
    /// </summary>
    internal sealed class DeviceSpeech
    {
        /// <summary>A line not begun this long after it was said is only read.</summary>
        internal const float LatestStart = 8f;
        /// <summary>The words wait this long for a computer that is slow to make the voice, then show without it.</summary>
        internal const float TextWait = 4f;
        /// <summary>Metres: a voice meant for the whole room, not for whoever stands right under it.</summary>
        private const float FullVolumeWithin = 7f;
        private const float Volume = 1f;
        private const float SlowestTempo = 0.5f;
        /// <summary>Metres by which a device on this client may stand off where the server has it.</summary>
        private const float MouthSlack = 0.3f;

        private readonly LocalSpeechConfig _config;
        private readonly LocalSpeechListener _listener;
        private readonly Transform _voiceParent;
        private readonly List<Line> _lines = new();
        private readonly List<LocalSpeechBubbleChip> _chips = new();
        private LocalVoice _voice;
        private AudioClip _clip;

        internal DeviceSpeech(LocalSpeechConfig config, LocalSpeechListener listener, Transform voiceParent)
        {
            _config = config;
            _listener = listener;
            _voiceParent = voiceParent;
        }

        /// <summary>From a line's first sentence to its last, also while the next one is still being made.</summary>
        internal bool IsSpeaking => IsSounding || _lines.Exists(line => line.HasBegun && line.Voice != null);

        private bool IsSounding => _voice != null && _voice.Source.isPlaying;

        internal void Hear(DeviceSpeechMessage message, Entity viewer, float now)
        {
            AudibilityTier tier = LocalSpeechListener.Settle(_listener.ComputeTier(viewer, message.Point, SpeechMode.Speak),
                LocalSpeechListener.HearingCapOf(viewer));
            if (tier == AudibilityTier.Inaudible) return;
            if (message.IsUrgent) Hush();
            StationVoiceSubSystem voice = SubSystems.GetOrNull<StationVoiceSubSystem>();
            _lines.Add(new Line
            {
                Message = message,
                Heard = tier,
                Start = now,
                Seed = message.Text.GetHashCode(),
                Voice = voice != null ? voice.PrepareInParts(message.Text) : null,
            });
        }

        internal void Update(float now)
        {
            bool isSpeaking = IsSpeaking;
            foreach (Line line in _lines)
                if (IsTextDue(line.Voice != null, isSpeaking, now - line.Start)) Show(line, now);
            for (int i = _lines.Count - 1; i >= 0; i--)
                if (IsOver(_lines[i], now)) Remove(i);
            if (IsSounding) return;
            DropClip();
            foreach (Line line in _lines)
            {
                if (line.Voice == null) continue;
                if (!line.HasBegun && now - line.Start > LatestStart)
                {
                    line.Hush();
                    Show(line, now);
                    continue;
                }

                // In the order they were said: a later line waits for this one to be ready.
                StationVoiceLine voice = line.Voice;
                if (!voice.TryTake(out float[] samples, out int rate)) return;
                if (voice.IsDone)
                {
                    line.Voice = null;
                    if (voice.Error != null && SubSystems.TryGet(out StationVoiceSubSystem station)) station.Report(voice.Error);
                }

                Show(line, now);
                if (samples.Length == 0) return;
                line.HasBegun = true;
                Play(line, samples, rate, now);
                return;
            }
        }

        /// <summary>
        /// Whether a line's words show before its voice begins: when it has none coming, or when that takes too long. While
        /// another line is spoken it waits its turn.
        /// </summary>
        internal static bool IsTextDue(bool hasVoiceComing, bool isSpeaking, float waited) =>
            !hasVoiceComing || waited > (isSpeaking ? LatestStart : TextWait);

        internal void Render(ScreenProjector screen, VisualElement host, Camera camera, Entity viewer, float now)
        {
            int shown = 0;
            for (int i = _lines.Count - 1; i >= 0; i--)
            {
                Line line = _lines[i];
                if (!line.IsShown || now >= line.Expiry) continue;
                AudibilityTier tier = LocalSpeechListener.Settle(line.Heard, _listener.ComputeTier(viewer, line.Message.Point, SpeechMode.Speak));
                if (tier == AudibilityTier.Inaudible || !LocalSpeechAnchor.TryGetNearestHostPoint(screen, camera, line.Message.Point, host, out Vector2 point)) continue;
                int newer = NewerAt(i);
                string text = LocalSpeechChipText.FormatDisplayText(line.Message.Text, SpeechMode.Speak, line.Seed, tier, line.Message.Sender, newer == 0);
                ChipAt(shown++, host).Show(point.x, point.y + (newer * _config.StackSpacingPixels), newer == 0 ? line.Message.Sender : null, text,
                    SpeechMode.Speak, tier, LocalSpeechChipText.ComputeFadeOpacity(line.Expiry) * LocalSpeechChipText.StackOpacity(newer), newer, Department.None);
            }

            for (int i = shown; i < _chips.Count; i++) _chips[i].Hide();
        }

        /// <summary>The overlay goes: its chips with it.</summary>
        internal void Detach()
        {
            foreach (LocalSpeechBubbleChip chip in _chips) chip.Root.RemoveFromHierarchy();
            _chips.Clear();
        }

        internal void Clear()
        {
            Hush();
            for (int i = _lines.Count - 1; i >= 0; i--) Remove(i);
            if (_voice != null && _voice.Source != null) _voice.Source.gameObject.Dispose(true);
            _voice = null;
        }

        private static bool IsOver(Line line, float now) =>
            line.IsShown && now >= line.Expiry && (line.Voice == null || (!line.HasBegun && now - line.Start > LatestStart));

        private void Remove(int index)
        {
            IDeviceMouth mouth = _lines[index].Mouth;
            _lines.RemoveAt(index);
            // Gone with its device, or still speaking another line.
            if (mouth is Object device && device != null && !_lines.Exists(line => line.Mouth == mouth)) mouth.EndSpeaking();
        }

        private static IDeviceMouth MouthAt(Vector3 point)
        {
            foreach (IDeviceMouth mouth in SceneRegistry<IDeviceMouth>.All)
                if ((mouth.Mouth - point).sqrMagnitude < MouthSlack * MouthSlack) return mouth;
            return null;
        }

        /// <summary>Stops the voice; what was still to be said stays text.</summary>
        private void Hush()
        {
            if (_voice != null && _voice.Source != null) _voice.Source.Stop();
            DropClip();
            foreach (Line line in _lines) line.Hush();
        }

        private void Show(Line line, float now)
        {
            if (line.IsShown) return;
            line.IsShown = true;
            line.Expiry = now + _config.GetFadeDuration(line.Message.Text.Length);
            line.Mouth = MouthAt(line.Message.Point);
            line.Mouth?.BeginSpeaking(line.Message.Toward == line.Message.Point ? null : line.Message.Toward);
        }

        private void Play(Line line, float[] samples, int rate, float now)
        {
            _voice ??= LocalVoice.Create("DeviceVoice", _voiceParent, FullVolumeWithin, CommsSubSystem.DeviceSpeechReach);
            _clip = AudioClip.Create("DeviceSpeech", samples.Length, 1, rate, false);
            _clip.SetData(samples, 0);
            // Speech is muffled by walls and closed doors only (comms.md §3); the sounds' own check counts furniture too.
            _voice.Occlusion.IgnoresWalls = line.Heard == AudibilityTier.Clear;
            float tempo = Mathf.Clamp(line.Message.Tempo, SlowestTempo, 1f);
            _voice.Source.pitch = tempo;
            _voice.Play(_clip, line.Message.Point, Volume);
            // The words stay up while they are spoken.
            line.Expiry = Mathf.Max(line.Expiry, now + (_clip.length / tempo) + 1f);
        }

        private void DropClip()
        {
            if (_clip != null) Object.Destroy(_clip);
            _clip = null;
        }

        /// <summary>How many later lines show at the same place, above which this one stacks.</summary>
        private int NewerAt(int index)
        {
            int newer = 0;
            for (int i = index + 1; i < _lines.Count; i++)
                if (_lines[i].IsShown && _lines[i].Message.Point == _lines[index].Message.Point) newer++;
            return newer;
        }

        private LocalSpeechBubbleChip ChipAt(int index, VisualElement host)
        {
            if (index == _chips.Count) _chips.Add(new LocalSpeechBubbleChip());
            if (_chips[index].Root.parent != host) host.Add(_chips[index].Root);
            return _chips[index];
        }

        private sealed class Line
        {
            public DeviceSpeechMessage Message;
            public AudibilityTier Heard;
            public float Start;
            /// <summary>Set once its words show.</summary>
            public bool IsShown;
            public float Expiry;
            public int Seed;
            /// <summary>The device it comes from, once its words show; null for none that shows it.</summary>
            public IDeviceMouth Mouth;

            /// <summary>The spoken line in the making; null once its last sentence plays, or when it stays text.</summary>
            public StationVoiceLine Voice;
            /// <summary>Its first sentence has been heard.</summary>
            public bool HasBegun;

            public void Hush()
            {
                Voice?.Stop();
                Voice = null;
            }
        }
    }
}
