#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>One pose jump seen while playing in the Editor: what the body was doing, and the frames round it. A line of the day's log.</summary>
    [Serializable]
    public sealed class PoseJumpRecord
    {
        /// <summary>A day's log grows no larger than this, bytes.</summary>
        private const long LargestLog = 20L * 1024L * 1024L;

        public string Clock;
        public string Body;
        public string Scene;
        /// <summary>The points over half their limits, the furthest past first, and how far each jumped (cm, or degrees for a turn).</summary>
        public List<string> Points = new();
        public List<float> Jumps = new();
        public Doing Before;
        public Doing At;
        /// <summary>The frames round the jump, oldest first; <see cref="JumpFrame"/> is the one that jumped.</summary>
        public List<Frame> Frames = new();
        public int JumpFrame;

        /// <summary>What the body does in one frame.</summary>
        [Serializable]
        public struct Doing
        {
            public string Stance;
            public string Mode;
            public string Action;
            public float ActionTime;
            public float ActionWeight;
            public string Loop;
            public string Floor;
            public bool Seated;
            public bool Floating;
            public bool Dragged;
            public bool HasAim;
            public bool HasGun;
            public float Limp;
            public float Speed;
            /// <summary>Seconds between the body's full poses; 0 poses every frame.</summary>
            public float Interval;

            /// <summary>What it does, in a few words, for grouping.</summary>
            public readonly string Summary =>
                $"{(string.IsNullOrEmpty(Action) ? string.IsNullOrEmpty(Loop) ? "no action" : Loop : Action)}, {Mode}, {Stance}"
                + (Floor == nameof(ProceduralFloorPhase.None) ? string.Empty : $", {Floor}") + (Seated ? ", seated" : string.Empty)
                + (Floating ? ", floating" : string.Empty) + (Dragged ? ", dragged" : string.Empty)
                + (Speed > 0.3f ? ", moving" : string.Empty);
        }

        /// <summary>One frame: its seconds, and how far each of <see cref="PoseJumpDetector.Points"/> jumped in it.</summary>
        [Serializable]
        public struct Frame
        {
            public float Seconds;
            public float[] Jumps;
        }

        /// <summary>Where the logs are: a file a day, a JSON record a line. The folder is not in git.</summary>
        public static string Folder => Path.Combine(Path.GetDirectoryName(UnityEngine.Application.dataPath) ?? string.Empty, "Logs", "PoseJumps");

        public void Append()
        {
            try
            {
                Directory.CreateDirectory(Folder);
                FileInfo log = new(Path.Combine(Folder, $"{DateTime.Now:yyyy-MM-dd}.jsonl"));
                if (!log.Exists || log.Length < LargestLog)
                {
                    File.AppendAllText(log.FullName, JsonUtility.ToJson(this) + "\n");
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Another Editor on this project writes it now: a lost record is no reason to disturb the game.
            }
        }
    }
}
#endif
