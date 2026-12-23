using System;
using System.Collections;
using FishNet;
using SS3D.Core;
using SS3D.Systems.Rounds;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// <c>use_station &lt;map&gt; &lt;mode&gt;</c>: a host's next round loads this map and mode, so a scenario plays a stable
    /// fixture and not the shipped default. Map names may not contain spaces here.
    /// </summary>
    public sealed class StationAutomation : IRemoteProofSteps
    {
        /// <summary>How long the server gets to take the settings (seconds).</summary>
        private const float SettingsSeconds = 10f;

        public bool Handles(string opcode) => opcode == "use_station";

        public IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            if (!InstanceFinder.IsClientStarted)
                throw new InvalidOperationException("use_station asks as an admin client, which a dedicated server has none of: start it with -map=.");

            (string map, string mode) = (args[0], args[1]);
            ServerSettingsService service = SubSystems.Get<ServerSettingsService>();
            ServerSettings settings = service.Current;
            settings.Map = map;
            settings.Mode = mode;
            service.CmdUpdateServerSetting(ServerSetting.Map, settings);
            service.CmdUpdateServerSetting(ServerSetting.Mode, settings);

            // The server refuses a map it hasn't got; the round would then run on another one.
            float start = Time.time;
            while (service.Current.Map != map || service.Current.Mode != mode)
            {
                if (Time.time - start > SettingsSeconds)
                    throw new TimeoutException($"the server never took {map} {mode}: it holds {service.Current.Map} {service.Current.Mode}");

                yield return null;
            }
        }
    }
}
