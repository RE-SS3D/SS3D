#pragma warning disable SS3D0012 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt L2)
using FishNet.Object;
using SS3D.Core.Settings;
using SS3D.Logging;
using SS3D.Systems.PlayerControl.Messages;

namespace SS3D.Systems.PlayerControl
{
    /// <summary>
    /// Class that exists until the player sends auth information
    /// </summary>
    public sealed class UnauthorizedPlayer : NetworkBehaviour
    {
        public override void OnStartClient()
        {
            base.OnStartClient();

            Setup();
        }

        [Client(RequireOwnership = true)]
        private void Setup()
        {
            // DISABLE_QOL_ATTRIBUTES turns the attribute above into a label, and every client sees each
            // newcomer's UnauthorizedPlayer spawn: without this check they all log in again.
            if (!IsOwner)
            {
                return;
            }

            string ckey = LocalPlayer.Ckey;

            bool testingServerOnlyInEditor = IsServerInitialized && !IsHostInitialized && UnityEngine.Application.isEditor;
            if (testingServerOnlyInEditor)
            {
                return;
            }

            Log.Debug(this, "Attempting authentication for user {ckey}", Logs.ClientOnly, ckey);

            UserAuthorizationMessage userAuthorizationMessage = new(ckey, LocalPlayer.AccessToken);
            ClientManager.Broadcast(userAuthorizationMessage);
        }
    }
}
