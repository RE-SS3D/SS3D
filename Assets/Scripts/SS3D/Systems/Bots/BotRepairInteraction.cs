using SS3D.Interactions;
using SS3D.Systems.Construction;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>A welder on a damaged bot gives back some of its health (bots.md §2, /tg/ <c>_bots.dm</c> <c>welder_act</c>).</summary>
    public sealed class BotRepairInteraction : WelderInteraction
    {
        public const float WeldSeconds = 1f;

        private readonly IWeldedBot _bot;

        public BotRepairInteraction(IWeldedBot bot)
        {
            _bot = bot;
            Delay = WeldSeconds;
            CheckInterval = 0.2f;
        }

        protected override Vector3 WorkPoint => _bot.WorkPoint;

        public override string GetName(InteractionEvent interactionEvent) => "Repair";

        protected override bool HasWork(InteractionEvent interactionEvent) =>
            _bot != null && _bot.NeedsWelding;

        protected override void Finish(InteractionEvent interactionEvent) => _bot.ServerWelded();
    }
}
