using SS3D.Systems.Cargo;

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
                ApprovalThreshold = snapshot.ApprovalThreshold,
                ApprovalAccess = snapshot.ApprovalAccess ?? string.Empty,
                ApprovalRule = ApprovalRule(snapshot.ApprovalThreshold, snapshot.ApprovalAccess),
                Powered = snapshot.Powered,
                RefusalSequence = snapshot.RefusalSequence,
                RefusalText = snapshot.RefusalText ?? string.Empty,
                NoticeSequence = snapshot.NoticeSequence,
                NoticeText = snapshot.NoticeText ?? string.Empty,
            };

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
                        NeedsApproval = pack.NeedsApproval,
                        Affordable = pack.NeedsApproval || pack.Cost <= snapshot.Balance,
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
            _ => "Unknown",
        };

        /// <summary>"Orders over 500 cr need approval by a Command ID."</summary>
        public static string ApprovalRule(int threshold, string access)
        {
            bool named = !string.IsNullOrEmpty(access) && access != "None";
            return named
                ? $"Orders over {threshold} cr need approval by a {access} ID."
                : $"Orders over {threshold} cr need approval.";
        }
    }
}
