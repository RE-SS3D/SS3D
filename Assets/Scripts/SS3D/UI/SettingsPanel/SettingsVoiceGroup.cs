using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Core;
using SS3D.Systems.Comms.StationVoice;
using SS3D.Systems.Comms.Voice;
using SS3D.Systems.Inputs;
using SS3D.Systems.Rounds;
using SS3D.Systems.Settings;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UIElements;
using static SS3D.UI.SettingsPanel.PlayerSettingsPanel;
using static SS3D.UI.SettingsPanel.SettingsUi;

namespace SS3D.UI.SettingsPanel
{
    /// <summary>The Audio tab's speech: the station AI's voice, on or off; and voice typing, on or off, which microphone, a test for it, and what letting go does.</summary>
    internal sealed class SettingsVoiceGroup
    {
        private const string SystemDefaultMicrophone = "System default";
        private const int MeterMilliseconds = 50;

        /// <summary>In the order of <see cref="StationVoiceStyle"/>.</summary>
        private static readonly string[] Styles = { "Natural", "Metallic", "Robotic", "Half robotic" };

        private static readonly string[] CheckOrSend = { "Check first", "Send" };

        private readonly PlayerSettingsPanel _panel;
        private readonly PlayerSettingsSubSystem _settings;

        public SettingsVoiceGroup(PlayerSettingsPanel panel, PlayerSettingsSubSystem settings)
        {
            _panel = panel;
            _settings = settings;
        }

        private PlayerVoiceSettings Voice => _settings.Settings.Voice;

        private static VoiceTypingSubSystem VoiceTyping => SubSystems.TryGet(out VoiceTypingSubSystem voice) ? voice : null;

        private static string ChatService => SubSystems.TryGet(out ServerSettingsService server) ? server.ChatService ?? string.Empty : string.Empty;

        private static StationVoiceSubSystem StationVoice => SubSystems.TryGet(out StationVoiceSubSystem station) ? station : null;

        private static bool NeedsModel => VoiceTyping is { IsModelInstalled: false };

        public static void StopMicrophoneTest()
        {
            if (VoiceTyping is { } voice) voice.StopTest();
        }

