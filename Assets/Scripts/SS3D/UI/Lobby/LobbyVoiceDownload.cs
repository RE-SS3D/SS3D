using SS3D.Systems.Comms.Voice;
using UnityEngine;
using UnityEngine.UIElements;

namespace SS3D.UI.Lobby
{
    /// <summary>The sidebar's line about the station AI's voice while it downloads, or when it couldn't.</summary>
    public sealed class LobbyVoiceDownload
    {
        private readonly Label _line;

        public LobbyVoiceDownload(Label line)
        {
            _line = line;
            Show(VoiceModelDownload.Stage.Idle, 0f);
        }

        /// <param name="progress">How much has arrived, 0 to 1.</param>
        public void Show(VoiceModelDownload.Stage stage, float progress)
        {
            _line.text = stage switch
            {
                VoiceModelDownload.Stage.Downloading => $"Downloading AI voice, {Mathf.FloorToInt(progress * 100f)} %",
                VoiceModelDownload.Stage.Unpacking => "Unpacking AI voice…",
                VoiceModelDownload.Stage.Failed => "The AI’s voice didn’t download. Try again in Settings, under Audio.",
                _ => string.Empty,
            };
            _line.style.display = stage == VoiceModelDownload.Stage.Idle ? DisplayStyle.None : DisplayStyle.Flex;
            _line.EnableInClassList("lobby__voice-download--failed", stage == VoiceModelDownload.Stage.Failed);
        }
    }
}
