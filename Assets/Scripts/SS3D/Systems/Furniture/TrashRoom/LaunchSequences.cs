using System.Collections.Generic;

namespace SS3D.Systems.Furniture.TrashRoom
{
    /// <summary>
    /// Server: the launches, one per link number and map. They are nobody's control's: a button pried off or a console destroyed
    /// in the middle of one leaves no door open to space, and a second control can't start one across it. <c>DisposalSubSystem</c>
    /// keeps them going.
    /// </summary>
    internal sealed class LaunchSequences
    {
        private readonly List<LaunchSequence> _all = new();

        /// <summary>The one <paramref name="control"/>'s number works, shared with every other control that has it.</summary>
        public LaunchSequence Of(MachineLink control)
        {
            int id = control.Id;
            int map = control.Map;
            foreach (LaunchSequence launch in _all)
            {
                if (launch.Id == id && launch.Map == map)
                {
                    return launch;
                }
            }

            LaunchSequence first = new(id, map);
            _all.Add(first);
            return first;
        }

        public void Tick()
        {
            for (int i = 0; i < _all.Count; i++)
            {
                _all[i].Tick();
            }
        }

        /// <summary>The map is gone, and its doors with it.</summary>
        public void Clear() => _all.Clear();
    }
}
