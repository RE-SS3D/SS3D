using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Systems.Cargo.Shuttle;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>What the Supply app's screen is sent.</summary>
    public sealed class SupplyRequestsReport
    {
        /// <summary>As many of the card's orders as are sent, the newest.</summary>
        public const int MaxOrders = 40;

        /// <summary>The name on the card the device goes by; empty without one, and then nothing can be bought.</summary>
        public string Card { get; set; } = string.Empty;

        public bool HasCard => Card.Length > 0;

        /// <summary>What came of the last thing asked; empty when there is nothing to say.</summary>
        public string Answer { get; set; } = string.Empty;

        /// <summary>The <see cref="Answer"/> is why not.</summary>
        public bool IsRefusal { get; set; }

        /// <summary>How many times it has answered, so that each answer is news.</summary>
        public int Answers { get; set; }

        /// <summary>The department that can be asked to pay instead of Cargo: the one that pays the card's holder. None otherwise.</summary>
        public Department Department { get; set; }

        /// <summary>What the card's account holds; below zero when it has none.</summary>
        public int Funds { get; set; } = -1;

        public CargoShuttlePlace ShuttlePlace { get; set; }

        /// <summary>Until the cargo shuttle is at the other end; 0 while it stands.</summary>
        public int ShuttleSeconds { get; set; }

        /// <summary>How long its flight takes from end to end, so that a screen opened halfway shows it halfway.</summary>
        public int ShuttleTripSeconds { get; set; }

        /// <summary>What CentCom made of the last shipment, a line for each thing.</summary>
        public string CentComMessage { get; set; } = string.Empty;

        /// <summary>Everything Cargo sells, in the catalog's order.</summary>
        public List<Pack> Packs { get; } = new();

        /// <summary>What was ordered with this card, the newest first. Seconds are how long until the crate comes.</summary>
        public List<(int Id, string Name, int Price, CargoOrderState State, int Seconds)> Orders { get; } = new();

        /// <summary>For whoever may order at once: anybody at an ordering console, a head of staff or a cargo technician elsewhere. Null otherwise.</summary>
        public SupplyDeskReport Desk { get; set; }

        public static SupplyRequestsReport Read(BinaryReader data)
        {
            SupplyRequestsReport report = new()
            {
                Card = data.ReadString(),
                Answer = data.ReadString(),
                IsRefusal = data.ReadBoolean(),
                Answers = data.ReadInt32(),
                Department = (Department)data.ReadByte(),
                Funds = data.ReadInt32(),
                ShuttlePlace = (CargoShuttlePlace)data.ReadByte(),
                ShuttleSeconds = data.ReadInt32(),
                ShuttleTripSeconds = data.ReadInt32(),
                CentComMessage = data.ReadString(),
            };
            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                report.Packs.Add(Pack.Read(data));
            }

            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.Orders.Add((data.ReadInt32(), data.ReadString(), data.ReadInt32(), (CargoOrderState)data.ReadByte(), data.ReadInt32()));
            }

            report.Desk = data.ReadBoolean() ? SupplyDeskReport.Read(data) : null;
            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(Card);
            data.Write(Answer);
            data.Write(IsRefusal);
            data.Write(Answers);
            data.Write((byte)Department);
            data.Write(Funds);
            data.Write((byte)ShuttlePlace);
            data.Write(ShuttleSeconds);
            data.Write(ShuttleTripSeconds);
            data.Write(CentComMessage);
            data.Write((ushort)Packs.Count);
            foreach (Pack pack in Packs)
            {
                pack.Write(data);
            }

            int orders = Math.Min(MaxOrders, Orders.Count);
            data.Write((byte)orders);
            for (int i = 0; i < orders; i++)
            {
                (int id, string name, int price, CargoOrderState state, int seconds) = Orders[i];
                data.Write(id);
                data.Write(name);
                data.Write(price);
                data.Write((byte)state);
                data.Write(seconds);
            }

            data.Write(Desk != null);
            Desk?.Write(data);
        }

        /// <summary>One thing Cargo sells.</summary>
        public sealed class Pack
        {
            public string Id { get; set; } = string.Empty;

            public string Category { get; set; } = string.Empty;

            public string Name { get; set; } = string.Empty;

            /// <summary>In the catalog, before any coupon.</summary>
            public int Cost { get; set; }

            public string Description { get; set; } = string.Empty;

            /// <summary>What is in it, as <see cref="SupplyManifest.Describe(SupplyPack)"/> lists it.</summary>
            public string Contents { get; set; } = string.Empty;

            /// <summary>Who opens its crate; empty when anybody does.</summary>
            public string LockedTo { get; set; } = string.Empty;

            /// <summary>It can only be bought with one's own money.</summary>
            public bool IsGoody { get; set; }

            /// <summary>What the coupon in the console takes off the next one, in percent; 0 without one.</summary>
            public int Coupon { get; set; }

            /// <summary>What Cargo or a department pays for it.</summary>
            public int Price => CargoLedger.PriceOf(Cost, IsGoody, false, Coupon);

            /// <summary>What it is out of one's own pocket.</summary>
            public int PrivatePrice => CargoLedger.PriceOf(Cost, IsGoody, true, Coupon);

            public static Pack Read(BinaryReader data) => new()
            {
                Id = data.ReadString(),
                Category = data.ReadString(),
                Name = data.ReadString(),
                Cost = data.ReadInt32(),
                Description = data.ReadString(),
                Contents = data.ReadString(),
                LockedTo = data.ReadString(),
                IsGoody = data.ReadBoolean(),
                Coupon = data.ReadByte(),
            };

            public void Write(BinaryWriter data)
            {
                data.Write(Id);
                data.Write(Category);
                data.Write(Name);
                data.Write(Cost);
                data.Write(Description);
                data.Write(Contents);
                data.Write(LockedTo);
                data.Write(IsGoody);
                data.Write((byte)Coupon);
            }
        }
    }
}