        public void Build()
        {
            VisualElement station = _panel.Group("Station AI");
            // Only on a server that has one: the answer is for the service that server uses.
            SettingRow heard = _panel.Segmented(station, "stationAiHears", "Hears my character", OffOn, () => _settings.Settings.AnswerTo(ChatService) == true ? 1 : 0, 0,
                i => _settings.AnswerAiService(ChatService, i == 1), () => new RowState(_settings.Settings.AnswerTo(ChatService) == true
                    ? "Your radio talk, and what you say to it, goes to an outside service as text. Turned back on during a round, it counts from the next."
                    : "Nothing you say or write is sent, so it can't answer you. Turned on during a round after an earlier no, it counts from the next."));
            heard.SetChanged(false);
            _panel.OnRefresh(() => heard.Root.style.display = ChatService.Length > 0 ? DisplayStyle.Flex : DisplayStyle.None);
            // The voice's licence asks that its users know these (chat-audio-screens.md).
            VisualElement rules = Element(station, "settings-panel__fine-print");
            rules.name = "settings-stationVoiceRules";
            Text(rules, "By using this voice you agree never to use it to harm, deceive or pose as anyone.", "settings-panel__fine-print-text");
            Text(rules, "<u>All its rules</u>", "settings-panel__fine-print-link").AddManipulator(new Clickable(StationVoiceSubSystem.OpenLicence));
            _panel.Segmented(station, "stationVoice", "Speaks out loud", OffOn, () => Voice.StationVoice ? 1 : 0, 1,
                i => SetStationVoice(i == 1), () => new RowState("A computer-generated voice, made on your own computer. Without it you read what it says."));
            SettingRow style = _panel.Segmented(station, "stationVoiceStyle", "How it sounds", Styles, () => (int)Voice.StationVoiceStyle, 0,
                i => _settings.SetStationVoiceStyle((StationVoiceStyle)i), () => new RowState("Only for you. It changes from its next line."));
            SettingRow sample = _panel.Row(station, "stationVoiceSample", "Try it");
            sample.SetChanged(false);
            sample.SetNote("It says a few words in the sound you picked.", NoteTone.Secondary, false);
            ActionButton(sample.Control, "settings-stationVoiceSample", "HEAR IT", () =>
            {
                if (StationVoice is { } speaker) speaker.PlaySample();
            });
            _panel.OnRefresh(() =>
            {
                rules.style.display = Voice.StationVoice ? DisplayStyle.Flex : DisplayStyle.None;
                style.Root.style.display = Voice.StationVoice ? DisplayStyle.Flex : DisplayStyle.None;
                sample.Root.style.display = Voice.StationVoice && StationVoice is { IsModelInstalled: true } ? DisplayStyle.Flex : DisplayStyle.None;
            });
            ModelRow(station, "stationVoiceModel", "Its voice", () => StationVoice is { } speaker ? speaker.ModelDownload : null,
                () => Voice.StationVoice && StationVoice is { IsModelInstalled: false },
                $"Downloads once ({StationVoiceSubSystem.ModelMegabytes} MB), by itself when you join a server with a station AI.", () => SetStationVoice(false));

            VisualElement group = _panel.Group("Voice typing");
            _panel.Segmented(group, "voiceTyping", "Voice typing", OffOn, () => Voice.Enabled ? 1 : 0, 0,
                i =>
                {
                    StopMicrophoneTest();
                    _settings.SetVoiceTyping(i == 1);
                }, VoiceTypingState);

            ModelRow(group, "voiceModel", "Speech model", () => VoiceTyping is { } typing ? typing.ModelDownload : null, () => Voice.Enabled && NeedsModel,
                $"Voice typing needs this once: a {VoiceModelDownload.Megabytes} MB download.");

            // The rest only matters while it's on and has its model.
            VisualElement details = new();
            group.Add(details);
            MicrophoneRow(details);
            MicrophoneTestRow(details);
            _panel.Segmented(details, "voiceSend", "When you let go", CheckOrSend, () => Voice.SendOnRelease ? 1 : 0, 0,
                i => _settings.SetVoiceSendOnRelease(i == 1),
                () => new RowState(Voice.SendOnRelease
                    ? "Your words are said right away, mistakes and all."
                    : "Your words go in the chat box, so you can fix them before you send."));
            _panel.OnRefresh(() => details.style.display = Voice.Enabled && !NeedsModel ? DisplayStyle.Flex : DisplayStyle.None);
        }

        /// <summary>Turning it on gets the voice, and turning it off stops a download under way.</summary>
        private void SetStationVoice(bool on)
        {
            _settings.SetStationVoice(on);
            if (StationVoice is not { } speaker) return;
            if (!on) speaker.ModelDownload.Cancel();
            else if (!speaker.IsModelInstalled) speaker.ModelDownload.Start();
        }

        private RowState VoiceTypingState()
        {
            if (Voice.Enabled && !NeedsModel && VoiceTyping is { Problem: { } problem }) return new RowState(problem, NoteTone.Warning);

            string key = SubSystems.TryGet(out InputSubSystem input) ? input.VoiceType.GetBindingDisplayString() : null;
            return new RowState((string.IsNullOrEmpty(key) ? "Hold its key (Controls)" : $"Hold {key}")
                + " and speak instead of typing; Tab meanwhile picks the channel. What you say never leaves your computer.");
        }

