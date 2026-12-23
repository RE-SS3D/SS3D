using System;
using System.Linq;
using SS3D.Systems.Settings;
using SS3D.UI.Shell;
using UnityEngine;
using UnityEngine.UIElements;
using static SS3D.UI.SettingsPanel.SettingsUi;

namespace SS3D.UI.SettingsPanel
{
    /// <summary>The Display and Audio tabs: titled groups of rows, each a label, an optional note and a control.</summary>
    public sealed partial class PlayerSettingsPanel
    {
        internal static readonly string[] OffOn = { "Off", "On" };
        private static readonly string[] ShowHide = { "Show", "Hide" };
        private static readonly string[] WindowModes = { "Fullscreen", "Borderless", "Windowed" };
        private static readonly string[] Qualities = { "Low", "Medium", "High", "Ultra" };
        private static readonly string[] Upscalers = { "STP", "FSR 1", "Bilinear" };
        private static readonly string[] AntiAliasings = { "Off", "FXAA", "SMAA", "TAA" };

        private static readonly PlayerDisplaySettings DisplayDefaults = new();
        private static readonly PlayerAudioSettings AudioDefaults = new();

        private PlayerDisplaySettings Display => _settings.Settings.Display;
        /// <summary>The render scale, upscaler and anti-aliasing the picked preset starts with.</summary>
        private TierDefaults TierDefaults => PlayerDisplayPlan.DefaultsFor(Display.Quality);
        private PlayerAudioSettings Audio => _settings.Settings.Audio;

        internal enum NoteTone { Secondary = 0, Warning = 1, Steel = 2 }

        /// <summary>A row's note and lock, worked out on every refresh.</summary>
        internal readonly struct RowState
        {
            public readonly string Note;
            public readonly NoteTone Tone;
            public readonly bool Locked;
            public readonly int Effective;

            public RowState(string note, NoteTone tone = NoteTone.Secondary, bool locked = false, int effective = -1)
            {
                Note = note;
                Tone = tone;
                Locked = locked;
                Effective = effective;
            }
        }

        internal sealed class SettingRow
        {
            public VisualElement Root;
            public VisualElement Dot;
            public VisualElement Note;
            public Label NoteText;
            public VisualElement NoteLock;
            public VisualElement Control;

            public void SetChanged(bool changed) => Dot.style.display = changed ? DisplayStyle.Flex : DisplayStyle.None;

            public void SetNote(string text, NoteTone tone, bool locked)
            {
                Note.style.display = string.IsNullOrEmpty(text) ? DisplayStyle.None : DisplayStyle.Flex;
                NoteText.text = text ?? "";
                Note.EnableInClassList("settings-panel__note--warning", tone == NoteTone.Warning);
                Note.EnableInClassList("settings-panel__note--steel", tone == NoteTone.Steel);
                NoteLock.style.display = locked ? DisplayStyle.Flex : DisplayStyle.None;
            }
        }

