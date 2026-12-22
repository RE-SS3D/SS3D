using System;

namespace SS3D.Systems.Economy
{
    /// <summary>A job's pay grade (economy.md §4). The value is the grade's paycheck before the pay multiplier.</summary>
    public enum PayGrade : byte
    {
        Assistant = 25,
        Crew = 50,
        Head = 100,
    }

    /// <summary>
    /// /tg/station's money numbers (economy.md §3 and §4; its <c>code/__DEFINES/economy.dm</c> and
    /// <c>code/controllers/subsystem/economy.dm</c>).
    /// </summary>
    public static class EconomyRules
    {
        /// <summary>Every department budget but Cargo's at round start: /tg/'s pool of 35,000 over seven, less one.</summary>
        public const int BudgetAtRoundStart = 4999;

        /// <summary>What every department budget receives each payout, Cargo's included.</summary>
        public const int Grant = 500;

        /// <summary>Seconds of round time between payouts. The first comes as the round starts.</summary>
        public const int PayoutIntervalSeconds = 300;

        /// <summary>Paychecks an account opens with, created from nothing.</summary>
        public const int StartingPaychecks = 5;

        /// <summary>The most one payday pays: a head of staff starts richer and then earns no faster than the crew.</summary>
        public const int PaydayCap = (int)PayGrade.Crew;

        /// <summary>/tg/'s pay multiplier for humans, 1.1, in tenths so paychecks round down exactly.</summary>
        private const int PayMultiplierTenths = 11;

        public static int StartingMoney(PayGrade grade) => (int)grade * PayMultiplierTenths * StartingPaychecks / 10;

        public static int Payday(PayGrade grade) => Math.Min((int)grade * PayMultiplierTenths / 10, PaydayCap);
    }
}
