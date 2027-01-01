using System.Collections.Generic;
using System.IO;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>What the Supply requests app's screen is sent.</summary>
    public sealed class SupplyRequestsReport
    {
        /// <summary>A card is in the device, so there is someone to ask for it.</summary>
        public bool HasCard { get; set; }

        /// <summary>Why the last request was refused; empty when it wasn't.</summary>
        public string Refusal { get; set; } = string.Empty;

        /// <summary>The department that can be asked to pay instead of Cargo: the one that pays the card's holder. None otherwise.</summary>
        public Department Department { get; set; }

        /// <summary>What the card's account holds; below zero when it has none.</summary>
        public int Funds { get; set; } = -1;

        /// <summary>Everything Cargo sells, in the catalog's order. A goody can only be bought.</summary>
        public List<(string Id, string Category, string Name, int Cost, string Description, bool IsGoody)> Packs { get; } = new();

        /// <summary>What was ordered with this card, the newest first. Seconds are how long until the crate comes.</summary>
        public List<(int Id, string Name, int Price, CargoOrderState State, int Seconds)> Orders { get; } = new();

        public static SupplyRequestsReport Read(BinaryReader data)
        {
            SupplyRequestsReport report = new()
            {
                HasCard = data.ReadBoolean(),
                Refusal = data.ReadString(),
                Department = (Department)data.ReadByte(),
                Funds = data.ReadInt32(),
            };
            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                report.Packs.Add((data.ReadString(), data.ReadString(), data.ReadString(), data.ReadInt32(), data.ReadString(), data.ReadBoolean()));
            }

            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                report.Orders.Add((data.ReadInt32(), data.ReadString(), data.ReadInt32(), (CargoOrderState)data.ReadByte(), data.ReadInt32()));
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(HasCard);
            data.Write(Refusal);
            data.Write((byte)Department);
            data.Write(Funds);
            data.Write((ushort)Packs.Count);
            foreach ((string id, string category, string name, int cost, string description, bool isGoody) in Packs)
            {
                data.Write(id);
                data.Write(category);
                data.Write(name);
                data.Write(cost);
                data.Write(description);
                data.Write(isGoody);
            }

            data.Write((ushort)Orders.Count);
            foreach ((int id, string name, int price, CargoOrderState state, int seconds) in Orders)
            {
                data.Write(id);
                data.Write(name);
                data.Write(price);
                data.Write((byte)state);
                data.Write(seconds);
            }
        }
    }
}