        private void BuildDisplay()
        {
            VisualElement screen = Group("Screen");
            ResolutionRow(screen);
            Segmented(screen, "windowMode", "Window mode", WindowModes, () => (int)Display.WindowMode,
                (int)DisplayDefaults.WindowMode, i => _settings.SetWindowMode((PlayerWindowMode)i));
            Segmented(screen, "vsync", "VSync", OffOn, () => Display.VSync ? 1 : 0, DisplayDefaults.VSync ? 1 : 0,
                i => _settings.SetVSync(i == 1));
            int[] caps = PlayerDisplaySettings.FrameCaps;
            Segmented(screen, "frameCap", "Frame cap", caps.Select(c => c == 0 ? "Off" : c.ToString()).ToArray(),
                // VSync on ignores the cap, so the row reads Off; the saved cap returns when VSync goes off.
                () => Array.IndexOf(caps, Display.VSync ? 0 : Display.FrameCap), Array.IndexOf(caps, DisplayDefaults.FrameCap),
                i => _settings.SetFrameCap(caps[i]),
                () => Display.VSync ? new RowState("Not used while VSync is on.", locked: true) : default);

            VisualElement rendering = Group("Rendering");
            Segmented(rendering, "quality", "Quality preset", Qualities, () => (int)Display.Quality,
                (int)DisplayDefaults.Quality, i => _settings.SetQuality((PlayerQualityTier)i),
                () => new RowState("Ambient occlusion and glow. Low also starts at a lower render scale."));
            float[] scales = PlayerDisplaySettings.RenderScales;
            Segmented(rendering, "renderScale", "Render scale", scales.Select(s => Mathf.RoundToInt(s * 100f) + " %").ToArray(),
                () => Array.IndexOf(scales, Display.RenderScale), Array.IndexOf(scales, DisplayDefaults.RenderScale),
                i => _settings.SetRenderScale(scales[i]), defaultNow: () => Array.IndexOf(scales, TierDefaults.RenderScale));
            Segmented(rendering, "upscaler", "Upscaler", Upscalers, () => (int)Display.Upscaler,
                (int)DisplayDefaults.Upscaler, i => _settings.SetUpscaler((PlayerUpscaler)i), UpscalerState,
                () => (int)TierDefaults.Upscaler);
            Segmented(rendering, "antiAliasing", "Anti-aliasing", AntiAliasings, () => (int)Display.AntiAliasing,
                (int)DisplayDefaults.AntiAliasing, i => _settings.SetAntiAliasing((PlayerAntiAliasing)i), AntiAliasingState,
                () => (int)TierDefaults.AntiAliasing);

            VisualElement world = Group("World");
            Segmented(world, "classicWalls", "Classic walls", OffOn, () => Display.ClassicWalls ? 1 : 0,
                DisplayDefaults.ClassicWalls ? 1 : 0, i => _settings.SetClassicWalls(i == 1),
                () => new RowState("Lower walls, as in classic SS3D. Only changes what you see."));

            VisualElement camera = Group("Camera");
            Segmented(camera, "alternativeCamera", "Alternative controls", OffOn, () => Display.AlternativeCamera ? 1 : 0,
                DisplayDefaults.AlternativeCamera ? 1 : 0, i => _settings.SetAlternativeCamera(i == 1),
                () => new RowState("1 and 3 snap the view, middle-mouse stays a smooth turn, and zooming in looks ahead of your head."));

            VisualElement ui = Group("Interface");
            PercentSlider(ui, "uiScale", "UI scale", Mathf.RoundToInt(PlayerDisplaySettings.MinUiScale * 100f),
                Mathf.RoundToInt(PlayerDisplaySettings.MaxUiScale * 100f), () => Mathf.RoundToInt(Display.UiScale * 100f),
                Mathf.RoundToInt(DisplayDefaults.UiScale * 100f), v => _settings.SetUiScale(v / 100f), "Applies when you let go.",
                applyOnRelease: true);
            Segmented(ui, "showFps", "Show FPS counter", OffOn, () => Display.ShowFps ? 1 : 0, DisplayDefaults.ShowFps ? 1 : 0,
                i => _settings.SetShowFps(i == 1));
            Segmented(ui, "showPing", "Show ping", OffOn, () => Display.ShowPing ? 1 : 0, DisplayDefaults.ShowPing ? 1 : 0,
                i => _settings.SetShowPing(i == 1),
                () => new RowState("Round-trip time to the server, in the top-left corner."));
            Segmented(ui, "showHoverHints", "Hover hints", OffOn, () => Display.ShowHoverHints ? 1 : 0,
                DisplayDefaults.ShowHoverHints ? 1 : 0, i => _settings.SetShowHoverHints(i == 1),
                () => new RowState("Outline and name under the cursor. A key toggles it in game (Controls)."));
            Segmented(ui, "showLogIndicator", "Show log indicator", OffOn, () => Display.ShowLogIndicator ? 1 : 0,
                DisplayDefaults.ShowLogIndicator ? 1 : 0, i => _settings.SetShowLogIndicator(i == 1),
                () => new RowState("On-screen error and warning count, for bug reports."));
            Segmented(ui, "sendErrorReports", "Send error reports", OffOn, () => Display.SendErrorReports ? 1 : 0,
                DisplayDefaults.SendErrorReports ? 1 : 0, i => _settings.SetSendErrorReports(i == 1),
                () => new RowState("After an error, a lost connection or a crash, your game tells the server you play on: " +
                    "your recent warnings and errors, game version, OS and graphics card."));
            Segmented(ui, "oocColumnAlwaysVisible", "Always show OOC chat", OffOn, () => Display.OocColumnAlwaysVisible ? 1 : 0,
                DisplayDefaults.OocColumnAlwaysVisible ? 1 : 0, i => _settings.SetOocColumnAlwaysVisible(i == 1),
                () => new RowState("Keep recent out-of-character lines on the right edge instead of letting them fade."));
            OocFilterRow(ui, "oocColumnOoc", "OOC in the column", OocColumnFilter.Ooc, null);
            OocFilterRow(ui, "oocColumnLooc", "LOOC in the column", OocColumnFilter.Looc, null);
            OocFilterRow(ui, "oocColumnDead", "Dead chat in the column", OocColumnFilter.Dead,
                "Only ghosts, observers and admins see dead chat.");
            OocFilterRow(ui, "oocColumnAdmin", "Admin chat in the column", OocColumnFilter.Admin,
                "Only admins see admin chat. An admin's message to you always shows.");
        }

