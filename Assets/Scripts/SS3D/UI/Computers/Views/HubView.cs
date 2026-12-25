using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using SS3D.Systems.Computers;
using SS3D.Systems.Computers.Apps;
using SS3D.Systems.IdAccess;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// The Software Hub: what is on the device and the room it takes, what can be got, by category, and a page for each app
    /// with what can be done with it, or why not. A data disk in the device has a page of its own.
    /// </summary>
    public sealed partial class HubView : ComputerAppView
    {
        private enum Page
        {
            Home,
            Installed,
            Category,
            Disk,
        }

        private HubReport _hub = new();
        private Page _page;
        private ComputerAppCategory _category;
        private string _app;

        public override string Id => HubApp.AppId;

        /// <summary>The installed apps are the device's, not the Hub's own.</summary>
        protected override bool ShowsDevice => true;

        public override bool Back()
        {
            if (_app != null)
            {
                Turn(_page, _category);
                return true;
            }

            if (_page == Page.Home)
            {
                return false;
            }

            Turn(Page.Home);
            return true;
        }

        internal static string ShortState(HubState state) => state switch
        {
            HubState.Installed => "Installed",
            HubState.Downloading => "Downloading",
            HubState.NotForThisDevice => "Not for this device",
            HubState.NoSignal => "No signal",
            HubState.NoAccess => "No access",
            HubState.NoSpace => "No space",
            _ => string.Empty,
        };

        protected override void Read(BinaryReader data) => _hub = HubReport.Read(data);

        protected override void Draw(ComputerPage page)
        {
            if (OnComputer)
            {
                DrawInstaller(page);
            }
            else if (_app != null && ComputerAppCatalog.TryGet(_app, out ComputerAppDefinition app))
            {
                DrawApp(page, app);
            }
            else if (_page == Page.Installed)
            {
                page.Title = "On this device";
                foreach (ComputerAppDefinition installed in Installed())
                {
                    page.AddRow(AppRow(installed, installed.IsSystem ? "System" : string.Empty));
                }
            }
            else if (_page == Page.Disk)
            {
                DrawDisk(page);
            }
            else if (_page == Page.Category)
            {
                page.Title = HubCategories.NameOf(_category);
                foreach (ComputerAppDefinition offered in Offered(_category))
                {
                    page.AddRow(AppRow(offered, ShortState(_hub.StateOf(offered.Id))));
                }
            }
            else
            {
                DrawHome(page);
            }
        }

        private void DrawHome(ComputerPage page)
        {
            page.AddRow(StorageRow(_hub.Used, _hub.Capacity));

            if (ComputerAppCatalog.TryGet(_hub.Downloading, out ComputerAppDefinition downloading))
            {
                page.AddRow(ComputerParts.Row(
                    ComputerParts.Icon("download", "pda-row__icon"),
                    ComputerParts.Two(downloading.DisplayName, ComputerParts.Gauge(_hub.Percent / 100f)),
                    Progress(),
                    () => Show(downloading)));
            }

            int installed = Installed().Count();
            page.AddRow(ComputerParts.Row("device", "On this device", installed == 1 ? "1 app" : installed + " apps", () => Turn(Page.Installed)));
            if (_hub.HasDisk)
            {
                int apps = _hub.DiskApps.Count;
                page.AddRow(ComputerParts.Row("disk", "Data disk", apps == 1 ? "1 app" : apps + " apps", () => Turn(Page.Disk)));
            }

            page.AddRow(ComputerParts.Head("Get apps"));
            if (!Device.HasSignal)
            {
                VisualElement none = ComputerParts.Box("pda-fact");
                none.Add(ComputerParts.Text("No signal", "pda-row__name"));
                page.AddRow(none);
                return;
            }

            foreach ((ComputerAppCategory category, string name, string icon) in HubCategories.All)
            {
                int count = Offered(category).Count();
                if (count > 0)
                {
                    page.AddRow(ComputerParts.Row(icon, name, count.ToString(), () => Turn(Page.Category, category)));
                }
            }
        }

        private void DrawDisk(ComputerPage page)
        {
            page.Title = "Data disk";
            if (!_hub.HasDisk)
            {
                page.Body.Add(ComputerParts.Prompt("No disk in the slot"));
                return;
            }

            page.AddRow(StorageRow(_hub.DiskUsed, _hub.DiskCapacity));
            foreach (string id in _hub.DiskApps)
            {
                if (ComputerAppCatalog.TryGet(id, out ComputerAppDefinition app))
                {
                    page.AddRow(AppRow(app, IsInstalled(app) ? "Installed" : string.Empty));
                }
            }

            page.AddRow(ComputerParts.Row("disk", "Eject disk", null, () =>
            {
                Send(HubApp.EjectDisk);
                Turn(Page.Home);
            }));
        }

        private void DrawApp(ComputerPage page, ComputerAppDefinition app)
        {
            page.Title = app.DisplayName;
            page.Body.AddToClassList("pda-page--padded");

            VisualElement words = ComputerParts.Box("pda-about__words");
            words.Add(ComputerParts.Text(app.Description, "pda-about__text"));
            words.Add(ComputerParts.Text($"{HubCategories.NameOf(app.Category)}, {InGq(app.Size)}", "pda-about__size"));
            VisualElement top = ComputerParts.Box("pda-about__top");
            top.Add(ComputerParts.Icon(app.Icon, "pda-about__icon"));
            top.Add(words);
            page.Body.Add(top);

            VisualElement state = ComputerParts.Box("pda-about__state");
            VisualElement end = ComputerParts.Box("pda-ends");
            page.Body.Add(state);
            page.Body.Add(end);
            AddState(app, state, end);
        }

        /// <summary>How things stand with the app, or why it can't be had, and buttons for what can be done with it.</summary>
        private void AddState(ComputerAppDefinition app, VisualElement state, VisualElement end)
        {
            if (_page == Page.Disk && _hub.HasDisk)
            {
                AddOnDisk(app, state, end);
                return;
            }

            if (IsInstalled(app))
            {
                AddInstalled(app, state, end);
                return;
            }

            HubState now = _hub.StateOf(app.Id);
            if (now == HubState.Downloading)
            {
                state.Add(ComputerParts.Gauge(_hub.Percent / 100f));
                state.Add(Note(Device.HasSignal ? $"Downloading, {_hub.Percent}%" : $"Waiting for a signal, {_hub.Percent}%"));
                end.Add(ComputerParts.Push("Cancel", () => Send(HubApp.Cancel)));
                return;
            }

            if (now != HubState.Available)
            {
                Label no = Note(WhyNot(app, now));
                no.AddToClassList("is-danger");
                state.Add(no);
                return;
            }

            end.Add(ComputerParts.Push("Download", () => Send(HubApp.Download, 0, app.Id)));
        }

        private void AddOnDisk(ComputerAppDefinition app, VisualElement state, VisualElement end)
        {
            HubState now = IsInstalled(app) ? HubState.Installed
                : (app.RunsOn & Device.Kind) == 0 ? HubState.NotForThisDevice
                : app.Size > _hub.Free ? HubState.NoSpace
                : HubState.Available;
            if (now == HubState.Available)
            {
                end.Add(ComputerParts.Push("Copy to device", () => Send(HubApp.CopyFromDisk, 0, app.Id)));
            }
            else
            {
                state.Add(Note(now == HubState.Installed ? "Already on this device" : WhyNot(app, now)));
            }

            ComputerTap remove = ComputerParts.AskingPush("Remove from disk", Again("remove"), () =>
            {
                Send(HubApp.RemoveFromDisk, 0, app.Id);
                Turn(Page.Disk);
            });
            remove.AddToClassList("pda-push--last");
            end.Add(remove);
        }

        private void AddInstalled(ComputerAppDefinition app, VisualElement state, VisualElement end)
        {
            if (app.Id != Id)
            {
                end.Add(ComputerParts.Push("Open", () => OpenApp(app.Id)));
            }

            if (app.IsSystem)
            {
                state.Add(Note("Part of the system: can't be removed"));
                return;
            }

            if (!string.IsNullOrEmpty(app.Keeps))
            {
                state.Add(Note($"Removing it deletes its {app.Keeps}"));
            }

            if (_hub.HasDisk && _hub.DiskApps.Contains(app.Id))
            {
                state.Add(Note("Also on the disk"));
            }
            else if (_hub.HasDisk && app.Size > _hub.DiskCapacity - _hub.DiskUsed)
            {
                state.Add(Note("Not enough space on the disk"));
            }
            else if (_hub.HasDisk)
            {
                end.Add(ComputerParts.Push("Copy to disk", () => Send(HubApp.CopyToDisk, 0, app.Id)));
            }

            ComputerTap remove = ComputerParts.AskingPush("Remove", Again("remove"), () =>
            {
                Send(HubApp.Remove, 0, app.Id);
                Turn(_page, _category);
            });
            remove.AddToClassList("pda-push--last");
            end.Add(remove);
        }

        private string WhyNot(ComputerAppDefinition app, HubState state) => state switch
        {
            HubState.NotForThisDevice => app.RunsOn == ComputerKinds.Pda ? "Only on a PDA" : "Only on a computer",
            HubState.NoAccess => $"Needs a card with {AccessNames(app.DownloadAccess)} access",
            HubState.NoSpace => "Not enough space",
            HubState.Busy when ComputerAppCatalog.TryGet(_hub.Downloading, out ComputerAppDefinition other) => $"Wait for {other.DisplayName} to finish",
            _ => ShortState(state),
        };

        private static string AccessNames(AccessLevel levels) =>
            string.Join(" or ", AccessLevelCatalog.AllEditableLevels.Where(entry => (entry.Level & levels) != 0).Select(entry => entry.DisplayName));

        /// <summary>/tg/'s unit of storage, the gigaquad.</summary>
        private static string InGq(int size) => size + " GQ";

        private static string UsedOf(int used, int capacity) => $"{used} of {InGq(capacity)} used";

        private static VisualElement StorageRow(int used, int capacity)
        {
            VisualElement storage = ComputerParts.Box("pda-fact");
            storage.Add(ComputerParts.Text("Storage", "pda-fact__name"));
            storage.Add(ComputerParts.Gauge(capacity > 0 ? (float)used / capacity : 0f));
            storage.Add(ComputerParts.Text(UsedOf(used, capacity), "pda-row__now"));
            return storage;
        }

        private bool IsInstalled(ComputerAppDefinition app) => (Device.Apps ?? Array.Empty<string>()).Contains(app.Id);

        private static Label Note(string text) => ComputerParts.Text(text, "pda-about__note");

        private string Progress() => Device.HasSignal ? _hub.Percent + "%" : $"No signal, {_hub.Percent}%";

        private VisualElement AppRow(ComputerAppDefinition app, string now) =>
            ComputerParts.Row(app.Icon, app.DisplayName, InGq(app.Size), now, () => Show(app));

        private IEnumerable<ComputerAppDefinition> Installed()
        {
            foreach (string id in Device.Apps ?? Array.Empty<string>())
            {
                if (ComputerAppCatalog.TryGet(id, out ComputerAppDefinition app))
                {
                    yield return app;
                }
            }
        }

        private IEnumerable<ComputerAppDefinition> Offered(ComputerAppCategory category) =>
            ComputerAppCatalog.All.Where(app => app.Category == category && _hub.States.ContainsKey(app.Id));

        private void Show(ComputerAppDefinition app)
        {
            _app = app.Id;
            TurnPage();
        }

        private void Turn(Page page, ComputerAppCategory category = ComputerAppCategory.System)
        {
            _app = null;
            _page = page;
            _category = category;
            TurnPage();
        }
    }
}
