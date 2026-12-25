using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using SS3D.Systems.Entities.Humanoid.Procedural;
using UnityEditor;
using UnityEngine;

namespace SS3D.Systems.Entities.Editor
{
    /// <summary>Says what the pose jumps logged while playing have in common (<see cref="PoseJumpRecord"/>): the last day played.</summary>
    public static class PoseJumpSummary
    {
        [MenuItem("SS3D/Animation/Summarize Pose Jumps")]
        private static void Summarize()
        {
            string log = Directory.Exists(PoseJumpRecord.Folder)
                ? Directory.GetFiles(PoseJumpRecord.Folder, "*.jsonl").OrderBy(path => path, System.StringComparer.Ordinal).LastOrDefault()
                : null;
            if (log == null)
            {
                UnityEngine.Debug.Log("[PoseJumpSummary] No pose jumps logged yet.");
                return;
            }

            List<PoseJumpRecord> records = File.ReadLines(log).Where(line => line.Length > 0).Select(JsonUtility.FromJson<PoseJumpRecord>).ToList();
            StringBuilder text = new($"[PoseJumpSummary] {records.Count} pose jumps in {log}\n");
            foreach (IGrouping<string, PoseJumpRecord> group in records.Where(record => record.Points.Count > 0)
                .GroupBy(record => $"{record.Points[0]}: {record.At.Summary}").OrderByDescending(group => group.Count()))
            {
                text.Append(group.Count()).Append(" x ").Append(group.Key)
                    .Append(", up to ").Append(Mathf.RoundToInt(group.Max(record => record.Jumps[0])))
                    .Append(", last at ").AppendLine(group.Last().Clock);
            }

            UnityEngine.Debug.Log(text.ToString());
        }
    }
}