        /// <summary>Filters one channel out of the OOC column (comms.md §7); the lobby Chat tab still shows it.</summary>
        private void OocFilterRow(VisualElement group, string key, string label, OocColumnFilter channel, string note)
        {
            Segmented(group, key, label, ShowHide, () => (Display.OocColumnHidden & channel) != 0 ? 1 : 0,
                (DisplayDefaults.OocColumnHidden & channel) != 0 ? 1 : 0, i => _settings.SetOocColumnHidden(channel, i == 1),
                note == null ? null : (Func<RowState>)(() => new RowState(note)));
        }

        private RowState UpscalerState()
        {
            if (Display.Upscaler == PlayerUpscaler.Stp && !_settings.StpSupported)
                return new RowState("This GPU can’t run STP, so FSR 1 is used instead.", NoteTone.Warning);
            return Display.RenderScale >= 1f ? new RowState("Only upscales below 100 % render scale.") : default;
        }

        private RowState AntiAliasingState()
        {
            RenderPlan plan = PlayerDisplayPlan.Resolve(Display, _settings.StpSupported);
            if (!plan.AntiAliasingLocked) return default;
            string back = Display.AntiAliasing == PlayerAntiAliasing.Taa ? "." : "; " + AntiAliasings[(int)Display.AntiAliasing] + " comes back.";
            return new RowState("Locked to TAA: STP needs it. Pick FSR 1 or Bilinear to choose" + back, NoteTone.Steel, true,
                (int)plan.AntiAliasing);
        }

        private void BuildAudio()
        {
            VisualElement volume = Group("Volume");
            foreach ((PlayerVolume channel, string key, string label) in new (PlayerVolume, string, string)[]
            {
                (PlayerVolume.Master, "masterVolume", "Master"),
                (PlayerVolume.Music, "musicVolume", "Music"),
                (PlayerVolume.Sfx, "sfxVolume", "SFX"),
                (PlayerVolume.Ambience, "ambienceVolume", "Ambience"),
                (PlayerVolume.Personal, "personalVolume", "Personal"),
            })
            {
                PercentSlider(volume, key, label, 0, 100, () => Mathf.RoundToInt(Audio.Get(channel) * 100f),
                    Mathf.RoundToInt(AudioDefaults.Get(channel) * 100f), v => _settings.SetVolume(channel, v / 100f),
                    dimmed: () => Audio.MuteAll);
            }

            VisualElement muting = Group("Muting");
            Segmented(muting, "muteAll", "Mute all", OffOn, () => Audio.MuteAll ? 1 : 0, AudioDefaults.MuteAll ? 1 : 0,
                i => _settings.SetMuteAll(i == 1), () => new RowState("Silences output. Levels stay as set."));
            Segmented(muting, "muteUnfocused", "Mute when window unfocused", OffOn, () => Audio.MuteWhenUnfocused ? 1 : 0,
                AudioDefaults.MuteWhenUnfocused ? 1 : 0, i => _settings.SetMuteWhenUnfocused(i == 1));

            VisualElement menu = Group("Main menu");
            Segmented(menu, "menuMusic", "Menu music", OffOn, () => Audio.MenuMusic ? 1 : 0, AudioDefaults.MenuMusic ? 1 : 0,
                i => _settings.SetMenuMusic(i == 1), () => new RowState("Plays on the main menu and in the lobby."));

            new SettingsVoiceGroup(this, _settings).Build();
        }

