using System;
using System.IO;
using SS3D.Systems.Bots;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>The station's bots, a page for each with what it can be told, and one to pick a beacon from.</summary>
    public sealed class BotKeeperView : ComputerAppView
    {
        private BotKeeperReport _report = new();
        private int _bot;

        /// <summary>The order the beacon being picked is for, or 0.</summary>
        private MuleOrder _picking;
        private bool _naming;
        private string _number = string.Empty;

        public override string Id => BotKeeperApp.AppId;

        protected override bool KeepsPage => _naming;

        public override bool Back()
        {
            if (_picking != 0 || _naming)
            {
                Turn(_bot);
                return true;
            }

            if (_bot == 0)
            {
                return false;
            }

            Turn(0);
            return true;
        }

        protected override void Read(BinaryReader data) => _report = BotKeeperReport.Read(data);

        protected override void Draw(ComputerPage page)
        {
            BotKeeperBot bot = _report.Bots.Find(each => each.Id == _bot);
            if (bot == null)
            {
                _picking = 0;
                _naming = false;
                DrawList(page);
            }
            else if (_picking != 0)
            {
                DrawBeacons(page, _picking == MuleOrder.SetHome ? bot.Home : bot.Destination);
            }
            else if (_naming)
            {
                DrawNaming(page);
            }
            else if (bot.IsMule)
            {
                DrawMule(page, bot);
            }
            else
            {
                DrawBot(page, bot);
            }
        }

        private static string Charge(BotKeeperBot bot) => bot.Charge < 0 ? "No power cell" : $"{bot.Charge}%";

        private static string OrNone(string text) => string.IsNullOrEmpty(text) ? "None" : text;

        private void DrawList(ComputerPage page)
        {
            if (_report.Bots.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt(_report.HasCard ? "No bots found that this ID card has access to" : AskForCard));
                return;
            }

            foreach (BotKeeperBot bot in _report.Bots)
            {
                int id = bot.Id;
                page.AddRow(ComputerParts.Row(bot.IsMule ? "crate" : "chip", bot.Name, bot.Place, bot.Mode, () => Turn(id)));
            }
        }

        private void DrawMule(ComputerPage page, BotKeeperBot mule)
        {
            page.Title = mule.Name;
            page.AddRow(ComputerParts.Fact("Status", mule.Mode));
            page.AddRow(ComputerParts.Fact("Location", mule.Place));
            page.AddRow(ComputerParts.Measured("Charge", Charge(mule), Math.Max(0, mule.Charge) / 100f));
            page.AddRow(ComputerParts.Fact("Load", OrNone(mule.Load)));
            page.AddRow(ComputerParts.Row("signal", "Destination", mule.Destination, () => Pick(MuleOrder.SetDestination)));
            page.AddRow(ComputerParts.Row("signal", "Home", mule.Home, () => Pick(MuleOrder.SetHome)));
            page.AddRow(ComputerParts.Row("pencil", "Number", mule.Number, () => Name(mule.Number)));
            page.AddRow(ComputerParts.Choice("Switched on", mule.IsOn, false, () => Tell(MuleOrder.Power)));
            page.AddRow(ComputerParts.Choice("Auto-return home", mule.AutoReturn, false, () => Tell(MuleOrder.AutoReturn)));
            page.AddRow(ComputerParts.Choice("Auto-pickup crate", mule.AutoPickup, false, () => Tell(MuleOrder.AutoPickup)));
            page.AddRow(ComputerParts.Choice("Report delivery", mule.Reports, false, () => Tell(MuleOrder.Report)));

            VisualElement end = ComputerParts.Box("pda-ends");
            end.Add(ComputerParts.Push("Go", () => Tell(MuleOrder.Go)));
            end.Add(ComputerParts.Push("Stop", () => Tell(MuleOrder.Stop)));
            end.Add(ComputerParts.Push("Home", () => Tell(MuleOrder.Home)));
            ComputerTap unload = ComputerParts.Push("Unload", () => Tell(MuleOrder.Unload));
            unload.AddToClassList("pda-push--last");
            unload.SetEnabled(mule.Load.Length > 0);
            end.Add(unload);
            page.Body.Add(end);
        }

        private void DrawBot(ComputerPage page, BotKeeperBot bot)
        {
            page.Title = bot.Name;
            page.AddRow(ComputerParts.Fact("Status", bot.Mode));
            page.AddRow(ComputerParts.Fact("Location", bot.Place));
            page.AddRow(ComputerParts.Choice("Patrols", bot.Patrols, false, () => Send(BotKeeperApp.Patrol, _bot)));
        }

        private void DrawBeacons(ComputerPage page, string now)
        {
            page.Title = _picking == MuleOrder.SetHome ? "Home" : "Destination";
            if (_report.Beacons.Count == 0)
            {
                page.Body.Add(ComputerParts.Prompt("The station has no delivery beacons"));
            }

            foreach (string beacon in _report.Beacons)
            {
                page.AddRow(ComputerParts.Choice(beacon, beacon == now, true, () =>
                {
                    Send((byte)_picking, _bot, beacon);
                    Turn(_bot);
                }));
            }
        }

        private void DrawNaming(ComputerPage page)
        {
            page.Title = "Number";
            page.Body.AddToClassList("pda-page--padded");
            VisualElement line = ComputerParts.Box("pda-asked");
            line.Add(ComputerParts.Text("Number", "pda-fact__name"));
            line.Add(ComputerParts.Field(_number, MuleControls.MaxIdLength, false, text => _number = text));
            page.Body.Add(line);
            VisualElement end = ComputerParts.Box("pda-ends");
            ComputerTap save = ComputerParts.Push("Save", () =>
            {
                Send((byte)MuleOrder.Rename, _bot, _number);
                Turn(_bot);
            });
            save.AddToClassList("pda-push--last");
            end.Add(save);
            page.Body.Add(end);
        }

        private void Tell(MuleOrder order) => Send((byte)order, _bot);

        private void Pick(MuleOrder order)
        {
            _picking = order;
            TurnPage();
        }

        private void Name(string number)
        {
            _number = number;
            _naming = true;
            TurnPage();
        }

        private void Turn(int bot)
        {
            _bot = bot;
            _picking = 0;
            _naming = false;
            TurnPage();
        }
    }
}
