using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Furniture.LockerHiding;
using UnityEngine;

namespace SS3D.Systems.Furniture
{
    public class LockerDoorInteraction : IUseInteraction, IClientInteractionSource
    {
        public string Name;
        public Sprite Icon;
        private readonly Locker _locker;

        public LockerDoorInteraction(Locker locker)
        {
            _locker = locker;
        }

        /// <summary>
        /// A plain click on the locker's body opens it and shuts it again: over View (25), which is in the menu, but under
        /// Store (27), so an item in hand goes in, or down before a full one (<see cref="PutDownByLockerInteraction"/>). A click
        /// on something lying inside takes that instead.
        /// </summary>
        public int Priority => _locker.IsOpen.Value ? 26 : 30;

        /// <summary>True when running this opens the door, false when it shuts it.</summary>
        public bool OpensDoor => !_locker.IsOpen.Value;

        public InteractionClip Clip => InteractionClip.LockerDoor;

        /// <summary>The clip a body at <paramref name="body"/> plays: none in the locker, with no room to bend to its door.</summary>
        public int ChooseClip(Vector3 body, float height) => LockerHideRules.IsInTile(_locker.transform.InverseTransformPoint(body))
            ? InteractionAnimation.None
            : InteractionAnimation.ChooseClip(Clip, height, !OpensDoor);

        public string GetName(InteractionEvent interactionEvent)
        {
            if (!string.IsNullOrEmpty(Name))
            {
                return Name;
            }

            return _locker.IsOpen.Value ? "Close Locker" : "Open Locker";
        }

        public Sprite GetIcon(InteractionEvent interactionEvent)
        {
            if (Icon)
            {
                return Icon;
            }

            string iconId = _locker.IsOpen.Value ? InteractionIcons.Close : InteractionIcons.Open;
            return Assets.Get<Sprite>(AssetDatabases.InteractionIcons, iconId);
        }

        public bool CanInteract(InteractionEvent interactionEvent)
        {
            if (_locker.IsLocked.Value)
            {
                return false;
            }

            return InteractionExtensions.RangeCheck(interactionEvent);
        }

        public bool Start(InteractionEvent interactionEvent, InteractionReference reference)
        {
            _locker.ServerSetOpen(!_locker.IsOpen.Value);
            return true;
        }
    }
}