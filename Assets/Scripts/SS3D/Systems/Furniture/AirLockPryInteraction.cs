using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.ActionMessages;
using SS3D.Systems.Construction;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    /// <summary>
    /// A crowbar on an airlock with no power: Pry open, or Pry shut if it's already open. Access doesn't
    /// matter and it takes no time (tgstation <c>try_to_crowbar</c>, unpowered branch). A powered door
    /// doesn't offer it: its motors resist. MVP1 M12.
    /// </summary>
    public sealed class AirLockPryInteraction : IToolInteraction, INarratedInteraction
    {
        private readonly AirLockOpener _airLock;

        // Server, main thread: what the last Start did (narration follows Start directly).
        private bool _pried;
        private bool _priedOpen;

        public AirLockPryInteraction(AirLockOpener airLock)
        {
            _airLock = airLock;
        }

        // Above Open/Close: with a crowbar in hand on a dead door, prying is the thing to do.
        public int Priority => 35;

        public string GetName(InteractionEvent interactionEvent) => _airLock.IsOpen ? "Pry shut" : "Pry open";

        public string GetGenericName() => "PryAirlock";

        public Sprite GetIcon(InteractionEvent interactionEvent) => InteractionIconLookup.Open;

        public bool CanInteract(InteractionEvent interactionEvent) =>
            _airLock != null
            && !_airLock.IsPowered
            && !_airLock.IsBolted
            && !_airLock.IsWelded
            && (_airLock.IsOpen || !_airLock.IsSealed)
            && ConstructionTool.Is(interactionEvent.Source as Item, ConstructionToolKind.Crowbar)
            && InteractionExtensions.RangeCheck(interactionEvent);

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _priedOpen = !_airLock.IsOpen;
            // The door's own open/close sounds play from its animator (AirlockStateMachine).
            _pried = _airLock.ServerPryWithoutPower();
            return _pried;
        }

        public bool TryGetNarration(InteractionEvent interactionEvent, out InteractionNarration narration)
        {
            // Raised right after Start (InteractionSource). Uses the direction Start chose rather than IsOpen:
            // a door forced shut on someone in its doorway waits for them, and still reads as forced shut.
            narration = default;
            if (!_pried)
            {
                return false;
            }

            string key = _priedOpen ? ActionMessageKeys.PryAirlockOpen : ActionMessageKeys.PryAirlockShut;
            narration = new InteractionNarration(key, (byte)ActionVisibility.Public, InteractionNarration.ActorOf(interactionEvent),
                InteractionNarration.TargetOf(interactionEvent), null);
            return narration.Actor != null;
        }
    }
}
