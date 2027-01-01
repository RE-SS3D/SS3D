using SS3D.Systems.Computers;
using SS3D.Systems.Examine;

namespace SS3D.Systems.Cargo.Bounties
{
    /// <summary>
    /// Makes a station computer a civilian bounty control terminal (cargo.md §7a). A mapper also puts a <see cref="BountyPad"/>
    /// within four tiles.
    /// </summary>
    public sealed class BountyTerminal : AppTerminal
    {
        protected override string AppId => BountiesApp.AppId;

        protected override string SetupKey => "computer.bounties";

        protected override string SetupTitle => "Bounties";

        protected override string ExamineLine => ExamineText.Get(ExamineCargoKeys.BountyTerminal, ExamineCargoKeys.BountyTerminalFallback);
    }
}
