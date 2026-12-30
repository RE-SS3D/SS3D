using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Humanoid;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>How a belt ran from one server tick on.</summary>
    [Serializable]
    public struct ConveyorSpell
    {
        /// <summary>As <see cref="ConveyorRun.Now"/>.</summary>
        public float Run;

        public uint Since;
    }

    /// <summary>
    /// How a belt runs and how it ran lately, so a step knows what a remote owner saw (<see cref="BodyCarriers"/>), also when
    /// the lever was thrown more than once meanwhile.
    /// </summary>
    [Serializable]
    public struct ConveyorRun
    {
        /// <summary>
        /// The part of <see cref="ConveyorRules.Speed"/> it runs at, 1 at most: the lever's multitool setting. The way the belt
        /// faces, less than 0 backwards, 0 stopped.
        /// </summary>
        public float Now;

        /// <summary>The server tick it changed on.</summary>
        public uint Tick;

        /// <summary>Before that, the latest first, as far back as an owner's claim counts (<see cref="BodyMoveReplicate.MaxTicksBack"/>).</summary>
        public ConveyorSpell[] Earlier;

        public readonly float At(uint seenTick)
        {
            if (seenTick >= Tick || Earlier == null)
            {
                return Now;
            }

            for (int i = 0; i < Earlier.Length; i++)
            {
                if (seenTick >= Earlier[i].Since)
                {
                    return Earlier[i].Run;
                }
            }

            return Earlier.Length > 0 ? Earlier[^1].Run : Now;
        }

        /// <summary>The same belt, running at <paramref name="run"/> from <paramref name="tick"/> on.</summary>
        public readonly ConveyorRun Then(float run, uint tick)
        {
            List<ConveyorSpell> earlier = new();
            // Changed twice in one tick, nobody saw the first.
            if (Tick < tick)
            {
                earlier.Add(new ConveyorSpell { Run = Now, Since = Tick });
            }

            uint oldest = tick > BodyMoveReplicate.MaxTicksBack ? tick - BodyMoveReplicate.MaxTicksBack : 0;
            for (int i = 0; Earlier != null && i < Earlier.Length && (earlier.Count == 0 || earlier[^1].Since > oldest); i++)
            {
                earlier.Add(Earlier[i]);
            }

            return new ConveyorRun { Now = run, Tick = tick, Earlier = earlier.ToArray() };
        }
    }
}
