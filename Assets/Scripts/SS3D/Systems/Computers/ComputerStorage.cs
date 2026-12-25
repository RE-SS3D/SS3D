using System.Collections.Generic;

namespace SS3D.Systems.Computers
{
    /// <summary>The apps on a device and the room they take (pda.md §3), by /tg/'s <c>store_file</c> rules. Plain rules, no network.</summary>
    public sealed class ComputerStorage
    {
        public const int PdaCapacity = 64;
        public const int LargeCapacity = 128;

        private readonly ComputerKinds _kind;
        private readonly List<ComputerAppDefinition> _apps = new();

        public ComputerStorage(ComputerKinds kind, int capacity)
        {
            _kind = kind;
            Capacity = capacity;
        }

        /// <summary>In the order they were installed.</summary>
        public IReadOnlyList<ComputerAppDefinition> Apps => _apps;

        public int Capacity { get; }

        public int Used
        {
            get
            {
                int used = 0;
                foreach (ComputerAppDefinition app in _apps)
                {
                    used += app.Size;
                }

                return used;
            }
        }

        public int Free => Capacity - Used;

        public bool Has(string id) => Find(id) != null;

        public ComputerAppDefinition Find(string id)
        {
            foreach (ComputerAppDefinition app in _apps)
            {
                if (app.Id == id)
                {
                    return app;
                }
            }

            return null;
        }

        public ComputerInstallRefusal CheckInstall(ComputerAppDefinition app)
        {
            if (Has(app.Id))
            {
                return ComputerInstallRefusal.AlreadyInstalled;
            }

            if ((app.RunsOn & _kind) == 0)
            {
                return ComputerInstallRefusal.NotForThisDevice;
            }

            return app.Size > Free ? ComputerInstallRefusal.NoSpace : ComputerInstallRefusal.None;
        }

        public ComputerInstallRefusal Install(ComputerAppDefinition app)
        {
            ComputerInstallRefusal refusal = CheckInstall(app);
            if (refusal == ComputerInstallRefusal.None)
            {
                _apps.Add(app);
            }

            return refusal;
        }

        /// <summary>False when it isn't there or is part of the system.</summary>
        public bool Remove(string id)
        {
            ComputerAppDefinition app = Find(id);
            return app != null && !app.IsSystem && _apps.Remove(app);
        }
    }
}
