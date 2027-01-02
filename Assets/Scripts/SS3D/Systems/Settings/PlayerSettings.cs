using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Settings
{
    /// <summary>
    /// Client-local machine options (2026-10_player-settings). Plain data: <see cref="PlayerSettingsSubSystem"/>
    /// applies it and <see cref="PlayerSettingsStore"/> persists it. Field initializers are the first-launch
    /// defaults (Decision 14), and also fill keys a saved file lacks.
    /// </summary>
    [Serializable]
    public sealed class PlayerSettings
    {
        public const int CurrentVersion = 2;

        private const int MaxAiServices = 20;

        /// <summary>File format version (Decision 2). Bump with a migration when a field changes meaning.</summary>
        public int Version = CurrentVersion;
        public PlayerAudioSettings Audio = new();
        public PlayerDisplaySettings Display = new();
        public PlayerControlsSettings Controls = new();
        public PlayerVoiceSettings Voice = new();
        /// <summary>The language model services the player agreed to send their chat to (ai-cyborgs.md §9).</summary>
        public List<string> AiServices = new();
        /// <summary>Those the player chose to play without sending anything they say or write.</summary>
        public List<string> RefusedAiServices = new();

        /// <summary>Whether what the player says may go to <paramref name="service"/>; null while they haven't answered.</summary>
        public bool? AnswerTo(string service) => Has(AiServices, service) ? true : Has(RefusedAiServices, service) ? false : null;

        public void AnswerAiService(string service, bool allows)
        {
            if (string.IsNullOrEmpty(service)) return;
            foreach (List<string> answers in new[] { AiServices, RefusedAiServices })
                answers.RemoveAll(known => string.Equals(known, service, StringComparison.OrdinalIgnoreCase));
            List<string> chosen = allows ? AiServices : RefusedAiServices;
            chosen.Add(service);
            if (chosen.Count > MaxAiServices) chosen.RemoveAt(0);
        }

        private static bool Has(List<string> services, string service) =>
            services.Exists(known => string.Equals(known, service, StringComparison.OrdinalIgnoreCase));

        /// <summary>Pulls hand-edited or stale values back into range after a load.</summary>
        public void Sanitize()
        {
            Audio ??= new PlayerAudioSettings();
            Audio.Sanitize();
            Display ??= new PlayerDisplaySettings();
            Display.Sanitize();
            Controls ??= new PlayerControlsSettings();
            Controls.Sanitize();
            Voice ??= new PlayerVoiceSettings();
            Voice.Sanitize();
            AiServices ??= new List<string>();
            RefusedAiServices ??= new List<string>();
        }
    }

    /// <summary>The five volume sliders: Master plus the audio.md §7 categories.</summary>
    public enum PlayerVolume
    {
        Master,
        Music,
        Sfx,
        Ambience,
        Personal,
    }

    /// <summary>Linear 0..1 volumes per audio.md §7 category, the two mutes (Decision 4) and main menu music.</summary>
    [Serializable]
    public sealed class PlayerAudioSettings
    {
        // Placeholder levels; balancing them is out of scope (audio.md §10).
        public float Master = DefaultVolume;
        public float Music = DefaultVolume;
        public float Sfx = DefaultVolume;
        public float Ambience = DefaultVolume;
        public float Personal = DefaultVolume;
        public bool MuteAll;
        public bool MuteWhenUnfocused = true;
        /// <summary>The main menu's music bed; nothing else plays music there, and rounds ignore it.</summary>
        public bool MenuMusic = true;

        public float Get(PlayerVolume volume) => volume switch
        {
            PlayerVolume.Master => Master,
            PlayerVolume.Music => Music,
            PlayerVolume.Sfx => Sfx,
            PlayerVolume.Ambience => Ambience,
            _ => Personal,
        };

        public void Set(PlayerVolume volume, float value)
        {
            value = Volume(value);
            switch (volume)
            {
                case PlayerVolume.Master: Master = value; break;
                case PlayerVolume.Music: Music = value; break;
                case PlayerVolume.Sfx: Sfx = value; break;
                case PlayerVolume.Ambience: Ambience = value; break;
                default: Personal = value; break;
            }
        }

        internal void Sanitize()
        {
            Master = Volume(Master);
            Music = Volume(Music);
            Sfx = Volume(Sfx);
            Ambience = Volume(Ambience);
            Personal = Volume(Personal);
        }

        private static float Volume(float value) => float.IsNaN(value) ? DefaultVolume : Mathf.Clamp01(value);

        private const float DefaultVolume = 0.8f;
    }

    public enum PlayerWindowMode { Fullscreen, Borderless, Windowed }

    public enum PlayerQualityTier { Low, Medium, High, Ultra }

    public enum PlayerUpscaler { Stp, Fsr1, Bilinear }

    public enum PlayerAntiAliasing { Off, Fxaa, Smaa, Taa }

    /// <summary>The chat window's channels as flags: bit <c>1 &lt;&lt; (int)OocChannel</c>, so the two stay in step.</summary>
    [System.Flags]
    public enum OocColumnFilter { None = 0, Ooc = 1 << 0, Looc = 1 << 1, Admin = 1 << 2, Dead = 1 << 3, Action = 1 << 5, Local = 1 << 6, Radio = 1 << 7 }

    /// <summary>Display tab values (Decisions 5–8). 0×0 resolution means the display's native size.</summary>
    [Serializable]
    public sealed class PlayerDisplaySettings
    {
        /// <summary>Frame cap choices; 0 is Off.</summary>
        public static readonly int[] FrameCaps = { 0, 30, 60, 120, 144, 240 };

        /// <summary>Render scale choices, 100 / 77 / 67 / 50 % (Decision 7).</summary>
        public static readonly float[] RenderScales = { 1f, 0.77f, 0.67f, 0.5f };

        public const float MinUiScale = 0.75f;
        public const float MaxUiScale = 1.5f;
        public const float UiScaleStep = 0.01f;

        public int ResolutionWidth;
        public int ResolutionHeight;
        public PlayerWindowMode WindowMode = PlayerWindowMode.Borderless;
        public bool VSync = true;
        public int FrameCap;
        public PlayerQualityTier Quality = PlayerQualityTier.High;
        public float RenderScale = 1f;
        public PlayerUpscaler Upscaler = PlayerUpscaler.Stp;
        public PlayerAntiAliasing AntiAliasing = PlayerAntiAliasing.Smaa;
        public float UiScale = 1f;
        /// <summary>Small frame-rate readout in the screen corner; off by default.</summary>
        public bool ShowFps;
        /// <summary>Round-trip time to the server under the FPS readout; off by default. Shows "Host" when this client is the server.</summary>
        public bool ShowPing;
        /// <summary>The console's info/warning/error counter on the screen edge, for players without a debugger; off by default.</summary>
        public bool ShowLogIndicator;
        /// <summary>
        /// Lets the game send a report to the server by itself after an exception, a lost connection or a crash
        /// (<c>ClientAutoReports</c>); on by default.
        /// </summary>
        public bool SendErrorReports = true;
        /// <summary>
        /// Keeps the out-of-character column showing its recent lines instead of fading them (comms.md §7); off by
        /// default, so the column is empty when nothing new is said.
        /// </summary>
        public bool OocColumnAlwaysVisible;
        /// <summary>The key hints under the chat box (comms.md §5); on by default.</summary>
        public bool ShowChatHints = true;
        /// <summary>
        /// The channels this player has filtered out of the column (comms.md §7); none by default.
        /// Server notices and an admin's message to the player always show.
        /// </summary>
        public OocColumnFilter OocColumnHidden;
        /// <summary>Where the OOC column's tab sits: its centre as a fraction of the screen. Dragging the tab moves it.</summary>
        public UnityEngine.Vector2 OocColumnTabPosition = DefaultOocColumnTabPosition;
        /// <summary>
        /// How tall the OOC column's open panel is, as a fraction of the screen: dragging its far edge sets it. 0, the
        /// default, takes all the room from the tab to the screen's edge.
        /// </summary>
        public float OocColumnHeight;

        /// <summary>
        /// The tab's home: the middle of the right edge, over the vitals column (main-hud.md §4). Was (1, 0.6) until the
        /// vitals column came in under it (owner, 2026-12-14).
        /// </summary>
        public static readonly UnityEngine.Vector2 DefaultOocColumnTabPosition = new(1f, 0.5f);

        /// <summary>The tab's home before 2026-12-14; a tab saved there moves to the new one (<see cref="Sanitize"/>).</summary>
        private static readonly UnityEngine.Vector2 FormerOocColumnTabPosition = new(1f, 0.6f);
        /// <summary>
        /// Walls at classic SS3D height (2.07 m) instead of RE:SS3D's 2.59 m, with the lights on them lowered to
        /// match. Only what this player sees; off by default.
        /// </summary>
        public bool ClassicWalls;
        /// <summary>
        /// The outline on whatever the cursor is over and the name label beside it. Off by default (owner's call
        /// 2026-12-05: hold-to-examine on Shift is enough); a hotkey toggles it in game (Controls: Toggle Hints).
        /// Holding examine still shows the detailed read.
        /// </summary>
        public bool ShowHoverHints;
        /// <summary>
        /// A flash darkens the view instead of whiting it out (/tg/ <c>darkened_flash</c>), for players whom sudden light
        /// harms or bothers; off by default. It costs them as much sight.
        /// </summary>
        public bool DarkFlashes;
        /// <summary>
        /// Alternative camera controls: 1 and 3 snap the camera, a middle-mouse hold is a pure smooth rotate, and zooming in
        /// looks a little past the head. On by default (owner's call 2026-12-05).
        /// </summary>
        public bool AlternativeCamera = true;

        public static float SnapUiScale(float value)
        {
            if (float.IsNaN(value)) return 1f;
            float snapped = Mathf.Round(Mathf.Clamp(value, MinUiScale, MaxUiScale) / UiScaleStep) * UiScaleStep;
            return (float)Math.Round(snapped, 2);
        }

        internal void Sanitize()
        {
            if (ResolutionWidth <= 0 || ResolutionHeight <= 0) ResolutionWidth = ResolutionHeight = 0;
            WindowMode = Defined(WindowMode, PlayerWindowMode.Borderless);
            Quality = Defined(Quality, PlayerQualityTier.High);
            Upscaler = Defined(Upscaler, PlayerUpscaler.Stp);
            AntiAliasing = Defined(AntiAliasing, PlayerAntiAliasing.Smaa);
            FrameCap = Nearest(FrameCaps, FrameCap);
            RenderScale = float.IsNaN(RenderScale) ? 1f : Nearest(RenderScales, RenderScale);
            UiScale = SnapUiScale(UiScale);

            // Settings store every field, so a tab never dragged was saved at the old home: it follows the dock. A tab
            // dragged anywhere else keeps its place.
            if (OocColumnTabPosition == FormerOocColumnTabPosition) OocColumnTabPosition = DefaultOocColumnTabPosition;
            OocColumnHeight = float.IsNaN(OocColumnHeight) ? 0f : Mathf.Clamp01(OocColumnHeight);
        }

        private static T Defined<T>(T value, T fallback) where T : struct, Enum =>
            Enum.IsDefined(typeof(T), value) ? value : fallback;

        private static int Nearest(int[] choices, int value)
        {
            int best = choices[0];
            foreach (int choice in choices)
                if (Math.Abs(choice - value) < Math.Abs(best - value)) best = choice;
            return best;
        }

        private static float Nearest(float[] choices, float value)
        {
            float best = choices[0];
            foreach (float choice in choices)
                if (Math.Abs(choice - value) < Math.Abs(best - value)) best = choice;
            return best;
        }
    }

    /// <summary>
    /// Voice typing (comms.md §5): hold a key and speak instead of typing in chat; and the station's own voice (§8). On
    /// the Audio tab.
    /// </summary>
    [Serializable]
    public sealed class PlayerVoiceSettings
    {
        /// <summary>Off by default: nothing opens the microphone until the player asks for it.</summary>
        public bool Enabled;
        /// <summary>The microphone's name; empty is the system default.</summary>
        public string Microphone = string.Empty;
        /// <summary>Sends the line when the key is let go, instead of leaving it in the compose box to check.</summary>
        public bool SendOnRelease;
        /// <summary>The station AI speaks out loud. On by default: its voice downloads by itself once the player has agreed to play with an AI.</summary>
        public bool StationVoice = true;
        /// <summary>How that voice sounds to this player.</summary>
        public StationVoiceStyle StationVoiceStyle;

        internal void Sanitize()
        {
            Microphone ??= string.Empty;
            if (!Enum.IsDefined(typeof(StationVoiceStyle), StationVoiceStyle)) StationVoiceStyle = StationVoiceStyle.Natural;
        }
    }

    /// <summary>
    /// Controls tab values (Decisions 2, 9–11). Overrides are <c>SaveBindingOverridesAsJson</c> output: one string for
    /// the generated Controls asset, one for InputSubSystem's code-defined System map. Empty means defaults.
    /// </summary>
    [Serializable]
    public sealed class PlayerControlsSettings
    {
        public string BindingOverrides = string.Empty;
        public string SystemBindingOverrides = string.Empty;

        internal void Sanitize()
        {
            BindingOverrides ??= string.Empty;
            SystemBindingOverrides ??= string.Empty;
        }
    }
}
