using System.Collections.Generic;
using SS3D.Core;
using SS3D.Localization;
using SS3D.Systems.Economy;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Inventory.Items.Generic;
using UnityEngine;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Appends runtime owner, role and money lines when examining identification cards.
    /// </summary>
    public class IdentificationCardExaminable : SimpleExaminable, IExamineContentProvider
    {
        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            ExamineData data = examinable?.GetData();
            if (data == null || data.Type != ExamineType.IDENTIFICATION_CARD)
            {
                return;
            }

            IDCard idCard = GetComponent<IDCard>();
            if (idCard == null)
            {
                return;
            }

            if (!string.IsNullOrWhiteSpace(idCard.OwnerName))
            {
                string ownerLine = LocalizedTextService.GetFormattedString(
                    ExamineCanonicalKeyGenerator.ExamineTableName,
                    ExamineIdentificationKeys.OwnerLine,
                    new object[] { idCard.OwnerName },
                    string.Format(ExamineIdentificationKeys.OwnerFallback, idCard.OwnerName));

                sections.Add(new ExamineSection(ownerLine));
            }

            string taggedJob = new PresentedIdentity(idCard.OwnerName, idCard.RoleName, idCard.Department).TaggedJob;
            if (!string.IsNullOrWhiteSpace(taggedJob))
            {
                string roleLine = LocalizedTextService.GetFormattedString(
                    ExamineCanonicalKeyGenerator.ExamineTableName,
                    ExamineIdentificationKeys.RoleLine,
                    new object[] { taggedJob },
                    string.Format(ExamineIdentificationKeys.RoleFallback, taggedJob));

                sections.Add(new ExamineSection(roleLine));
            }

            string departmentName = DepartmentDisplay.GetName(idCard.Department);
            if (!string.IsNullOrWhiteSpace(departmentName))
            {
                sections.Add(new ExamineSection($"Department: <k={ExamineKeywordFormatter.DepartmentPrefix}{idCard.Department.ToString().ToLowerInvariant()}>{departmentName}</k>"));
            }

            AppendAccount(idCard, sections);
        }

        /// <summary>The account behind the card and the budget that pays it (economy.md §2).</summary>
        private static void AppendAccount(IDCard idCard, List<ExamineSection> sections)
        {
            if (idCard.PayDepartment == Department.None)
            {
                return;
            }

            sections.Add(new ExamineSection($"Account balance: {MoneyAmount(idCard.AccountBalance)}"));
            if (SubSystems.TryGet(out EconomySubSystem economy) && economy.TryGetBudget(idCard.PayDepartment, out int budget))
            {
                sections.Add(new ExamineSection($"{DepartmentDisplay.GetName(idCard.PayDepartment)} budget: {MoneyAmount(budget)}"));
            }
        }

        /// <summary>Credits, in the warning colour when there are none.</summary>
        internal static string MoneyAmount(int credits) => ExamineText.TagAmount($"{credits} cr", credits <= 0);
    }
}
