using System.Globalization;
using System.Text;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>A snapshot as plain lines, for the <c>inspect</c> console command and tests.</summary>
    public static class InspectText
    {
        public static string Format(InspectSnapshot snapshot)
        {
            StringBuilder text = new();
            text.Append(snapshot.Name);
            if (!string.IsNullOrEmpty(snapshot.Subtitle))
            {
                text.Append(" (").Append(snapshot.Subtitle).Append(')');
            }

            if (!string.IsNullOrEmpty(snapshot.Status))
            {
                text.Append(" [").Append(snapshot.Status).Append(']');
            }

            text.Append(" — ").Append(snapshot.Target.LogKey);
            foreach (InspectSection section in snapshot.Sections ?? System.Array.Empty<InspectSection>())
            {
                text.Append('\n').Append(section.Title);
                foreach (InspectRow row in section.Rows ?? System.Array.Empty<InspectRow>())
                {
                    text.Append("\n  ").Append(row.Label);
                    if (row.Type != InspectRowType.Action)
                    {
                        text.Append(": ").Append(ValueOf(row));
                    }

                    if (!string.IsNullOrEmpty(row.Hint))
                    {
                        text.Append(" (").Append(row.Hint).Append(')');
                    }

                    if (!string.IsNullOrEmpty(row.Key))
                    {
                        text.Append(" {").Append(row.Key).Append('}');
                    }

                    if ((row.Flags & InspectRowFlags.Edited) != 0)
                    {
                        text.Append(" *");
                    }
                }

                if (section.Omitted > 0)
                {
                    text.Append("\n  … ").Append(section.Omitted.ToString(CultureInfo.InvariantCulture)).Append(" more");
                }
            }

            foreach (InspectLogLine line in snapshot.Log ?? System.Array.Empty<InspectLogLine>())
            {
                text.Append('\n').Append(line.Time).Append(' ').Append(line.Admin).Append(": ").Append(line.Text);
                if (line.Undo == InspectUndoState.Undone)
                {
                    text.Append(" (undone)");
                }
            }

            return text.ToString();
        }

        private static string ValueOf(InspectRow row) => row.Type switch
        {
            InspectRowType.Toggle => row.Value == "1" ? "on" : "off",
            InspectRowType.Choice when int.TryParse(row.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)
                && row.Options != null && i >= 0 && i < row.Options.Length => row.Options[i],
            InspectRowType.Link => row.Value + " → " + row.Link.LogKey,
            InspectRowType.Meter => row.Value,
            _ => row.Value,
        };
    }
}
