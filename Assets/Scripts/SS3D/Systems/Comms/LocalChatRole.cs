using SS3D.Core;
using SS3D.Core.Settings;
using SS3D.Permissions;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// The local player's standing in chat (comms.md §7): admins get ADMIN, /pm and the reply-to-AHELP prompts. Read
    /// from permissions directly so Comms needn't depend on Session, which already depends on Comms.
    /// </summary>
    public static class LocalChatRole
    {
        public static bool IsAdmin() => SubSystems.TryGet(out PermissionSubSystem permissions)
            && permissions.HasLoadedPermissions.Value
            && !string.IsNullOrEmpty(LocalPlayer.Ckey)
            && permissions.IsAtLeast(LocalPlayer.Ckey, ServerRoleTypes.Administrator);
    }
}
