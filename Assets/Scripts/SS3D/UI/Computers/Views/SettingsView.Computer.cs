using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// On a computer, an old control panel: a dialog with tabs, where the theme and the sound wait for OK or Apply. The card
    /// comes out at once.
    /// </summary>
    public sealed partial class SettingsView
    {
        private static readonly string[] TabNames = { "Display", "Sounds", "ID card", "System" };

        private int _tab;

        // Null until something else than the device's own is picked.
        private int? _newTheme;
        private bool? _newMuted;

        private int Theme => _newTheme ?? Device.Theme;

        private bool Muted => _newMuted ?? Device.Muted;

        private void DrawDialog(ComputerPage page)
        {
            VisualElement body = ComputerProgramParts.Program(page);
            VisualElement sheet = ComputerProgramParts.Tabs(body, TabNames, _tab, tab =>
            {
                _tab = tab;
                TurnPage();
            });
            switch (_tab)
            {
                case 1:
                    DrawSounds(sheet);
                    break;
                case 2:
                    sheet.AddToClassList("pda-sheet--card");
                    DrawCard(sheet);
                    break;
                case 3:
                    DrawSystem(sheet);
                    break;
                default:
                    DrawDisplay(sheet);
                    break;
            }

            VisualElement end = ComputerParts.Box("pda-ends", "pda-ends--right");
            end.Add(ComputerParts.Push("OK", () =>
            {
                Apply();
                Close();
            }));
            end.Add(ComputerParts.Push("Cancel", Close));
            ComputerTap apply = ComputerParts.Push("Apply", Apply);
            apply.SetEnabled(Theme != Device.Theme || Muted != Device.Muted);
            end.Add(apply);
            body.Add(end);
        }

        private void DrawDisplay(VisualElement sheet)
        {
            VisualElement glass = ComputerParts.Box("pda-monitor__glass");
            glass.Add(Preview(ComputerThemes.All[Theme].Id));
            VisualElement around = ComputerParts.Box("pda-monitor__case");
            around.Add(glass);
            VisualElement monitor = ComputerParts.Box("pda-monitor");
            monitor.Add(around);
            monitor.Add(ComputerParts.Box("pda-monitor__neck"));
            monitor.Add(ComputerParts.Box("pda-monitor__foot"));

            VisualElement group = ComputerProgramParts.Group("Theme");
            PullList themes = new("pda-items");
            for (int i = 0; i < ComputerThemes.All.Count; i++)
            {
                int theme = i;
                themes.Add(ComputerProgramParts.Item(Theme == i, () => Pick(theme, _newMuted), ComputerParts.Text(ComputerThemes.All[i].DisplayName)));
            }

            group.Add(themes);
            sheet.AddToClassList("pda-sheet--across");
            sheet.Add(monitor);
            sheet.Add(group);
        }

        private void DrawSounds(VisualElement sheet)
        {
            VisualElement group = ComputerProgramParts.Group("Alerts");
            group.Add(ComputerParts.Choice("Play a sound when a message arrives", !Muted, false, () => Pick(_newTheme, !Muted)));
            sheet.Add(group);
        }

        private void DrawSystem(VisualElement sheet)
        {
            VisualElement facts = ComputerParts.Box("pda-system__facts");
            foreach (VisualElement fact in Facts())
            {
                facts.Add(fact);
            }

            VisualElement end = ComputerParts.Box("pda-ends");
            end.Add(ComputerParts.AskingPush("Shut down", Again("shut down"), () => Send(SettingsApp.ShutDown)));
            facts.Add(end);
            sheet.AddToClassList("pda-sheet--across");
            sheet.Add(ComputerParts.Icon("computer", "pda-system__icon"));
            sheet.Add(facts);
        }

        private void Pick(int? theme, bool? muted)
        {
            _newTheme = theme;
            _newMuted = muted;
            Redraw();
        }

        private void Apply()
        {
            if (Theme != Device.Theme)
            {
                Send(SettingsApp.SetTheme, Theme);
            }

            if (Muted != Device.Muted)
            {
                Send(SettingsApp.SetMuted, Muted ? 1 : 0);
            }

            _newTheme = null;
            _newMuted = null;
        }
    }
}
