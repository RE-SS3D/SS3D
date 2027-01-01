using System;
using System.Collections.Generic;
using System.IO;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>
    /// What the Supply app's screen is sent for whoever may order at once: at the ordering console, or a head of staff or a cargo technician anywhere. The
    /// cart, the requests and, at the console, the books.
    /// </summary>
    public sealed class SupplyDeskReport
    {
        /// <summary>As much of the ledger as is sent, the newest.</summary>
        public const int MaxEntries = 60;

        /// <summary>It is the ordering console, which also sends the shuttle and shows the ledger.</summary>
        public bool IsConsole { get; set; }

        /// <summary>Whose budget <see cref="Balance"/> is: Cargo's, or the department's that pays them.</summary>
        public Department Department { get; set; } = Department.Cargo;

        public int Balance { get; set; }

        /// <summary>What <see cref="Department"/> pays for what is in the cart.</summary>
        public int CartCost
        {
            get
            {
                string payer = CargoOrderLines.BudgetOf(Department);
                int cost = 0;
                foreach (Line line in Cart)
                {
                    cost += line.PaidBy == payer ? line.Price * line.Amount : 0;
                }

                return cost;
            }
        }

        /// <summary>The next shipment.</summary>
        public List<Line> Cart { get; set; } = new();

        /// <summary>What others asked for.</summary>
        public List<Line> Requests { get; set; } = new();

        /// <summary>What the shuttle brings, or brought and is still there with.</summary>
        public List<Line> Aboard { get; set; } = new();

        /// <summary>At the console, who at CentCom asks to borrow the shuttle or has it; empty when nobody.</summary>
        public string LoanFrom { get; set; } = string.Empty;

        /// <summary>What they ask, or what is coming once it <see cref="IsLent"/>.</summary>
        public string LoanWords { get; set; } = string.Empty;

        public bool IsLent { get; set; }

        /// <summary>The newest first. Money that came in is above zero.</summary>
        public List<(int RoundSeconds, string Text, int Delta)> Entries { get; } = new();

        public static SupplyDeskReport Read(BinaryReader data)
        {
            SupplyDeskReport report = new()
            {
                IsConsole = data.ReadBoolean(),
                Department = (Department)data.ReadByte(),
                Balance = data.ReadInt32(),
                Cart = ReadLines(data),
                Requests = ReadLines(data),
                Aboard = ReadLines(data),
                LoanFrom = data.ReadString(),
                LoanWords = data.ReadString(),
                IsLent = data.ReadBoolean(),
            };
            for (int left = data.ReadByte(); left > 0; left--)
            {
                report.Entries.Add((data.ReadInt32(), data.ReadString(), data.ReadInt32()));
            }

            return report;
        }

        public void Write(BinaryWriter data)
        {
            data.Write(IsConsole);
            data.Write((byte)Department);
            data.Write(Balance);
            Write(data, Cart);
            Write(data, Requests);
            Write(data, Aboard);
            data.Write(LoanFrom);
            data.Write(LoanWords);
            data.Write(IsLent);
            int entries = Math.Min(MaxEntries, Entries.Count);
            data.Write((byte)entries);
            for (int i = 0; i < entries; i++)
            {
                data.Write(Entries[i].RoundSeconds);
                data.Write(Entries[i].Text);
                data.Write(Entries[i].Delta);
            }
        }

        private static List<Line> ReadLines(BinaryReader data)
        {
            List<Line> lines = new();
            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                lines.Add(Line.Read(data));
            }

            return lines;
        }

        private static void Write(BinaryWriter data, List<Line> lines)
        {
            data.Write((ushort)lines.Count);
            foreach (Line line in lines)
            {
                line.Write(data);
            }
        }

        /// <summary>An order, or several alike.</summary>
        public sealed class Line
        {
            /// <summary>The first one's number; 0 on a line the screen made itself, before the server has answered.</summary>
            public int Id { get; set; }

            public int Amount { get; set; }

            public string Name { get; set; } = string.Empty;

            /// <summary>Of each; 0 when Cargo doesn't ask for money.</summary>
            public int Price { get; set; }

            public string By { get; set; } = string.Empty;

            /// <summary>Who pays when that isn't Cargo; empty when it is.</summary>
            public string PaidBy { get; set; } = string.Empty;

            public string Reason { get; set; } = string.Empty;

            /// <summary>A department's free order, which only the department takes back.</summary>
            public bool IsDepartments { get; set; }

            /// <summary>It can't be taken out from here: a department's, or one from the materials market.</summary>
            public bool IsFixed { get; set; }

            /// <summary>The console may add more of it.</summary>
            public bool TakesMore { get; set; }

            public static Line Read(BinaryReader data) => new()
            {
                Id = data.ReadInt32(),
                Amount = data.ReadUInt16(),
                Name = data.ReadString(),
                Price = data.ReadInt32(),
                By = data.ReadString(),
                PaidBy = data.ReadString(),
                Reason = data.ReadString(),
                IsDepartments = data.ReadBoolean(),
                IsFixed = data.ReadBoolean(),
                TakesMore = data.ReadBoolean(),
            };

            public void Write(BinaryWriter data)
            {
                data.Write(Id);
                data.Write((ushort)Amount);
                data.Write(Name);
                data.Write(Price);
                data.Write(By);
                data.Write(PaidBy);
                data.Write(Reason);
                data.Write(IsDepartments);
                data.Write(IsFixed);
                data.Write(TakesMore);
            }
        }
    }
}
