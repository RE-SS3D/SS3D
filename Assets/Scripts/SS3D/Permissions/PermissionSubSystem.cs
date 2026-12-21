using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Data;
using SS3D.Data.Persistence;
using SS3D.Logging;
using SS3D.Permissions.Events;
using System;
using System.Collections.Generic;
using System.Linq;
using File = System.IO.File;
using Path = System.IO.Path;
using UserPermissionsChangedEvent = SS3D.Permissions.Events.UserPermissionsChangedEvent;

namespace SS3D.Permissions
{
    /// <summary>
    /// Handles user permission on what he can do and can't.
    /// </summary>
    public sealed class PermissionSubSystem : NetworkSubSystem
    {
        /// <summary>
        /// Dictionary of users and permissions.
        /// </summary>
        private readonly SyncDictionary<string, ServerRoleTypes> _userPermissions = new();

        /// <summary>
        /// If the server has loaded the permissions list
        /// </summary>
        public readonly SyncVar<bool> HasLoadedPermissions = new();

        /// <summary>
        /// File name to the permissions file.
        /// TODO: Move this to a PermissionSettings and create permissions via JSON.
        /// </summary>
        private const string ConfigFileName = "permissions.txt";
        /// <summary>Tracked starting permissions; copied to <see cref="ConfigFileName"/> when that is missing.</summary>
        public const string DefaultConfigFileName = "permissions.default.txt";

        private static readonly string PermissionsPath = Paths.GetPath(GamePaths.Config, true) + "/" + ConfigFileName;

        private bool _suppressPermissionSync;

        protected override void OnStart()
        {
            base.OnStart();

            _userPermissions.OnChange += SyncHandleUserPermissionsChanged;
        }

        public override void OnStartClient()
        {
            base.OnStartClient();

            SyncUserPermissions();
        }

        public override void OnStartServer()
        {
            base.OnStartServer();
        }

        /// <summary>
        /// Exports the current permission table for persistence contributors.
        /// </summary>
        public IEnumerable<KeyValuePair<string, ServerRoleTypes>> ExportUserPermissions()
        {
            // Silent: a client's bug report captures its map, and the roles stay out of it.
            if (this.IsRemoteClient()) yield break;
            foreach (KeyValuePair<string, ServerRoleTypes> permission in _userPermissions)
            {
                yield return permission;
            }
        }

        /// <summary>
        /// Replaces permissions from a persisted payload or legacy import.
        /// </summary>
        public void ImportUserPermissions(IEnumerable<SavedPermissionRecord> records)
        {
            if (this.RefuseOnClient()) return;
            _suppressPermissionSync = true;
            try
            {
                _userPermissions.Clear();

                if (records != null)
                {
                    foreach (SavedPermissionRecord record in records)
                    {
                        if (string.IsNullOrWhiteSpace(record.ckey) || string.IsNullOrWhiteSpace(record.role))
                        {
                            continue;
                        }

                        if (!Enum.TryParse(record.role, out ServerRoleTypes role))
                        {
                            continue;
                        }

                        _userPermissions[record.ckey] = role;
                    }
                }
            }
            finally
            {
                _suppressPermissionSync = false;
            }

            HasLoadedPermissions.Value = true;
            SyncUserPermissions();
        }

        /// <summary>
        /// Tries to get a user role.
        /// </summary>
        /// <param name="ckey">The user to get the role of.</param>
        /// <param name="userPermission">The access level of that user.</param>
        /// <returns>If the user role was found or not.</returns>
        public bool TryGetUserRole(string ckey, out ServerRoleTypes userPermission)
        {
            // A client's list is empty until the server's arrives; it never reads its own permissions file.
            if (_userPermissions.Count == 0 && !this.IsRemoteClient())
            {
                EnsurePermissionsLoaded();
            }

            if (string.IsNullOrEmpty(ckey))
            {
                Log.Verbose(this, "Ckey null while trying to get user role");

                userPermission = ServerRoleTypes.None;
                return false;
            }

            bool containsKey = _userPermissions.ContainsKey(ckey);
            userPermission = containsKey ? _userPermissions[ckey] : ServerRoleTypes.None;

            return containsKey;
        }

