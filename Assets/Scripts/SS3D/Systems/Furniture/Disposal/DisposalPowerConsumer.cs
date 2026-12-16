using System.Collections.Generic;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A disposal unit's draw on its area (/tg/ <c>use_power</c>): a little always, twice that while pumping. The unit works
    /// without power (electricity.md §4), so examine says nothing about it.
    /// </summary>
    public sealed class DisposalPowerConsumer : MachinePowerConsumer
    {
        public override void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
        }
    }
}
