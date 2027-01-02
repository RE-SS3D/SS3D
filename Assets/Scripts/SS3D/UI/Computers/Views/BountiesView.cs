using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Cargo.Bounties;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>
    /// The bounty terminal's program: a tab for the bounty of the card the computer goes by, as a contract on paper or the three
    /// to pick from, and one for the station's list. Beside both is the pad, with what stands on it now and what of it counts.
    /// </summary>
    public sealed class BountiesView : ComputerAppView
    {
        /// <summary>As many as are boxes to fill in on the contract; more are a bar.</summary>
        private const int MaxBoxes = 10;

        private static readonly string[] TabNames = { "Your bounty", "Station list" };

        private BountiesReport _bounties = new();
        private bool _forStation;
        private string _picked;
        private ComputerPane _tabs;
        private ComputerPane _main;
        private ComputerPane _pad;

        public override string Id => BountiesApp.AppId;

        private bool HasCard => _bounties.Card.Length > 0;

        private bool HasBounty => _bounties.Current.Name.Length > 0;

        protected override void Read(BinaryReader data) => _bounties = BountiesReport.Read(data);

        protected override void Refresh()
        {
            if (_main?.panel != null)
            {
                Fill();
            }
            else
            {
                Redraw();
            }
        }

        protected override void Draw(ComputerPage page)
        {
            VisualElement program = ComputerProgramParts.Program(page);
            program.AddToClassList("pda-shop");
            VisualElement bar = ComputerParts.Box("pda-shop__bar");
            _tabs = new ComputerPane("pda-shop__tabs");
            bar.Add(_tabs);
            VisualElement columns = ComputerParts.Box("pda-shop__columns");
            _main = new ComputerPane("pda-bounty");
            _pad = new ComputerPane("pda-side");
            columns.Add(_main);
            columns.Add(_pad);
            program.Add(bar);
            program.Add(columns);
            Fill();
        }

        private static string KeyOf(BountiesReport.Offer offer) => $"{offer.Name}\t{offer.Quantity}\t{offer.Ready}\t{offer.Reward}";

        private static string KeyOf(List<BountiesReport.Offer> offers) => string.Join("\n", offers.ConvertAll(KeyOf));

        private void Fill()
        {
            _tabs.Show(_forStation, pane => pane.Add(ComputerProgramParts.TabBar(TabNames, _forStation ? 1 : 0, OpenTab)));
            if (_forStation)
            {
                _main.Show((_bounties.HasList, KeyOf(_bounties.Station), _picked, _bounties.Served), FillStation);
            }
            else
            {
                _main.Show((HasCard, _bounties.HasPad, KeyOf(_bounties.Current), KeyOf(_bounties.Finished), KeyOf(_bounties.Choices), _bounties.Wait > 0),
                    FillOwn);
            }

            string goods = string.Join("\n", _bounties.Pad.ConvertAll(good => $"{good.Name}\t{good.Amount}\t{good.IsForCard}\t{good.IsForStation}"));
            _pad.Show((_forStation, HasCard, _bounties.HasPad, _bounties.Sending, _bounties.Status, KeyOf(_bounties.Current), _bounties.Station.Count, goods),
                FillPad);
        }

        private void FillOwn(ComputerPane pane)
        {
            if (!HasCard)
            {
                pane.Add(ComputerParts.Prompt("Welcome, valued employee. To begin, wear your ID card or insert it."));
                return;
            }

            if (_bounties.Choices.Count > 0)
            {
                pane.Add(ComputerParts.Text("Pick a contract. It goes on your ID card.", "pda-bounty__ask"));
                VisualElement sheets = ComputerParts.Box("pda-bounty__sheets");
                pane.Add(sheets);
                for (int i = 0; i < _bounties.Choices.Count; i++)
                {
                    int choice = i;
                    BountiesReport.Offer offer = _bounties.Choices[i];
                    ComputerTap sheet = new(() => Send(BountiesApp.Pick, choice), "pda-sheet-paper");
                    FillSheet(sheet, offer);
                    sheet.Add(ComputerParts.Text(offer.Required > 1 ? $"{offer.Required} wanted, {offer.Payout} cr" : $"{offer.Payout} cr", "pda-sheet-paper__pay"));
                    sheets.Add(sheet);
                }

                return;
            }

            bool isFinished = !HasBounty && _bounties.Finished.Name.Length > 0;
            if (HasBounty || isFinished)
            {
                pane.Add(Contract(isFinished ? _bounties.Finished : _bounties.Current, isFinished));
            }
            else
            {
                pane.Add(ComputerParts.Prompt("You have no bounty. Ask for one, and pick from three contracts."));
            }

            VisualElement end = ComputerParts.Box("pda-bounty__end");
            ComputerTap other = ComputerParts.Push(string.Empty, () => Send(BountiesApp.Offer));
            other.Clear();
            other.Add(ComputerParts.Clock(() => _bounties.Wait > 0 ? "New bounty in " + ComputerParts.Minutes(Left(_bounties.Wait))
                : HasBounty ? "Replace bounty" : "New bounty"));
            other.SetEnabled(_bounties.HasPad && _bounties.Wait == 0);
            end.Add(other);
            pane.Add(end);
        }

        private static void FillSheet(VisualElement sheet, BountiesReport.Offer offer)
        {
            sheet.Add(ComputerParts.Text("Central Command", "pda-sheet-paper__from"));
            sheet.Add(ComputerParts.Text(offer.Name, "pda-sheet-paper__name"));
            sheet.Add(ComputerParts.Text(offer.Description, "pda-sheet-paper__text"));
        }

        private static VisualElement Contract(BountiesReport.Offer bounty, bool isFinished)
        {
            VisualElement sheet = ComputerParts.Box("pda-sheet-paper", "pda-sheet-paper--one");
            FillSheet(sheet, bounty);
            int there = isFinished ? bounty.Required : bounty.Progress;
            if (bounty.Required <= MaxBoxes)
            {
                VisualElement boxes = ComputerParts.Box("pda-sheet-paper__boxes");
                sheet.Add(boxes);
                for (int i = 0; i < bounty.Required; i++)
                {
                    VisualElement box = ComputerParts.Box("pda-sheet-paper__box");
                    box.EnableInClassList("is-full", i < there);
                    box.EnableInClassList("is-ready", i >= there && i < there + bounty.Ready);
                    boxes.Add(box);
                }
            }
            else
            {
                sheet.Add(ComputerParts.Gauge((float)there / bounty.Required));
            }

            sheet.Add(ComputerParts.Text(isFinished ? "All delivered. Take the cube to Cargo, which sells it on the shuttle."
                : bounty.Ready > 0 ? $"{bounty.Quantity}, and {bounty.Ready} on the pad" : bounty.Quantity, "pda-sheet-paper__text"));
            if (isFinished)
            {
                sheet.Add(ComputerParts.Text("SHIPPED", "pda-sheet-paper__stamp"));
            }

            sheet.Add(ComputerParts.Text($"You are paid {bounty.Payout} cr", "pda-sheet-paper__pay"));
            return sheet;
        }

        private void FillStation(ComputerPane pane)
        {
            VisualElement end = ComputerParts.Box("pda-bounty__end");
            if (!_bounties.HasList)
            {
                pane.Add(ComputerParts.Prompt("Update the list to see what Central Command asks of the station."));
                end.Add(ComputerParts.Push("Update list", () => Send(BountiesApp.StartList)));
                pane.Add(end);
                return;
            }

            PullList list = new("pda-bounty__list");
            pane.Add(list);
            foreach (BountiesReport.Offer offer in _bounties.Station)
            {
                string name = offer.Name;
                ComputerTap line = ComputerProgramParts.Item(
                    name == _picked,
                    () => PickLine(name),
                    ComputerProgramParts.Cell(offer.HighPriority ? "! " + name : name),
                    ComputerParts.Gauge((float)offer.Progress / Math.Max(1, offer.Required)),
                    ComputerParts.Text(offer.Quantity, "pda-bounty__count"),
                    ComputerParts.Text($"{offer.Reward} cr", "pda-bounty__reward"));
                list.Add(line);
            }

            BountiesReport.Offer picked = _bounties.Station.Find(offer => offer.Name == _picked);
            VisualElement about = ComputerParts.Box("pda-bounty__about");
            pane.Add(about);
            about.Add(ComputerParts.Text(picked == null ? "Pick a bounty to read what it is for." : picked.Description, "pda-bounty__text"));
            if (picked != null)
            {
                about.Add(ComputerParts.Text($"{(picked.HighPriority ? "High priority. " : string.Empty)}You get {picked.Payout} cr of it.", "pda-bounty__text", "pda-side__dim"));
            }

            end.Add(ComputerParts.Text(_bounties.Served == 1 ? "1 bounty served" : $"{_bounties.Served} bounties served", "pda-side__dim"));
            end.Add(ComputerParts.Push("Print list", () => Send(BountiesApp.Print)));
            pane.Add(end);
        }

        /// <summary>What is on the pad, what of it goes, and the button that sends it.</summary>
        private void FillPad(ComputerPane pane)
        {
            pane.Add(ShopParts.ColumnHead("Bounty pad", ComputerParts.Text(_bounties.HasPad ? "Online" : "Not found", _bounties.HasPad ? "is-good" : "is-danger")));
            bool wants = _forStation ? _bounties.Station.Count > 0 : HasBounty;
            VisualElement plate = ComputerParts.Box("pda-plate");
            pane.Add(plate);
            PullList goods = new();
            plate.Add(goods);
            int left = 0;
            bool any = false;
            foreach (BountiesReport.Good good in _bounties.Pad)
            {
                bool counts = _forStation ? good.IsForStation : good.IsForCard;
                any |= counts;
                left += counts ? 0 : good.Amount;
                VisualElement line = ComputerParts.Box("pda-plate__good");
                line.EnableInClassList("is-good", wants && counts);
                line.EnableInClassList("is-danger", wants && !counts);
                line.Add(ComputerParts.Icon(!wants ? "crate" : counts ? "check" : "close", "pda-plate__icon"));
                line.Add(ComputerParts.Text(good.Amount > 1 ? $"{good.Name} ×{good.Amount}" : good.Name, "pda-plate__name"));
                goods.Add(line);
            }

            if (_bounties.Pad.Count == 0)
            {
                goods.Add(ShopParts.Empty(_bounties.HasPad ? "The pad is empty." : "Build a bounty pad within four tiles."));
            }

            if (_bounties.Sending)
            {
                VisualElement charge = ComputerParts.Box("pda-plate__charge");
                charge.pickingMode = PickingMode.Ignore;
                charge.schedule.Execute(() => charge.AddToClassList("is-full")).StartingIn(20);
                plate.Add(charge);
            }

            string words = !wants && _bounties.Pad.Count > 0 && !_forStation ? "Pick a bounty to see what counts."
                : wants && left > 0 ? left == 1 ? "1 doesn't count and is left behind." : $"{left} don't count and are left behind."
                : string.Empty;
            VisualElement body = ComputerParts.Box("pda-side__body");
            pane.Add(body);
            body.Add(ComputerParts.Text(words, "pda-side__words"));
            body.Add(ComputerParts.Text(_bounties.Status, "pda-side__words", "pda-side__dim"));

            bool isDone = !_forStation && HasBounty && _bounties.Current.Progress >= _bounties.Current.Required;
            ComputerTap send = _bounties.Sending
                ? ComputerParts.Push("Stop sending", () => Send(BountiesApp.Stop))
                : ComputerParts.Push(_forStation ? "Send and claim" : isDone ? "Claim it" : "Send goods", () => Send(BountiesApp.Send, _forStation ? 1 : 0));
            send.AddToClassList("pda-side__send");
            send.EnableInClassList("pda-push--main", !_bounties.Sending);
            send.SetEnabled(_bounties.Sending || (HasCard && _bounties.HasPad && wants && (any || isDone)));
            pane.Add(send);
        }

        private void OpenTab(int tab)
        {
            _forStation = tab == 1;
            Fill();
        }

        private void PickLine(string name)
        {
            _picked = name;
            Fill();
        }
    }
}
