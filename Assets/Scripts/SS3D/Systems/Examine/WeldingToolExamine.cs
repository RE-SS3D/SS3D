using System.Collections.Generic;
using SS3D.Systems.Construction;
using UnityEngine;

namespace SS3D.Systems.Examine
{
    /// <summary>
    /// How much fuel a welder has left, up close (/tg/ <c>weldingtool.dm</c> <c>examine</c>). Lives in Examine so the
    /// construction folder does not depend on examine (G4 folder-cycle ratchet); it sits beside <see cref="WeldingTool"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WeldingTool))]
    public sealed class WeldingToolExamine : MonoBehaviour, IExamineContentProvider
    {
        private const string FuelKey = "examine.welder.fuel";
        private const string EmptyKey = "examine.welder.empty";

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            int fuel = GetComponent<WeldingTool>().FuelMl;
            string line = fuel > 0
                ? ExamineText.GetAmount(FuelKey, "Fuel: <k=amount>{0} of {1} mL</k>.", ExamineText.IsLow(fuel, WeldingTool.FuelCapacityMl), fuel, WeldingTool.FuelCapacityMl)
                : ExamineText.Get(EmptyKey, "It's <k=warn>out of fuel</k>.");
            sections.Add(new ExamineSection(line, ExamineBand.Close));
        }
    }
}
