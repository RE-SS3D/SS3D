using SS3D.Interactions;
using SS3D.Systems.Construction;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>A welder on a damaged bot gives back some of its health (bots.md §2, /tg/ <c>_bots.dm</c> <c>welder_act</c>).</summary>
    public sealed class BotRepairInteraction : WelderInteraction
    {
        public const float WeldSeconds = 1f;

        private readonly BotControls _bot;

        public BotRepairInteraction(BotControls bot)
        {
            _bot = bot;
            Delay = WeldSeconds;
            CheckInterval = 0.2f;
        }

        protected override Vector3 WorkPoint => _bot.transform.position;

        public override string GetName(InteractionEvent interactionEvent) => "Repair";

        protected override bool HasWork(InteractionEvent interactionEvent) =>
            _bot != null && _bot.IsWhole && _bot.Damage != BotDamage.Pristine;

        protected override void Finish(InteractionEvent interactionEvent) => _bot.ServerRepair();
    }
}
