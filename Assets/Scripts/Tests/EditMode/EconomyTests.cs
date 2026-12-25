using System.Linq;
using NUnit.Framework;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;

namespace SS3D.Tests.EditMode
{
    // Guards: the money rules (economy.md §3–§5): /tg/'s starting money and paydays, grants before pay, a short budget paying nothing, a purchase moving money from account to budget or not at all, and vendor prices by shelf and buyer · Not cheaper because: already the cheapest tier (plain C#, no scene)
    public class EconomyTests
    {
        private StationBank _bank;
        private uint _nextRecord;

        [SetUp]
        public void SetUp()
        {
            _bank = new StationBank(new System.Random(1));
            _nextRecord = 1;
        }

        [TestCase(PayGrade.Assistant, 137, 27)]
        [TestCase(PayGrade.Crew, 275, 50)]
        [TestCase(PayGrade.Head, 550, 50)]
        public void AGradeStartsWithFivePaychecks_AndAPaydayIsOneCappedPaycheck(PayGrade grade, int starting, int payday)
        {
            BankAccount account = Open(Department.Engineering, grade);
            Assert.AreEqual(starting, account.Balance);

            Assert.IsTrue(_bank.PayOut(0).Single().Paid);
            Assert.AreEqual(starting + payday, account.Balance);
        }

        [Test]
        public void BudgetsStartFullButCargos_AndCommandHasNone()
        {
            Assert.AreEqual(4999, _bank.BudgetOf(Department.Engineering).Balance);
            Assert.AreEqual(4999, _bank.BudgetOf(Department.Civilian).Balance);
            Assert.AreEqual(0, _bank.BudgetOf(Department.Cargo).Balance);
            Assert.IsNull(_bank.BudgetOf(Department.Command));
            Assert.AreEqual(7, _bank.Budgets.Count);
        }

        [Test]
        public void APayoutGrantsEveryBudget_ThenPaysAccountsOutOfTheirs()
        {
            for (int i = 0; i < 5; i++)
            {
                Open(Department.Engineering, PayGrade.Crew);
            }

            _bank.PayOut(0);

            DepartmentBudget engineering = _bank.BudgetOf(Department.Engineering);
            Assert.AreEqual(4999 + 500 - 250, engineering.Balance);
            Assert.AreEqual(500, _bank.BudgetOf(Department.Cargo).Balance);
            BudgetLine payroll = engineering.Lines.Last();
            Assert.AreEqual(BudgetLineKind.Payroll, payroll.Kind, "One line for the whole payroll, after the grant");
            Assert.AreEqual(-250, payroll.Delta);
            Assert.AreEqual(engineering.Balance, payroll.BalanceAfter);
        }

        [Test]
        public void ABudgetThatCantCoverAPaycheckPaysNothingForIt()
        {
            // Cargo starts empty: the first grant of 500 covers ten crew paychecks and not the eleventh.
            for (int i = 0; i < 11; i++)
            {
                Open(Department.Cargo, PayGrade.Crew);
            }

            var results = _bank.PayOut(0);

            Assert.AreEqual(10, results.Count(result => result.Paid));
            Assert.IsFalse(results.Last().Paid);
            Assert.AreEqual(275, results.Last().Account.Balance);
            Assert.AreEqual(0, _bank.BudgetOf(Department.Cargo).Balance);
        }

        [Test]
        public void NobodyWithoutAPayingDepartmentGetsAnAccount()
        {
            Assert.IsNull(_bank.Open(new CrewRecordId(1), "Operative", Department.None, PayGrade.Crew));
            Assert.IsNull(_bank.Open(new CrewRecordId(2), "Head", Department.Command, PayGrade.Head));
            Assert.IsNull(_bank.Open(new CrewRecordId(CrewRecordId.None), "Nobody", Department.Civilian, PayGrade.Crew));
            Assert.IsEmpty(_bank.Accounts);
        }

        [Test]
        public void APurchaseMovesThePriceToTheEarningBudget_OrNothing()
        {
            BankAccount account = Open(Department.Medical, PayGrade.Crew);
            DepartmentBudget engineering = _bank.BudgetOf(Department.Engineering);

            Assert.IsFalse(_bank.TrySpend(account.Holder, 276, Department.Engineering, "Multitool", 10));
            Assert.AreEqual(275, account.Balance);
            Assert.AreEqual(4999, engineering.Balance);

            Assert.IsTrue(_bank.TrySpend(account.Holder, 50, Department.Engineering, "Wrench", 10));
            Assert.AreEqual(225, account.Balance);
            Assert.AreEqual(5049, engineering.Balance);
            Assert.AreEqual(-50, account.History.Last().Delta);
        }

        [Test]
        public void ANewJobChangesWhoPaysAndHowMuch()
        {
            BankAccount account = Open(Department.Civilian, PayGrade.Assistant);

            _bank.ChangeJob(account.Holder, Department.Security, PayGrade.Crew);
            _bank.PayOut(0);

            Assert.AreEqual(137 + 50, account.Balance);
            Assert.AreEqual(4999 + 500 - 50, _bank.BudgetOf(Department.Security).Balance);
            Assert.AreEqual(4999 + 500, _bank.BudgetOf(Department.Civilian).Balance);
        }

