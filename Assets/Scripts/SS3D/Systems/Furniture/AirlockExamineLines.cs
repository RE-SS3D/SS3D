using System.Collections.Generic;
using SS3D.Systems.Examine;

namespace SS3D.Systems.Furniture
{
    /// <summary>An airlock's examine lines for welds and dropped bolts (/tg/ shows both on the door).</summary>
    public static class AirlockExamineLines
    {
        public const string WeldedKey = "examine.airlock.welded";
        public const string WeldedFallback = "It has been welded shut.";
        public const string BoltedKey = "examine.airlock.bolted";
        public const string BoltedFallback = "Its bolts are down.";

        public static void Append(List<ExamineSection> sections, bool welded, bool bolted)
        {
            if (welded)
            {
                sections.Add(new ExamineSection(ExamineText.Get(WeldedKey, WeldedFallback)));
            }

            if (bolted)
            {
                sections.Add(new ExamineSection(ExamineText.Get(BoltedKey, BoltedFallback)));
            }
        }
    }
}
