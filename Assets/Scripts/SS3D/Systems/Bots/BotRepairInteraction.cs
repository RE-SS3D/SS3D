using SS3D.Core;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>A welder on a damaged bot gives back some of its health (bots.md §2, /tg/ <c>_bots.dm</c> <c>welder_act</c>).</summary>
    public sealed class BotRepairInteraction : DelayedInteraction, IInteraction, IToolInteraction
    {
        public const float WeldSeconds = 1f;

        private readonly BotControls _bot;
        private int _cueId;

        public BotRepairInteraction(BotControls bot)
        {
            _bot = bot;
            Delay = WeldSeconds;
            CheckInterval = 0.2f;
        }

        public int Priority => 38;

        public override string GetName(InteractionEvent interactionEvent) => "Repair";

        public override string GetGenericName() => "RepairBot";

        public override Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Take;

        public override bool CanInteract(InteractionEvent interactionEvent) =>
            _bot != null && _bot.IsWhole && _bot.Damage != BotDamage.Pristine
            && ConstructionTool.Is(interactionEvent.Source as Item, ConstructionToolKind.Welder)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public override bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            bool started = base.Start(interactionEvent, reference);
            if (started && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                Vector3 point = interactionEvent.HasPoint ? interactionEvent.Point : _bot.transform.position;
                Vector3 worker = interactionEvent.Source.GetRootSource() is IGameObjectProvider root && root.GameObject != null
                    ? root.GameObject.transform.position
                    : point;
                _cueId = cues.ServerBeginWorkCue(point, worker, ConstructionInput.Welder, WeldSeconds);
            }

            return started;
        }

        public override void Cancel(InteractionEvent interactionEvent, InteractionReference reference) => EndCue();

        protected override void StartDelayed(InteractionEvent interactionEvent, InteractionReference reference)
        {
            EndCue();
            _bot.ServerRepair();
        }

        private void EndCue()
        {
            if (_cueId > 0 && SubSystems.TryGet(out ConstructionPlacementSubSystem cues))
            {
                cues.ServerEndWorkCue(_cueId);
            }

            _cueId = 0;
        }
    }
}
