using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Entities;
using SS3D.Systems.IdAccess;
using SS3D.Systems.Roles;

namespace SS3D.Systems.Cargo.Mail
{
    /// <summary>Somebody mail can be for. It stays theirs in whatever body they are, so it goes by the mind and not by an ID.</summary>
    public readonly struct MailAddressee
    {
        public MailAddressee(Mind mind, string name, string job, Department payDepartment)
        {
            Mind = mind;
            Name = name;
            Job = job;
            PayDepartment = payDepartment;
        }

        public Mind Mind { get; }

        public string Name { get; }

        public string Job { get; }

        /// <summary>Whose colour the letter has.</summary>
        public Department PayDepartment { get; }

        /// <summary>Server: the crew alive now, each once. No ghosts, observers or operatives.</summary>
        public static List<MailAddressee> Living()
        {
            List<MailAddressee> living = new();
            if (!SubSystems.TryGet(out EntitySubSystem entities) || !SubSystems.TryGet(out RoleSubSystem roles))
            {
                return living;
            }

            foreach (Entity entity in entities.SpawnedPlayers)
            {
                Player player = entity is Human && entity.HasMind ? entity.Mind.player.Value : null;
                if (player != null && !entities.IsObserver(player) && !roles.IsOperative(player) && roles.TryGetRole(player, out RoleData role))
                {
                    living.Add(new MailAddressee(entity.Mind, entity.Mind.DisplayName, role.Name, role.PayDepartment));
                }
            }

            return living;
        }
    }
}
