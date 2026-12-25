using System.Collections.Generic;
using System.IO;
using SS3D.Core;
using SS3D.Systems.Computers;
using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Roles
{
    /// <summary>The crew manifest as an app (pda.md §5; /tg/ <c>crewmanifest.dm</c>): names and jobs, by department.</summary>
    public sealed class CrewManifestApp : ComputerApp
    {
        public const string AppId = "manifest";

        private RoleSubSystem _roles;

        public override string Id => AppId;

        public static List<(Department Department, string Name, string Job)> Read(BinaryReader data)
        {
            List<(Department, string, string)> crew = new();
            for (int left = data.ReadUInt16(); left > 0; left--)
            {
                crew.Add(((Department)data.ReadByte(), data.ReadString(), data.ReadString()));
            }

            return crew;
        }

        public override void Write(BinaryWriter data)
        {
            int count = _roles != null ? _roles.Manifest.Count : 0;
            data.Write((ushort)count);
            for (int i = 0; i < count; i++)
            {
                CrewManifestEntry entry = _roles.Manifest[i];
                data.Write((byte)IdAccessSubSystem.DepartmentForRole(entry.Job));
                data.Write(entry.Name ?? string.Empty);
                data.Write(entry.Job ?? string.Empty);
            }
        }

        protected override void OnInstalled()
        {
            if (SubSystems.TryGet(out _roles))
            {
                _roles.ManifestChanged += Changed;
            }
        }

        protected override void OnRemoved()
        {
            if (_roles != null)
            {
                _roles.ManifestChanged -= Changed;
            }
        }
    }
}
