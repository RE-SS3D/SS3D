using System.Collections.Generic;
using System.IO;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>What the Department orders app's screen is sent.</summary>
    public sealed class DepartmentOrdersReport
    {
        /// <summary>Whose computer it is; None before it is set up for one.</summary>
        public Department Department { get; set; }

        /// <summary>The name on the card the computer goes by; empty without one.</summary>
        public string Card { get; set; } = string.Empty;

        /// <summary>That card orders for the department.</summary>
        public bool MayOrder { get; set; }

        /// <summary>That card takes an order back.</summary>
        public bool MayCancel { get; set; }

        /// <summary>Why the last thing asked was refused; empty when it wasn't.</summary>
        public string Refusal { get; set; } = string.Empty;

        /// <summary>Seconds until the department may order again.</summary>
        public int Wait { get; set; }

        /// <summary>The department's orders, free or out of its budget: what is under way first, then the latest of the rest.</summary>
        public List<Line> Orders { get; } = new();

        /// <summary>What Cargo has for the department. The wait is what ordering it costs, in seconds.</summary>
        public List<(string Id, string Name, int Wait, string Description, string Contents)> Packs { get; } = new();

        public static DepartmentOrdersReport Read(BinaryReader data)
        {
            DepartmentOrdersReport report = new()
            {
                Department = (Department)data.ReadByte(),
                Card = data.ReadString(),
                MayOrder = data.ReadBoolean(),
                MayCancel = data.ReadBoolean(),
                Refusal = data.ReadString(),
                Wait = data.ReadInt32(),
            };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.Orders.Add(new Line(data.ReadInt32(), data.ReadString(), data.ReadByte(), data.ReadString(), data.ReadString(), data.ReadInt32(),
                    (CargoOrderState)data.ReadByte(), data.ReadInt32()));
            }

            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                report.Packs.Add((data.ReadString(), data.ReadString(), data.ReadInt32(), data.ReadString(), data.ReadString()));
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write((byte)Department);
            data.Write(Card);
            data.Write(MayOrder);
            data.Write(MayCancel);
            data.Write(Refusal);
            data.Write(Wait);
            data.Write((byte)Orders.Count);
            foreach (Line line in Orders)
            {
                data.Write(line.Id);
                data.Write(line.Name);
                data.Write((byte)line.Amount);
                data.Write(line.By);
                data.Write(line.DecidedBy);
                data.Write(line.Price);
                data.Write((byte)line.State);
                data.Write(line.Seconds);
            }

            data.Write((ushort)Packs.Count);
            foreach ((string id, string name, int wait, string description, string contents) in Packs)
            {
                data.Write(id);
                data.Write(name);
                data.Write(wait);
                data.Write(description);
                data.Write(contents);
            }
        }

        /// <summary>An order, or several alike placed at once.</summary>
        public readonly struct Line
        {
            /// <summary>The price of an order the department has for nothing.</summary>
            public const int Free = -1;

            public Line(int id, string name, int amount, string by, string decidedBy, int price, CargoOrderState state, int seconds)
            {
                Id = id;
                Name = name;
                Amount = amount;
                By = by;
                DecidedBy = decidedBy;
                Price = price;
                State = state;
                Seconds = seconds;
            }

            public int Id { get; }

            public string Name { get; }

            public int Amount { get; }

            public string By { get; }

            /// <summary>Who at Cargo agreed to it or turned it down; empty before.</summary>
            public string DecidedBy { get; }

            /// <summary>The same, or Cargo where no name was kept.</summary>
            public string DecidedByOrCargo => string.IsNullOrEmpty(DecidedBy) ? "Cargo" : DecidedBy;

            /// <summary>What all of it takes from the department's budget, or <see cref="Free"/>.</summary>
            public int Price { get; }

            public CargoOrderState State { get; }

            /// <summary>How long until the shuttle brings it; 0 unless it is on its way.</summary>
            public int Seconds { get; }

            public bool IsFree => Price == Free;

            /// <summary>It is still to come.</summary>
            public bool IsUnderWay => State is CargoOrderState.Pending or CargoOrderState.Approved or CargoOrderState.Shipped;
        }
    }
}
