using SS3D.Data;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Interactions.Extensions;
using SS3D.Interactions.Interfaces;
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

        public int Priority => _locker.IsOpen.Value ? 15 : 30;

        /// <summary>True when running this opens the door, false when it shuts it.</summary>
        public bool OpensDoor => !_locker.IsOpen.Value;

        public string GetName(InteractionEvent interactionEvent)
        {
            if (!string.IsNullOrEmpty(Name))
            {
                return Name;
            }

            return _locker.IsOpen.Value ? "Close Locker" : "Open Locker";
        }

        public string GetGenericName() => "OpenLocker";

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
            bool wasOpen = _locker.IsOpen.Value;
            _locker.IsOpen.Value = !wasOpen;
            _locker.ServerPlaySound(LockerAudioTrackIds.Door);

            // Closing the door must tear down any open storage panels (server closes viewers → UI).
            if (wasOpen)
            {
                _locker.CloseStorageUIs();
            }

            return true;
        }
    }
}