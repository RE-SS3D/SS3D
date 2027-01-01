using System.Collections.Generic;
using System.IO;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Cargo
{
    /// <summary>What the Department orders app's screen is sent.</summary>
    public sealed class DepartmentOrdersReport
    {
        /// <summary>The seconds of an order Cargo hasn't sent for.</summary>
        public const int InCart = -1;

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

        /// <summary>The order in the cart (<see cref="InCart"/>) or on its way; its id is 0 when there is none. Seconds are how long until the crate comes.</summary>
        public (int Id, string Name, string By, int Seconds) OnItsWay { get; set; } = (0, string.Empty, string.Empty, 0);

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
                OnItsWay = (data.ReadInt32(), data.ReadString(), data.ReadString(), data.ReadInt32()),
            };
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
            data.Write(OnItsWay.Id);
            data.Write(OnItsWay.Name);
            data.Write(OnItsWay.By);
            data.Write(OnItsWay.Seconds);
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
    }
}
