using System.Collections.Generic;
using System.Linq;
using SS3D.Systems.Examine;

namespace SS3D.Systems.Paper
{
    /// <summary>
    /// Examine lines for a page's stamps, from its flags (synced to every client). The marks are big and inked, so
    /// what it's stamped reads from any distance. Who brought the stamp down never shows: a stamp can be stolen, and
    /// nothing on the page says whose hand held it.
    /// </summary>
    public static class StampExamine
    {
        /// <summary>Adds "It's stamped APPROVED and CAPTAIN.".</summary>
        public static void Append(NetworkedCanvas canvas, List<ExamineSection> sections, string what = "It's")
        {
            List<string> stamps = Stamps(canvas);
            if (stamps.Count > 0)
            {
                sections.Add(new ExamineSection($"{what} stamped {Join(stamps)}."));
            }
        }

        /// <summary>The words of the page's stamps that set a flag, by stamp id.</summary>
        public static List<string> Stamps(NetworkedCanvas canvas)
        {
            List<string> stamps = new();
            if (canvas == null || canvas.Flags.Count == 0)
            {
                return stamps;
            }

            foreach (PaperStampEntry entry in PaperSettings.Get().Stamps.OrderBy(stamp => stamp.Id))
            {
                if (!string.IsNullOrEmpty(entry.Flag) && canvas.HasFlag(entry.Flag))
                {
                    stamps.Add(string.IsNullOrWhiteSpace(entry.Label) ? entry.Name : entry.Label);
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
