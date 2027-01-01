using SS3D.Systems.Cargo;
using SS3D.Systems.IdAccess;

namespace SS3D.UI.MachineInterface
{
    public static class CargoConsoleSnapshotMapper
    {
        public static CargoConsoleViewModel ToViewModel(CargoConsoleSnapshot snapshot)
        {
            CargoConsoleViewModel model = new()
            {
                ModelLabel = snapshot.ModelLabel ?? string.Empty,
                LocationLabel = snapshot.LocationLabel ?? string.Empty,
                Balance = snapshot.Balance,
                ApprovalAccess = snapshot.ApprovalAccess ?? string.Empty,
                ApprovalRule = ApprovalRule(snapshot.ApprovalAccess),
                Powered = snapshot.Powered,
                MayOrder = snapshot.MayOrder,
                Department = DepartmentDisplay.GetName((Department)snapshot.PayingDepartment),
                DepartmentBalance = snapshot.DepartmentBalance,
                Funds = snapshot.Funds,
                SendText = snapshot.SendText,
                RefusalSequence = snapshot.RefusalSequence,
                RefusalText = snapshot.RefusalText ?? string.Empty,
                NoticeSequence = snapshot.NoticeSequence,
                NoticeText = snapshot.NoticeText ?? string.Empty,
                ExportPads = snapshot.ExportPads,
                ExportTotal = snapshot.ExportTotal,
                ExportsLeft = snapshot.ExportsLeft,
                ExportsBlocked = snapshot.ExportsBlocked,
            };

            foreach (CargoExportSnapshot export in snapshot.Exports ?? System.Array.Empty<CargoExportSnapshot>())
            {
                model.Exports.Add(new CargoExportViewData
                {
                    Name = Capitalised(export.Name),
                    Amount = export.Amount,
                    Credits = export.Credits,
                });
            }

            if (snapshot.Categories != null)
            {
                model.Categories.AddRange(snapshot.Categories);
            }

            if (snapshot.Packs != null)
            {
                for (int i = 0; i < snapshot.Packs.Length; i++)
                {
                    CargoPackSnapshot pack = snapshot.Packs[i];
                    string category = pack.Category ?? string.Empty;
                    if (category.Length > 0 && !model.Categories.Contains(category))
                    {
                        // A pack whose category the list forgot still gets a tab.
                        model.Categories.Add(category);
                    }

                    model.Packs.Add(new CargoPackViewData
                    {
                        Index = i,
                        Name = pack.Name ?? string.Empty,
                        Category = category,
                        Cost = pack.Cost,
                        Description = pack.Description ?? string.Empty,
                        Manifest = pack.Manifest ?? string.Empty,
                        LockedTo = pack.LockedTo ?? string.Empty,
                    });
                }
            }

            if (snapshot.Orders != null)
            {
                for (int i = snapshot.Orders.Length - 1; i >= 0; i--)
                {
                    CargoOrderSnapshot order = snapshot.Orders[i];
                    CargoOrderState state = (CargoOrderState)order.State;
                    if (state == CargoOrderState.Pending)
                    {
                        model.PendingOrderCount++;
                    }

                    model.Orders.Add(new CargoOrderViewData
                    {
                        Id = order.Id,
                        PackName = order.PackName ?? string.Empty,
                        Cost = order.Cost,
                        OrderedBy = order.OrderedBy ?? string.Empty,
                        PaidBy = order.PaidBy ?? string.Empty,
                        Note = order.Note ?? string.Empty,
                        State = state,
                        StateLabel = StateLabel(order.State),
                        DecidedBy = order.DecidedBy ?? string.Empty,
                        ArrivesInSeconds = state == CargoOrderState.Approved ? order.ArrivesInSeconds : 0,
                    });
                }
            }

            if (snapshot.Ledger != null)
            {
                for (int i = snapshot.Ledger.Length - 1; i >= 0; i--)
                {
                    CargoLedgerSnapshot entry = snapshot.Ledger[i];
                    model.Ledger.Add(new CargoLedgerViewData
                    {
                        Number = entry.Number,
                        Time = FormatClock(entry.RoundSeconds),
                        Kind = (CargoLedgerKind)entry.Kind,
                        Text = entry.Text ?? string.Empty,
                        Delta = entry.Delta,
                        DeltaText = FormatDelta(entry.Delta),
                        BalanceAfter = entry.BalanceAfter,
                    });
                }
            }

            return model;
        }

        private static string Capitalised(string name) =>
            string.IsNullOrEmpty(name) ? string.Empty : char.ToUpperInvariant(name[0]) + name.Substring(1);

        /// <summary>Round time as mm:ss ("14:32"); minutes keep counting past 59.</summary>
        public static string FormatClock(int seconds)
        {
            if (seconds < 0)
            {
                seconds = 0;
            }

            return $"{seconds / 60:00}:{seconds % 60:00}";
        }

        /// <summary>"+250", "-120", "0".</summary>
        public static string FormatDelta(int delta) => delta > 0 ? "+" + delta : delta.ToString();

        public static string StateLabel(byte state) => (CargoOrderState)state switch
        {
            CargoOrderState.Pending => "Pending",
            CargoOrderState.Approved => "Approved",
            CargoOrderState.Denied => "Denied",
            CargoOrderState.Delivered => "Delivered",
            CargoOrderState.Received => "Received",
            CargoOrderState.Disputed => "Disputed",
            CargoOrderState.Cancelled => "Cancelled",
            _ => "Unknown",
        };

        /// <summary>"A Cargo ID orders at once. Anyone else's order waits for Cargo's approval."</summary>
        public static string ApprovalRule(string access)
        {
            bool named = !string.IsNullOrEmpty(access) && access != "None";
            return named
                ? $"A {access} ID orders at once. Anyone else's order waits for {access}'s approval."
                : string.Empty;
        }
    }
}
