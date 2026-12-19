using FishNet;
using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// Host: <c>wait_remote_clients &lt;n&gt;</c> waits for exactly n remote connections, so a script can wait for a client
    /// to leave or come back (mppm:stored-out-of-range).
    /// </summary>
    public static class RemoteClientsAutomation
    {
        public static bool Handles(string opcode) => opcode == "wait_remote_clients";

        public static IEnumerator Run(string opcode, string[] args, float timeoutSeconds)
        {
            if (opcode != "wait_remote_clients")
                throw new InvalidOperationException($"RemoteClientsAutomation has no step {opcode}");

            int count = int.Parse(args[0], CultureInfo.InvariantCulture);
            float start = Time.time;
            while (RemoteClientCount() != count)
            {
                if (Time.time - start > timeoutSeconds)
                    throw new TimeoutException($"Timed out after {timeoutSeconds}s waiting for wait_remote_clients {count}");
                yield return null;
            }
        }

        private static int RemoteClientCount() =>
            InstanceFinder.ServerManager.Clients.Values.Count(connection => !connection.IsLocalClient);
    }
}
