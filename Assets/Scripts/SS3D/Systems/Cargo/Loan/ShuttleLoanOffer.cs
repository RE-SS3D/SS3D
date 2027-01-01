namespace SS3D.Systems.Cargo.Loan
{
    /// <summary>What comes back on the shuttle when CentCom borrows it.</summary>
    public enum ShuttleLoanKind : byte
    {
        /// <summary>Crates CentCom ordered twice.</summary>
        Resupply = 0,

        /// <summary>A Syndicate bomb, bolted down and ticking.</summary>
        Bomb = 1,

        /// <summary>Documents for the heads of staff to stamp and send back.</summary>
        Paperwork = 2,
    }

    /// <summary>
    /// One reason CentCom borrows the cargo shuttle (cargo.md §6b; /tg/ <c>datum/shuttle_loan_situation</c>). /tg/'s others need
    /// creatures and things the game has none of.
    /// </summary>
    public sealed class ShuttleLoanOffer
    {
        /// <summary>All of them.</summary>
        public static readonly ShuttleLoanOffer[] All =
        {
            new(ShuttleLoanKind.Resupply, "CentCom Supply Department",
                "Seems we've ordered doubles of our department resupply packages this month. Can we send them to you?",
                "Department resupply incoming.", "The cargo shuttle should return in five minutes.", 0),
            new(ShuttleLoanKind.Bomb, "CentCom Security Division",
                "We have discovered an active Syndicate bomb near our VIP shuttle's fuel lines. If you feel up to the task, we will pay you for defusing it.",
                "Live explosive ordnance incoming. Exercise extreme caution.",
                "Live explosive ordnance incoming via supply shuttle. Evacuating cargo bay is recommended.", 45000),
            new(ShuttleLoanKind.Paperwork, "CentCom Paperwork Division",
                "A neighboring station needs some help handling some paperwork. Could you help process it for us?",
                "Paperwork incoming.",
                "The cargo shuttle should return in five minutes. Payment will be rendered when the paperwork is processed and returned.", 0),
        };

        private ShuttleLoanOffer(ShuttleLoanKind kind, string sender, string words, string cargo, string thanks, int bonus)
        {
            Kind = kind;
            Sender = sender;
            Words = words;
            Cargo = cargo;
            Thanks = thanks;
            Bonus = bonus;
        }

        public ShuttleLoanKind Kind { get; }

        /// <summary>Who at CentCom asks.</summary>
        public string Sender { get; }

        /// <summary>What they ask.</summary>
        public string Words { get; }

        /// <summary>What the console says is coming once the shuttle was lent.</summary>
        public string Cargo { get; }

        /// <summary>What is announced then.</summary>
        public string Thanks { get; }

        /// <summary>Credits Cargo gets for it at once.</summary>
        public int Bonus { get; }
    }
}