        [Test]
        public void AResetForgetsAccountsAndRefillsBudgets()
        {
            BankAccount account = Open(Department.Science, PayGrade.Crew);
            _bank.PayOut(0);

            _bank.Reset();

            Assert.IsFalse(_bank.TryGetAccount(account.Holder, out _));
            Assert.AreEqual(4999, _bank.BudgetOf(Department.Science).Balance);
            Assert.IsEmpty(_bank.BudgetOf(Department.Science).Lines);
        }

        // item price, item premium price, vendor price, vendor premium price, shelf, expected: /tg/'s own examples.
        [TestCase(0, 0, 50, 150, VendorTier.Standard, 50, TestName = "A wrench costs YouTool's price")]
        [TestCase(45, 0, 35, 50, VendorTier.Standard, 45, TestName = "A soda keeps its own price")]
        [TestCase(45, 0, 35, 50, VendorTier.Premium, 95, TestName = "A premium can adds its price to the premium")]
        [TestCase(0, 0, 50, 150, VendorTier.Premium, 150, TestName = "A welding mask costs the premium")]
        [TestCase(500, 600, 50, 150, VendorTier.Premium, 600, TestName = "Insulated gloves have their own premium price")]
        [TestCase(0, 700, 50, 150, VendorTier.Contraband, 700, TestName = "A contraband boombox has its own premium price")]
        public void TheShelfPriceFollowsTheShelfAndTheItem(int itemPrice, int itemPremium, int vendorPrice, int vendorPremium,
            VendorTier tier, int expected)
        {
            Assert.AreEqual(expected, VendorPricing.ListPrice(tier, itemPrice, itemPremium, vendorPrice, vendorPremium));
        }

        [Test]
        public void OnlyAVendorsOwnStaffAndTheCaptainGetAFifthOff_AndOnlyOnStandardGoods()
        {
            Assert.IsTrue(VendorPricing.HasStaffDiscount(Department.Engineering, "Engineer", Department.Engineering));
            Assert.IsFalse(VendorPricing.HasStaffDiscount(Department.Medical, "Doctor", Department.Engineering));
            Assert.IsTrue(VendorPricing.HasStaffDiscount(Department.Security, "Captain", Department.Service));

            Assert.AreEqual(10, VendorPricing.BuyerPrice(50, VendorTier.Standard, true));
            Assert.AreEqual(1, VendorPricing.BuyerPrice(3, VendorTier.Standard, true));
            Assert.AreEqual(150, VendorPricing.BuyerPrice(150, VendorTier.Premium, true));
            Assert.AreEqual(150, VendorPricing.BuyerPrice(150, VendorTier.Contraband, true));
            Assert.AreEqual(50, VendorPricing.BuyerPrice(50, VendorTier.Standard, false));
        }

        [Test]
        public void ATransfer_FindsTheAccountByNumberOrName_AndMovesAllOfItOrNothing()
        {
            BankAccount from = _bank.Open(new CrewRecordId(1), "Ana Lima", Department.Medical, PayGrade.Crew);
            BankAccount to = _bank.Open(new CrewRecordId(2), "Bo Reis", Department.Cargo, PayGrade.Crew);

            Assert.AreEqual(TransferResult.None, _bank.Find(" bo reis ", out BankAccount byName));
            Assert.AreEqual(TransferResult.None, _bank.Find("#" + to.Number, out BankAccount byNumber));
            Assert.AreSame(to, byName);
            Assert.AreSame(to, byNumber);
            Assert.AreEqual(TransferResult.NoSuchAccount, _bank.Find("Bo", out _));
            Assert.AreEqual(TransferResult.NoSuchAccount, _bank.Find(" ", out _));

            Assert.AreEqual(TransferResult.BadAmount, _bank.Transfer(from, to, 0));
            Assert.AreEqual(TransferResult.BadAmount, _bank.Transfer(from, to, -5), "Nobody takes credits this way");
            Assert.AreEqual(TransferResult.CannotAfford, _bank.Transfer(from, to, 276));
            Assert.AreEqual(TransferResult.OwnAccount, _bank.Transfer(from, from, 5));
            Assert.AreEqual((275, 275), (from.Balance, to.Balance));
            Assert.AreEqual(TransferResult.Sent, _bank.Transfer(from, to, 75));
            Assert.AreEqual((200, 350), (from.Balance, to.Balance));
            Assert.AreEqual((-75, 75), (from.History[from.History.Count - 1].Delta, to.History[to.History.Count - 1].Delta));

            _bank.Open(new CrewRecordId(3), "Bo Reis", Department.Cargo, PayGrade.Crew);
            Assert.AreEqual(TransferResult.SharedName, _bank.Find("Bo Reis", out _));
        }

        private BankAccount Open(Department department, PayGrade grade) =>
            _bank.Open(new CrewRecordId(_nextRecord++), "Crew", department, grade);
    }
}
