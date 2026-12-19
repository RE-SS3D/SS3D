using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Inventory.Containers;
using UnityEngine;

namespace SS3D.Systems.Bots
{
    /// <summary>
    /// Empty hand on a bot: one of its switches. Switching it on or off is the plain click; the lock and patrol are in the
    /// right-click menu.
    /// </summary>
    public sealed class BotControlInteraction : IUseInteraction
    {
        private readonly BotControls _bot;
        private readonly BotControl _control;

        public BotControlInteraction(BotControls bot, BotControl control)
        {
            _bot = bot;
            _control = control;
        }

        public int Priority => _control switch
        {
            BotControl.Power => 20,
            BotControl.Lock => 10,
            _ => 5,
        };

        public string GetName(InteractionEvent interactionEvent) => _control switch
        {
            BotControl.Power => _bot.IsOn ? "Switch off" : "Switch on",
            BotControl.Lock => _bot.IsLocked ? "Unlock controls" : "Lock controls",
            _ => _bot.Patrols ? "Stop patrol" : "Patrol",
        };

        public string GetGenericName() => _control switch
        {
            BotControl.Power => "BotPower",
            BotControl.Lock => "BotLock",
            _ => "BotPatrol",
        };

        public Sprite GetIcon(InteractionEvent interactionEvent) => _control switch
        {
            BotControl.Lock => InteractionIconLookup.Get(_bot.IsLocked ? InteractionIcons.Unlock : InteractionIcons.Lock),
            BotControl.Patrol => InteractionIconLookup.Get(InteractionIcons.Search),
            _ => InteractionIconLookup.Get(InteractionIcons.Configure),
        };

        // The ID check needs the server's records, so it waits for Start.
        public bool CanInteract(InteractionEvent interactionEvent) =>
            _bot != null && _bot.IsWhole && interactionEvent.Source is Hand hand && hand.IsEmpty()
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            if (CanInteract(interactionEvent))
            {
                _bot.ServerUse(_control, interactionEvent.Source.GetComponentInParent<HumanInventory>());
            }

            return false;
        }
    }
}
