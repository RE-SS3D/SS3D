using System.Collections.Generic;
using SS3D.Systems.Entities;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>The per-speaker line stacks of <see cref="LocalSpeechBubbleController"/>: a new line goes on top, the oldest drops off.</summary>
    internal static class SpeechStacks
    {
        public static void Push(Dictionary<Entity, List<ActiveSpeech>> stacks, Entity speaker, int maxStack, ActiveSpeech line)
        {
            if (!stacks.TryGetValue(speaker, out List<ActiveSpeech> stack))
            {
                stack = new List<ActiveSpeech>(maxStack);
                stacks[speaker] = stack;
            }

            stack.Add(line);
            while (stack.Count > Mathf.Max(1, maxStack))
            {
                stack.RemoveAt(0);
            }
        }
    }
}
