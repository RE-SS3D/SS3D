using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>The device's settings, as an old phone's: a list whose lines open pages (pda.md §3).</summary>
    public sealed partial class SettingsView : ComputerAppView
    {
        private List<string> _levels = new();
        private Page _open = Page.List;

        private enum Page
        {
            List = 0,
            Theme = 1,
            Light = 2,
            Alerts = 3,
            IdCard = 4,
            About = 5,
        }

        public override string Id => SettingsApp.AppId;

        protected override bool ShowsDevice => true;

        public override bool Back()
        {
            if (_open == Page.List)
            {
                return false;
            }

            Turn(Page.List);
            return true;
        }

        protected override void Read(BinaryReader data) => _levels = SettingsApp.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (OnComputer)
            {
                DrawDialog(page);
                return;
            }

            switch (_open)
            {
                case Page.Theme:
                    page.Title = "Theme";
                    DrawThemes(page);
                    break;
                case Page.Light:
                    page.Title = "Light";
                    DrawLight(page);
                    break;
                case Page.Alerts:
                    page.Title = "Alerts";
                    page.AddRow(ComputerParts.Choice("On", !Device.Muted, true, () => Send(SettingsApp.SetMuted, 0)));
                    page.AddRow(ComputerParts.Choice("Muted", Device.Muted, true, () => Send(SettingsApp.SetMuted, 1)));
                    break;
                case Page.IdCard:
                    page.Title = "ID card";
                    DrawCard(page.Body);
                    break;
                case Page.About:
                    page.Title = "About";
                    foreach (VisualElement fact in Facts())
                    {
                        page.AddRow(fact);
                    }

                    break;
                default:
                    DrawList(page);
                    break;
            }
        }

        private IEnumerable<VisualElement> Facts()
        {
            yield return ComputerParts.Fact("Device", Device.DeviceName);
            yield return ComputerParts.Fact("System", ComputerBoot.SystemName);
            yield return ComputerParts.Fact("User", Device.HasCard ? $"{Device.UserName} ({Device.UserDepartment})" : "No ID card");
            yield return ComputerParts.Fact("Network", OnComputer ? "Wired" : Device.HasSignal ? "Good signal" : "No signal");
        }

        private void DrawList(ComputerPage page)
        {
            ComputerThemes.TryGet(Device.Theme, out ComputerTheme theme);
            page.AddRow(ComputerParts.Row("theme", "Theme", theme.DisplayName, () => Turn(Page.Theme)));
            page.AddRow(ComputerParts.Row("light", "Light", Device.LightOn ? "On" : "Off", () => Turn(Page.Light)));
            page.AddRow(ComputerParts.Row("alerts", "Alerts", Device.Muted ? "Muted" : "On", () => Turn(Page.Alerts)));
            page.AddRow(ComputerParts.Row("card", "ID card", !Device.HasCard ? "None" : Device.CardIsWorn ? "On you" : "Inserted", () => Turn(Page.IdCard)));
            page.AddRow(ComputerParts.Row("about", "About", null, () => Turn(Page.About)));
            page.AddRow(ComputerParts.AskingRow("shut-down", "Shut down", Again("shut down"), () => Send(SettingsApp.ShutDown)));
        }

        private void DrawThemes(ComputerPage page)
        {
            for (int i = 0; i < ComputerThemes.All.Count; i++)
            {
                int theme = i;
                page.AddRow(ComputerParts.Choice(ComputerThemes.All[i].DisplayName, Device.Theme == i, true,
                    () => Send(SettingsApp.SetTheme, theme), Preview(ComputerThemes.All[i].Id)));
            }
        }

        private void DrawLight(ComputerPage page)
        {
            page.AddRow(ComputerParts.Choice("Light on", Device.LightOn, false, () => Send(SettingsApp.SetLight, Device.LightOn ? 0 : 1)));
            page.AddRow(ComputerParts.Head("Colour"));
            VisualElement pairs = ComputerParts.Box("pda-pairs");
            for (int i = 0; i < ComputerLightColours.All.Count; i++)
            {
                int colour = i;
                VisualElement lamp = ComputerParts.Box("pda-lamp", ComputerParts.LampClass(i));
                pairs.Add(ComputerParts.Choice(ComputerLightColours.All[i].Name, Device.LightColour == i, true,
                    () => Send(SettingsApp.SetLightColour, colour), lamp));
            }

            page.AddRow(pairs);
        }

        // The levels are read-only: only an access console changes them (id-access.md §7).
        private void DrawCard(VisualElement body)
        {
            VisualElement slot = ComputerParts.Box("pda-slot");
            VisualElement card = ComputerParts.Box("pda-card");
            slot.Add(card);
            body.Add(slot);
            if (!Device.HasCard)
            {
                card.AddToClassList("pda-card--none");
                card.Add(ComputerParts.Text("No ID card"));
                return;
            }

            VisualElement photo = ComputerParts.Box("pda-card__photo");
            photo.Add(ComputerParts.Icon("user", "pda-card__person"));
            VisualElement words = ComputerParts.Box("pda-card__words");
            words.Add(ComputerParts.Text(Device.UserName, "pda-card__name"));
            words.Add(ComputerParts.Text(Device.UserJob, "pda-card__job"));
            VisualElement inside = ComputerParts.Box("pda-card__body");
            inside.Add(photo);
            inside.Add(words);
            card.Add(ComputerParts.Box("pda-card__stripe"));
            card.Add(inside);
            if (!Device.CardIsWorn)
            {
                slot.Add(ComputerParts.Push("Eject card", () => Send(SettingsApp.EjectCard)));
            }

            VisualElement access = ComputerParts.Box("pda-access");
            access.Add(ComputerParts.Head("Access"));
            PullList levels = new("pda-access__levels");
            VisualElement pairs = ComputerParts.Box("pda-pairs");
            foreach (string name in _levels)
            {
                VisualElement level = ComputerParts.Box("pda-level");
                level.Add(ComputerParts.Icon("key", "pda-level__key"));
                level.Add(ComputerParts.Text(name));
                pairs.Add(level);
            }

            levels.Add(pairs);
            access.Add(levels);
            body.Add(access);
        }

        /// <summary>A theme's screen in small, drawn in its own colours.</summary>
        private static VisualElement Preview(string theme)
        {
            VisualElement small = ComputerParts.Box("pda-mini", "pda-theme--" + theme);
            VisualElement desk = ComputerParts.Box("pda-mini__desk");
            VisualElement window = ComputerParts.Box("pda-mini__window");
            window.Add(ComputerParts.Box("pda-mini__title"));
            desk.Add(ComputerParts.Box("pda-back__logo"));
            desk.Add(ComputerParts.Box("pda-mini__icon"));
            desk.Add(window);
            small.Add(ComputerParts.Box("pda-mini__bar"));
            small.Add(desk);
            small.Add(ComputerParts.Box("pda-mini__bar"));
            return small;
        }

        private void Turn(Page page)
        {
            _open = page;
            TurnPage();
        }
    }
}