        internal VisualElement Group(string title)
        {
            VisualElement group = Element(_body, "settings-panel__group");
            Text(group, title.ToUpperInvariant(), "settings-panel__group-title");
            return group;
        }

        internal SettingRow Row(VisualElement group, string key, string label)
        {
            SettingRow row = new() { Root = Element(group, "settings-panel__row") };
            row.Root.name = "settings-row-" + key;
            VisualElement copy = Element(row.Root, "settings-panel__row-copy");
            VisualElement line = Element(copy, "settings-panel__row-line");
            Text(line, label, "settings-panel__row-label");
            row.Dot = Element(line, "settings-panel__changed");
            row.Dot.tooltip = "Changed from default";
            row.Note = Element(copy, "settings-panel__note");
            row.NoteLock = LockIcon();
            row.Note.Add(row.NoteLock);
            row.NoteText = Text(row.Note, "", "settings-panel__note-text");
            row.Control = Element(row.Root, "settings-panel__control");
            return row;
        }

        /// <summary>One button per choice; a locked row shows its effective choice with a padlock and takes no clicks.</summary>
        internal void Segmented(VisualElement group, string key, string label, string[] options, Func<int> current, int defaultIndex,
            Action<int> pick, Func<RowState> state = null, Func<int> defaultNow = null)
        {
            SettingRow row = Row(group, key, label);
            row.Control.AddToClassList("settings-panel__segments");
            Button[] buttons = new Button[options.Length];
            VisualElement[] locks = new VisualElement[options.Length];
            for (int i = 0; i < options.Length; i++)
            {
                int index = i;
                Button button = new(() =>
                {
                    if (index != current()) pick(index);
                }) { name = $"settings-{key}-{i}" };
                button.AddToClassList("settings-panel__segment");
                locks[i] = LockIcon();
                button.Add(locks[i]);
                Label text = new(options[i]) { pickingMode = PickingMode.Ignore };
                text.AddToClassList("settings-panel__segment-text");
                button.Add(text);
                buttons[i] = button;
                row.Control.Add(button);
            }

            _refreshers.Add(() =>
            {
                int value = current();
                RowState s = state?.Invoke() ?? default;
                int shown = s.Locked && s.Effective >= 0 ? s.Effective : value;
                for (int i = 0; i < buttons.Length; i++)
                {
                    bool on = i == shown;
                    buttons[i].SetEnabled(!s.Locked);
                    buttons[i].EnableInClassList("settings-panel__segment--on", on && !s.Locked);
                    buttons[i].EnableInClassList("settings-panel__segment--locked-on", on && s.Locked);
                    buttons[i].EnableInClassList("settings-panel__segment--locked-off", !on && s.Locked);
                    locks[i].style.display = on && s.Locked ? DisplayStyle.Flex : DisplayStyle.None;
                }
                row.SetChanged(value != (defaultNow?.Invoke() ?? defaultIndex));
                row.SetNote(s.Note, s.Tone, s.Locked);
            });
        }

