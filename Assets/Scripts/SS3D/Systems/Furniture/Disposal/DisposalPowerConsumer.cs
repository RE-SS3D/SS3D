using System.Collections.Generic;
using SS3D.Systems.Electricity;
using SS3D.Systems.Examine;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// A disposal unit's draw on its area (/tg/ <c>use_power</c>): a little always, twice that while pumping. Without it the
    /// pump stops and the window goes dark; /tg/ examine says nothing about it, so neither does this.
    /// </summary>
    public sealed class DisposalPowerConsumer : MachinePowerConsumer
    {
        public override void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
        }
    }
}
