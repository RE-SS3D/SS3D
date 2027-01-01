using System.Collections.Generic;

namespace SS3D.Systems.Roles
{
    /// <summary>Server: players whose role is fixed for the session, whatever they prefer (<see cref="RoleSubSystem.ForceRole"/>).</summary>
    public sealed class ForcedRoles
    {
        private readonly Dictionary<string, RoleData> _roles = new();

        /// <summary>Fixes <paramref name="ckey"/>'s role, or frees it when <paramref name="role"/> is null. False when there is no such role.</summary>
        public bool TrySet(string ckey, string role, IReadOnlyDictionary<string, RoleData> known)
        {
            if (role == null)
            {
                _roles.Remove(ckey);
                return true;
            }

            if (!known.TryGetValue(role, out RoleData data))
            {
                return false;
            }

            _roles[ckey] = data;
            return true;
        }

        public bool Has(string ckey) => _roles.ContainsKey(ckey);

        public bool TryGet(string ckey, out RoleData role)
        {
            role = null;
            return ckey != null && _roles.TryGetValue(ckey, out role);
        }
    }
}