        /// <summary>Only there while something is on and its model isn't: how far the download is, and its button.</summary>
        /// <param name="cancel">What the button does during a download; null only stops it.</param>
        private SettingRow ModelRow(VisualElement group, string id, string title, Func<VoiceModelDownload> find, Func<bool> isNeeded, string offer, Action cancel = null)
        {
            SettingRow row = _panel.Row(group, id, title);
            row.SetChanged(false);
            VisualElement meter = Element(row.Control, "settings-panel__meter");
            VisualElement level = Element(meter, "settings-panel__meter-level");
            Button button = ActionButton(row.Control, "settings-" + id, "DOWNLOAD", () =>
            {
                if (find() is not { } download) return;

                if (download.IsRunning && cancel != null) cancel();
                else if (download.IsRunning) download.Cancel();
                else download.Start();
            });

            bool needed = isNeeded();
            void Show()
            {
                row.Root.style.display = isNeeded() ? DisplayStyle.Flex : DisplayStyle.None;
                if (find() is not { } download) return;

                button.text = download.State switch
                {
                    VoiceModelDownload.Stage.Downloading or VoiceModelDownload.Stage.Unpacking => "CANCEL",
                    VoiceModelDownload.Stage.Failed => "TRY AGAIN",
                    _ => "DOWNLOAD",
                };
                button.SetEnabled(download.State != VoiceModelDownload.Stage.Unpacking);
                meter.style.display = download.IsRunning ? DisplayStyle.Flex : DisplayStyle.None;
                level.style.width = Length.Percent(download.Progress * 100f);
                row.SetNote(download.State switch
                {
                    VoiceModelDownload.Stage.Downloading => $"Downloading, {Mathf.FloorToInt(download.Progress * 100f)} %.",
                    VoiceModelDownload.Stage.Unpacking => "Almost done.",
                    VoiceModelDownload.Stage.Failed => download.Problem,
                    _ => offer,
                }, download.State == VoiceModelDownload.Stage.Failed ? NoteTone.Warning : NoteTone.Secondary, false);
            }

            _panel.OnRefresh(Show);
            meter.schedule.Execute(() =>
            {
                Show();
                if (needed == isNeeded()) return;

                // It just arrived (or went): the other rows come or go with it.
                needed = isNeeded();
                _panel.Refresh();
            }).Every(MeterMilliseconds);
            return row;
        }

        private void MicrophoneRow(VisualElement group)
        {
            SettingRow row = _panel.Row(group, "voiceMicrophone", "Microphone");
            UiSelect select = new() { name = "settings-voiceMicrophone" };
            select.AddToClassList("settings-panel__select");
            row.Control.Add(select);
            select.RegisterValueChangedCallback(_ =>
            {
                StopMicrophoneTest();
                _settings.SetVoiceMicrophone(select.Index <= 0 ? string.Empty : select.value);
            });

            _panel.OnRefresh(() =>
            {
                string picked = Voice.Microphone;
                IReadOnlyList<string> connected = VoiceMicrophone.Available;
                bool missing = picked.Length > 0 && !connected.Contains(picked);
                // A pick that is unplugged stays in the list, so it comes back with the microphone.
                select.Choices = connected.Prepend(SystemDefaultMicrophone).Concat(missing ? new string[] { picked } : Array.Empty<string>()).ToList();
                select.SetValueWithoutNotify(picked.Length == 0 ? SystemDefaultMicrophone : picked);
                row.SetChanged(picked.Length > 0);
                if (connected.Count == 0) row.SetNote("No microphone found.", NoteTone.Warning, false);
                else if (missing) row.SetNote("Not connected, so the system default is used.", NoteTone.Warning, false);
                else row.SetNote("A Bluetooth headset’s own microphone can make the game sound worse.", NoteTone.Secondary, false);
            });
        }

        private void MicrophoneTestRow(VisualElement group)
        {
            SettingRow row = _panel.Row(group, "voiceTest", "Test microphone");
            row.SetChanged(false);
            row.SetNote("The bar moves when it hears you.", NoteTone.Secondary, false);
            VisualElement meter = Element(row.Control, "settings-panel__meter");
            VisualElement level = Element(meter, "settings-panel__meter-level");
            Button toggle = ActionButton(row.Control, "settings-voiceTest", "TEST", () =>
            {
                VoiceTypingSubSystem voice = VoiceTyping;
                if (voice == null) return;

                if (voice.IsTesting) voice.StopTest();
                else if (!voice.StartTest()) row.SetNote("No microphone would start.", NoteTone.Warning, false);
            });

            meter.schedule.Execute(() =>
            {
                VoiceTypingSubSystem voice = VoiceTyping;
                bool testing = voice != null && voice.IsTesting;
                toggle.text = testing ? "STOP" : "TEST";
                level.style.width = Length.Percent(testing ? voice.TestLevel * 100f : 0f);
            }).Every(MeterMilliseconds);
            meter.RegisterCallback<DetachFromPanelEvent>(_ => StopMicrophoneTest());
        }
    }
}
