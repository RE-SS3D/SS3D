using System;
using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>On a computer, a dialog with tabs, as old systems had for their programs: lists over the app picked in them.</summary>
    public sealed partial class HubView
    {
        private static readonly Page[] TabPages = { Page.Category, Page.Installed, Page.Disk };
        private static readonly string[] TabNames = { "Get apps", "On this device", "Data disk" };

        private void DrawInstaller(ComputerPage page)
        {
            if (_page == Page.Home)
            {
                _page = Page.Category;
            }

            if (_page == Page.Category && !Offered(_category).Any())
            {
                _category = HubCategories.All.Select(one => one.Category).FirstOrDefault(one => Offered(one).Any());
            }

            VisualElement body = ComputerProgramParts.Program(page);
            VisualElement sheet = ComputerProgramParts.Tabs(body, TabNames, Array.IndexOf(TabPages, _page), tab => Turn(TabPages[tab], _category));
            if (_page == Page.Disk && !_hub.HasDisk)
            {
                sheet.Add(ComputerParts.Prompt("No disk in the slot"));
            }
            else
            {
                DrawLists(sheet);
                DrawPicked(sheet);
            }

            VisualElement used = ComputerParts.Box("pda-room");
            used.Add(ComputerParts.Gauge(_hub.Capacity > 0 ? (float)_hub.Used / _hub.Capacity : 0f));
            used.Add(ComputerParts.Text(UsedOf(_hub.Used, _hub.Capacity)));
            body.Add(ComputerProgramParts.Status(used, ComputerParts.Text(Now())));
        }

        private string Now()
        {
            if (ComputerAppCatalog.TryGet(_hub.Downloading, out ComputerAppDefinition downloading))
            {
                return $"{downloading.DisplayName}: {Progress()}";
            }

            return _hub.HasDisk ? $"Data disk: {UsedOf(_hub.DiskUsed, _hub.DiskCapacity)}" : "Wired";
        }

        private void DrawLists(VisualElement sheet)
        {
            VisualElement lists = ComputerParts.Box("pda-install__lists");
            sheet.Add(lists);
            if (_page == Page.Category)
            {
                PullList kinds = new("pda-items", "pda-install__kinds");
                foreach ((ComputerAppCategory category, string name, string _) in HubCategories.All)
                {
                    if (Offered(category).Any())
                    {
                        kinds.Add(ComputerProgramParts.Item(category == _category, () => Turn(Page.Category, category), ComputerParts.Text(name)));
                    }
                }

                lists.Add(kinds);
            }

            PullList apps = ComputerProgramParts.Table(
                lists,
                ComputerProgramParts.Cell(string.Empty, "pda-cell--mark"),
                ComputerProgramParts.Cell("Name"),
                ComputerProgramParts.Cell("Size", "pda-cell--size"),
                ComputerProgramParts.Cell("State", "pda-cell--state"));
            foreach (ComputerAppDefinition app in Listed())
            {
                apps.Add(ComputerProgramParts.Item(
                    app.Id == _app,
                    () => Pick(app),
                    ComputerParts.Icon(app.Icon, "pda-cell--mark"),
                    ComputerProgramParts.Cell(app.DisplayName),
                    ComputerProgramParts.Cell(InGq(app.Size), "pda-cell--size"),
                    ComputerProgramParts.Cell(StateIn(app), "pda-cell--state")));
            }
        }

        private void DrawPicked(VisualElement sheet)
        {
            VisualElement picked = ComputerParts.Box("pda-install__app");
            sheet.Add(picked);
            VisualElement end = ComputerParts.Box("pda-install__end");
            if (Listed().FirstOrDefault(app => app.Id == _app) is { } chosen)
            {
                VisualElement words = ComputerParts.Box("pda-install__words");
                words.Add(ComputerParts.Text(chosen.DisplayName, "pda-install__name"));
                words.Add(ComputerParts.Text(chosen.Description, "pda-install__text"));
                AddState(chosen, words, end);
                picked.Add(ComputerParts.Icon(chosen.Icon, "pda-install__icon"));
                picked.Add(words);
            }
            else if (_page == Page.Disk)
            {
                end.AddToClassList("pda-push--last");
                end.Add(ComputerParts.Push("Eject disk", () => Send(HubApp.EjectDisk)));
            }

            picked.Add(end);
        }

        private IEnumerable<ComputerAppDefinition> Listed()
        {
            if (_page == Page.Installed)
            {
                return Installed();
            }

            return _page == Page.Disk
                ? ComputerAppCatalog.All.Where(app => _hub.DiskApps.Contains(app.Id))
                : Offered(_category);
        }

        private string StateIn(ComputerAppDefinition app) => _page switch
        {
            Page.Installed => app.IsSystem ? "System" : "Installed",
            Page.Disk => IsInstalled(app) ? "Installed" : string.Empty,
            _ => ShortState(_hub.StateOf(app.Id)),
        };

        private void Pick(ComputerAppDefinition app)
        {
            _app = app.Id;
            Redraw();
        }
    }
}