        /// <summary>A whole-percent slider with its value beside it; applies on every step of a drag.</summary>
        /// <param name="applyOnRelease">
        /// A drag shows its number as it goes and applies once the pointer lets go; a click or a key applies at once. For
        /// the UI scale, which rescales the panel the slider sits in (owner, 2026-12-16).
        /// </param>
        private void PercentSlider(VisualElement group, string key, string label, int min, int max, Func<int> current,
            int defaultValue, Action<int> changed, string note = null, Func<bool> dimmed = null, bool applyOnRelease = false)
        {
            SettingRow row = Row(group, key, label);
            row.Control.AddToClassList("settings-panel__slider-control");
            SliderInt slider = new(min, max) { name = "settings-" + key, value = current() };
            slider.AddToClassList("settings-panel__slider");
            VisualElement fill = new() { pickingMode = PickingMode.Ignore };
            fill.AddToClassList("settings-panel__slider-fill");
            slider.Q(className: "unity-base-slider__tracker")?.Add(fill);
            Label value = Text(row.Control, "", "settings-panel__mono settings-panel__slider-value");
            value.name = "settings-value-" + key;
            row.Control.Insert(0, slider);

            void Show(int v)
            {
                value.text = v + " %";
                fill.style.width = Length.Percent((v - min) * 100f / (max - min));
            }

            bool held = false;

            void Apply(int v)
            {
                if (v != current()) changed(v);
            }

            void Release()
            {
                if (!held) return;
                held = false;
                Apply(slider.value);
            }

            slider.RegisterValueChangedCallback(evt =>
            {
                Show(evt.newValue);
                if (!held) Apply(evt.newValue);
            });

            if (applyOnRelease)
            {
                // Trickle-down: the slider's dragger captures the pointer, so the press and release reach it first.
                slider.RegisterCallback<PointerDownEvent>(_ => held = true, TrickleDown.TrickleDown);
                slider.RegisterCallback<PointerUpEvent>(_ => Release(), TrickleDown.TrickleDown);
                slider.RegisterCallback<PointerCaptureOutEvent>(_ => Release(), TrickleDown.TrickleDown);
            }

            _refreshers.Add(() =>
            {
                // Mid-drag the slider shows where it is, not the setting it hasn't applied yet.
                int v = held ? slider.value : current();
                if (slider.value != v) slider.SetValueWithoutNotify(v);
                Show(v);
                value.EnableInClassList("settings-panel__slider-value--dim", dimmed?.Invoke() == true);
                row.SetChanged(v != defaultValue);
                row.SetNote(note, NoteTone.Secondary, false);
            });
        }

        /// <summary>
        /// A UiSelect rather than a DropdownField: Unity opens a DropdownField's list at the panel's root, and sizes it
        /// wrongly when an ancestor is scaled, as the main menu's and the lobby's roots are (UiReferenceScale).
        /// </summary>
        private void ResolutionRow(VisualElement group)
        {
            SettingRow row = Row(group, "resolution", "Resolution");
            UiSelect select = new() { name = "settings-resolution" };
            select.AddToClassList("settings-panel__select");
            row.Control.Add(select);
            Vector2Int[] choices = Array.Empty<Vector2Int>();
            select.RegisterValueChangedCallback(_ =>
            {
                int index = select.Index;
                if (index >= 0 && index < choices.Length && choices[index] != _settings.CurrentResolution)
                    _settings.SetResolution(choices[index]);
            });

            _refreshers.Add(() =>
            {
                Vector2Int current = _settings.CurrentResolution;
                choices = _settings.ResolutionChoices;
                if (Array.IndexOf(choices, current) < 0) choices = choices.Prepend(current).ToArray();
                select.Choices = choices.Select(ResolutionChoiceText).ToList();
                select.SetValueWithoutNotify(ResolutionChoiceText(current));
                row.SetChanged(current != _settings.NativeResolution);
                row.SetNote("Your monitor’s supported resolutions.", NoteTone.Secondary, false);
            });
        }

        private string ResolutionChoiceText(Vector2Int size) =>
            ResolutionText(size) + (size == _settings.NativeResolution ? " (native)" : "");

        private static string ResolutionText(Vector2Int size) => $"{size.x} × {size.y}";

        private static string ModeText(PlayerWindowMode mode) => WindowModes[(int)mode];
    }
}
