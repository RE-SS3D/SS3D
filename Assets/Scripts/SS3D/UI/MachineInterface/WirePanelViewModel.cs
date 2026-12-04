using System.Collections.Generic;

namespace SS3D.UI.MachineInterface
{
    public sealed class WirePanelWireViewData
    {
        public byte Colour { get; set; }

        public int Top { get; set; }

        public int Bottom { get; set; }

        public bool Cut { get; set; }

        public string Name { get; set; } = string.Empty;
    }

    public sealed class WirePanelLampViewData
    {
        public string Label { get; set; } = string.Empty;

        /// <summary><see cref="SS3D.Systems.Engineering.WireLampTone"/> as a byte.</summary>
        public byte Tone { get; set; }
    }

    public sealed class WirePanelViewModel : IMachineInterfaceViewModel
    {
        public string Title { get; set; } = "Machine";

        /// <summary><see cref="SS3D.Systems.Engineering.WireKind"/> as a byte.</summary>
        public byte Kind { get; set; }

        public string Subtitle { get; set; } = string.Empty;

        public string StateLine { get; set; } = string.Empty;

        public WirePanelTool HeldTool { get; set; }

        public bool Insulated { get; set; }

        public string KnownReason { get; set; } = string.Empty;

        public bool Live { get; set; }

        public List<WirePanelWireViewData> Wires { get; } = new();

        public List<WirePanelLampViewData> Lamps { get; } = new();

        public int SaySequence { get; set; }

        public string SayText { get; set; } = string.Empty;

        public int ZapSequence { get; set; }

        public bool ZapHurt { get; set; }

        public int ZapWire { get; set; } = -1;

        public float ZapAt { get; set; } = 0.5f;
    }

    public static class WirePanelSnapshotMapper
    {
        public static WirePanelViewModel ToViewModel(WirePanelSnapshot snapshot)
        {
            WirePanelViewModel model = new()
            {
                Title = snapshot.Title ?? string.Empty,
                Kind = snapshot.Kind,
                Subtitle = snapshot.Subtitle ?? string.Empty,
                StateLine = snapshot.StateLine ?? string.Empty,
                HeldTool = (WirePanelTool)snapshot.HeldTool,
                Insulated = snapshot.Insulated,
                KnownReason = snapshot.KnownReason ?? string.Empty,
                Live = snapshot.Live,
                SaySequence = snapshot.SaySequence,
                SayText = snapshot.SayText ?? string.Empty,
                ZapSequence = snapshot.ZapSequence,
                ZapHurt = snapshot.ZapHurt,
                ZapWire = snapshot.ZapWire,
                ZapAt = snapshot.ZapAt / 255f,
            };

            if (snapshot.Wires != null)
            {
                foreach (WirePanelWireSnapshot wire in snapshot.Wires)
                {
                    model.Wires.Add(new WirePanelWireViewData
                    {
                        Colour = wire.Colour,
                        Top = wire.Top,
                        Bottom = wire.Bottom,
                        Cut = wire.Cut,
                        Name = wire.Name ?? string.Empty,
                    });
                }
            }

            int lamps = snapshot.LampLabels == null || snapshot.LampTones == null
                ? 0
                : System.Math.Min(snapshot.LampLabels.Length, snapshot.LampTones.Length);
            for (int i = 0; i < lamps; i++)
            {
                model.Lamps.Add(new WirePanelLampViewData { Label = snapshot.LampLabels[i] ?? string.Empty, Tone = snapshot.LampTones[i] });
            }

            return model;
        }
    }
}
