using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Examine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Examine lines for a page's stamps, from its flags (who stamped each one, synced to every client). The marks
    /// are big and inked, so what it's stamped reads from any distance; who stamped it only up close.
    /// </summary>
    public static class StampExamine
    {
        /// <summary>Adds "It's stamped APPROVED and CAPTAIN." and, up close, who stamped them.</summary>
        public static void Append(NetworkedCanvas canvas, List<ExamineSection> sections, string what = "It's")
        {
            List<(string Label, string By)> stamps = Stamps(canvas);
            if (stamps.Count == 0)
            {
                return;
            }

            sections.Add(new ExamineSection($"{what} stamped {Join(stamps.Select(s => s.Label).ToList())}."));
            List<string> stampers = stamps.Select(s => s.By).Distinct().ToList();
            sections.Add(new ExamineSection(stampers.Count == 1
                ? $"Stamped by {stampers[0]}."
                : "Stamped " + string.Join("; ", stamps.Select(s => $"{s.Label} by {s.By}")) + ".",
                ExamineBand.Close));
        }

        /// <summary>The page's stamps that set a flag, by stamp id: their word and who stamped them.</summary>
        public static List<(string Label, string By)> Stamps(NetworkedCanvas canvas)
        {
            List<(string, string)> stamps = new();
            if (canvas == null || canvas.Flags.Count == 0)
            {
                return stamps;
            }

            foreach (PaperStampEntry entry in PaperSettings.Get().Stamps.OrderBy(stamp => stamp.Id))
            {
                if (!string.IsNullOrEmpty(entry.Flag) && canvas.TryGetFlag(entry.Flag, out string by))
                {
                    string label = string.IsNullOrWhiteSpace(entry.Label) ? entry.Name : entry.Label;
                    stamps.Add((label, string.IsNullOrWhiteSpace(by) ? "someone" : by));
                }
            }

            return stamps;
        }

        /// <summary>"A", "A and B", "A, B and C".</summary>
        public static string Join(IReadOnlyList<string> words) => words.Count switch
        {
            0 => string.Empty,
            1 => words[0],
            _ => string.Join(", ", words.Take(words.Count - 1)) + " and " + words[words.Count - 1],
        };
    }
}
