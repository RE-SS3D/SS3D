using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Computers.Apps
{
    /// <summary>
    /// The device's own switches and its ID card (pda.md §3). The theme, light and mute are the device's, which every screen
    /// is sent anyway; what this app sends is the card's access levels, read-only.
    /// </summary>
    public sealed class SettingsApp : ComputerApp
    {
        public const string AppId = "settings";

        public const byte SetTheme = 1;
        public const byte SetLight = 2;
        public const byte SetLightColour = 3;
        public const byte SetMuted = 4;
        public const byte EjectCard = 5;
        public const byte ShutDown = 6;

        public override string Id => AppId;

        public override bool IsTheCards => false;

        /// <summary>The names of the card's levels, in the access consoles' order.</summary>
        public static List<string> Read(BinaryReader data)
        {
            List<string> levels = new();
            for (int left = data.ReadByte(); left > 0; left--)
            {
                levels.Add(data.ReadString());
            }

            return levels;
        }

        public override void Write(BinaryWriter data)
        {
            List<string> levels = new();
            foreach (AccessLevelEntry entry in AccessLevelCatalog.AllEditableLevels)
            {
                if (Device.Access.HasAll(new AccessMask(entry.Level)))
                {
                    levels.Add(entry.DisplayName);
                }
            }

            data.Write((byte)levels.Count);
            foreach (string level in levels)
            {
                data.Write(level);
            }
        }

        public override void Input(in ComputerInput input)
        {
            switch (input.Action)
            {
                case SetTheme:
                    Device.ServerSetTheme(input.Value);
                    break;
                case SetLight:
                    Device.ServerSetLight(input.Value != 0, Device.LightColour);
                    break;
                case SetLightColour:
                    Device.ServerSetLight(Device.LightOn, input.Value);
                    break;
                case SetMuted:
                    Device.ServerSetMuted(input.Value != 0);
                    break;
                case EjectCard:
                    Device.Slots.ServerTakeOut(DeviceSlotKind.Card, input.Hand);
                    break;
                case ShutDown:
                    Device.ServerShutDown();
                    break;
            }
        }

        // Its levels were changed at a console, or it was given another record.
        protected override void OnInstalled()
        {
            if (SubSystems.TryGet(out IdAccessSubSystem ids))
            {
                ids.OnCrewRecordChanged += HandleRecordChanged;
            }
        }

        protected override void OnRemoved()
        {
            if (SubSystems.TryGet(out IdAccessSubSystem ids))
            {
                ids.OnCrewRecordChanged -= HandleRecordChanged;
            }
        }

        private void HandleRecordChanged(CrewRecord record) => Changed();
    }
}
