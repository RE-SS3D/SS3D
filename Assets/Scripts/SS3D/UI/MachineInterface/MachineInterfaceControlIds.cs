namespace SS3D.UI.MachineInterface
{
    public static class MachineInterfaceControlIds
    {
        public static class Apc
        {
            public const byte Lighting = 0;

            public const byte Equipment = 1;

            public const byte Environment = 2;

            public const byte ReadId = 3;

            public const byte MainBreaker = 4;

            public const byte ChargeMode = 5;
        }

        public static class Smes
        {
            public const byte Input = 0;

            public const byte Output = 1;

            public const byte ReadId = 2;
        }

        public static class Vending
        {
            public const byte SelectProduct = 0;

            /// <summary>Its value is the item's id (<see cref="VendingTrayItemSnapshot.Id"/>), not its place on the list.</summary>
            public const byte TakeTrayItem = 1;

            public const byte ReadId = 2;
        }

        public static class Gravity
        {
            /// <summary>/tg/ <c>gentoggle</c>: the generator's breaker, the wanted state.</summary>
            public const byte Breaker = 0;
        }

        public static class Copier
        {
            /// <summary>The wanted number.</summary>
            public const byte Copies = 0;

            public const byte Copy = 1;

            /// <summary>Its value is the form's place in <c>BlankForms.All</c>.</summary>
            public const byte Print = 2;

            public const byte EjectOriginal = 3;

            public const byte EjectToner = 4;
        }

        public static class Generator
        {
            /// <summary>The wanted state.</summary>
            public const byte Power = 0;

            /// <summary>The wanted level, from 1.</summary>
            public const byte Level = 1;

            public const byte Eject = 2;
        }

        public static class Disposal
        {
            public const byte Handle = 0;

            public const byte Pump = 1;

            public const byte Eject = 2;
        }

        public static class Dispenser
        {
            /// <summary>Pour from the tap with this number.</summary>
            public const byte Tap = 0;

            /// <summary>Set the vessel's pour amount to its step with this number.</summary>
            public const byte Amount = 1;

            /// <summary>Take the vessel out into a free hand.</summary>
            public const byte TakeOut = 2;
        }

        public static class Heater
        {
            /// <summary>Move the target by this many degrees.</summary>
            public const byte Step = 0;

            /// <summary>On (1) or off (0).</summary>
            public const byte Switch = 1;

            /// <summary>Take the vessel out into a free hand.</summary>
            public const byte TakeOut = 2;
        }

        public static class ChemMaster
        {
            /// <summary>Switch the reagent with this registry index in or out.</summary>
            public const byte Pick = 0;

            /// <summary>Bottles (1) or pills (0).</summary>
            public const byte Bottles = 1;

            /// <summary>Pick the size with this number.</summary>
            public const byte Size = 2;

            public const byte Make = 3;

            public const byte Stop = 4;

            /// <summary>Take the vessel out into a free hand.</summary>
            public const byte TakeOut = 5;
        }

        public static class Tagger
        {
            /// <summary>Set the tagger to the destination with this number.</summary>
            public const byte Destination = 0;
        }

        public static class Panel
        {
            /// <summary>Press the button with this number (Systems/Furniture/TrashRoom PanelButton).</summary>
            public const byte Press = 0;
        }

        public static class Uplink
        {
            /// <summary>Buy the listing at this catalog index. One click, no confirmation.</summary>
            public const byte Buy = 0;
        }

        public static class Cargo
        {
            /// <summary>Order the supply pack at this catalog index for Cargo to pay (cargo.md §2), with how many and why.</summary>
            public const byte Order = 0;

            /// <summary>Approve the pending order with this id; the server checks the actor's ID (§3).</summary>
            public const byte Approve = 1;

            /// <summary>Deny the pending order with this id.</summary>
            public const byte Deny = 2;

            /// <summary>Ask for the pack at this catalog index for the asker's department to pay, with how many and why (§3).</summary>
            public const byte OrderForDepartment = 4;

            /// <summary>Buy the pack at this catalog index with the buyer's own money (economy.md §6), with how many.</summary>
            public const byte Buy = 5;

            /// <summary>Have as many as the text says of what this order is for in the cart; 0 takes them all out. The server checks the actor's ID.</summary>
            public const byte SetAmount = 6;

            /// <summary>Take everything out of the cart but what departments ordered.</summary>
            public const byte ClearCart = 7;

            /// <summary>Call the cargo shuttle, or send it to CentCom when it is at the dock; the server checks the actor's ID (§2).</summary>
            public const byte SendShuttle = 8;

            /// <summary>Deny every pending order.</summary>
            public const byte DenyAll = 9;
        }

        /// <summary>The communications console; the server checks the actor's ID for both (round-end.md §3).</summary>
        public static class Comms
        {
            /// <summary>Call the emergency shuttle.</summary>
            public const byte Call = 0;

            /// <summary>Recall it.</summary>
            public const byte Recall = 1;
        }

        /// <summary>The wire panel. Each packs the wire index in the low byte and where along it was clicked in the next.</summary>
        public static class WirePanel
        {
            public const byte Cut = 0;

            public const byte Mend = 1;

            public const byte Pulse = 2;

            public const byte Pluck = 3;
        }

        public static class IdConsole
        {
            public const byte ToggleAccessLevel = 0;
        }

        public static class Atmos
        {
            public const byte ReadId = 0;

            public const byte Power = 1;

            public const byte FlowRate = 2;

            public const byte TargetPressure = 3;

            public const byte PresetMode = 4;

            public const byte SelectDevice = 5;

            public const byte CloseDevice = 6;

            public const byte DeviceFilter = 7;

            public const byte InletRatio = 8;

            public const byte NextLine = 9;

            public const byte ChecksRoom = 10;

            public const byte ChecksLine = 11;

            public const byte LineMinimum = 12;

            public const byte Siphon = 13;

            public const byte Wide = 14;

            /// <summary>An air alarm's switch for warning on unsafe air.</summary>
            public const byte Warnings = 15;

            public const byte Overclock = 16;
        }
    }
}
