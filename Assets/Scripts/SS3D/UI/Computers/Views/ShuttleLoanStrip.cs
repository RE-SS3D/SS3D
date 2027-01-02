using System;
using SS3D.Systems.Cargo;
using SS3D.Systems.Cargo.Shuttle;
using UnityEngine.UIElements;

namespace SS3D.UI.Computers.Views
{
    /// <summary>Under the shuttle's track at an ordering console: what CentCom asks to borrow it for, and the button that lends it.</summary>
    internal static class ShuttleLoanStrip
    {
        /// <summary>All that <see cref="Fill"/> goes by.</summary>
        public static object KeyOf(SupplyDeskReport desk, CargoShuttlePlace place) =>
            (desk?.LoanFrom ?? string.Empty, desk?.LoanWords, desk?.IsLent, place == CargoShuttlePlace.CentCom);

        public static void Fill(ComputerPane pane, SupplyDeskReport desk, CargoShuttlePlace place, Action lend)
        {
            if (desk is not { LoanFrom: { Length: > 0 } })
            {
                return;
            }

            VisualElement strip = ComputerParts.Box("pda-loan");
            VisualElement words = ComputerParts.Box("pda-loan__words");
            words.Add(ComputerParts.Text(desk.IsLent ? "On loan to CentCom" : desk.LoanFrom + " asks for the shuttle", "pda-side__name"));
            words.Add(ComputerParts.Text(desk.LoanWords, "pda-loan__text"));
            strip.Add(words);
            if (!desk.IsLent && place == CargoShuttlePlace.CentCom)
            {
                ComputerTap push = ComputerParts.Push("Lend shuttle", lend);
                push.AddToClassList("pda-push--main");
                strip.Add(push);
            }
            else if (!desk.IsLent)
            {
                strip.Add(ComputerParts.Text("Once it is at CentCom", "pda-shop__way"));
            }

            pane.Add(strip);
        }
    }
}