        /// <summary>
        /// Updates a user permission. The change raises <see cref="UserPermissionsChangedEvent"/>, on which
        /// <c>PersistenceSubSystem</c> saves the server-meta envelope (<c>ServerMeta/permissions</c>), the store that wins
        /// on the next boot. <c>Config/permissions.txt</c> is only read, as the legacy seed: a dedicated server mounts
        /// <c>Config</c> read-only, and rewriting it made <c>changeperms</c> throw after the role had already saved.
        /// </summary>
        /// <param name="ckey">The desired user to update the permission.</param>
        /// <param name="role">The new user role.</param>
        public void ChangeUserPermission(string ckey, ServerRoleTypes role)
        {
            if (this.RefuseOnClient()) return;
            ServerRoleTypes previousRole = _userPermissions.TryGetValue(ckey, out ServerRoleTypes permission) ? permission : ServerRoleTypes.None;

            Log.Debug(this, $"Updating user {ckey} role from {previousRole} to {role}");

            _userPermissions[ckey] = role;
        }

        private void EnsurePermissionsLoaded()
        {
            if (this.RefuseOnClient()) return;
            if (HasLoadedPermissions.Value)
            {
                return;
            }

            LoadPermissionsFromLegacyTxt();
        }

        /// <summary>
        /// Loads the user permissions found in the legacy txt file.
        /// </summary>
        private void LoadPermissionsFromLegacyTxt()
        {
            if (this.RefuseOnClient()) return;
            Log.Debug(this, "Loading permission data from file", Logs.ServerOnly);
            
            if (!HasLoadedPermissions.Value)
            {
                CreatePermissionsFileIfNotExists();
            }

            string[] lines = File.ReadAllLines(PermissionsPath);

            foreach (string line in lines)
            {
                if (string.IsNullOrEmpty(line))
                {
                    continue;
                }

                string[] words = line.Split(" ");

                string ckey = words[0];
                Enum.TryParse(words[1], out ServerRoleTypes role);

                _userPermissions.Add(ckey, role);

                Log.Debug(this, "Found user permission {ckey} as {role}", Logs.ServerOnly, ckey, role);
            }

            HasLoadedPermissions.Value = true;
        }

        private void CreatePermissionsFileIfNotExists()
        {
            if (this.RefuseOnClient()) return;
            if (File.Exists(PermissionsPath))
            {
                return;
            }

            // The tracked default seeds the live file, which the game rewrites and git ignores.
            string defaults = Path.Combine(Path.GetDirectoryName(PermissionsPath) ?? "", DefaultConfigFileName);
            Log.Debug(this, "Permissions file not found, creating it from {defaults}", Logs.ServerOnly, defaults);
            if (File.Exists(defaults))
                File.Copy(defaults, PermissionsPath);
            else
                File.WriteAllText(PermissionsPath, string.Empty);
        }

        /// <summary>
        /// Used to update clients about which user has which permission.
        /// </summary>
        private void SyncUserPermissions()
        {
            Dictionary<string, ServerRoleTypes> dictionary = _userPermissions.ToDictionary(pair => pair.Key, pair => pair.Value);

            UserPermissionsChangedEvent permissionsChangedEvent = new(dictionary);
            permissionsChangedEvent.Invoke(this);
        }

        private void SyncHandleUserPermissionsChanged(SyncDictionaryOperation op, string key, ServerRoleTypes value, bool asServer)
        {
            if (_suppressPermissionSync)
            {
                return;
            }

            if (!asServer && IsHostInitialized)
            {
                return;
            }

            SyncUserPermissions();
        }

        /// <summary>
        /// Returns if the user is at least at a level of access.
        /// </summary>
        /// <param name="ckey">The user to check permission for</param>
        /// <param name="permissionLevelCheck">The lowest required permission to perform the action.</param>
        /// <returns></returns>
        public bool IsAtLeast(string ckey, ServerRoleTypes permissionLevelCheck)
        {
            TryGetUserRole(ckey, out ServerRoleTypes userPermission);

            return userPermission >= permissionLevelCheck;

        }
    }
}
