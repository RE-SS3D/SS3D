using System;

namespace SS3D.Editor.Automation
{
    /// <summary>
    /// Runs xdotool for <see cref="LobbyLifecyclePilot"/>'s remote client, for window lookup only: xdotool's XTEST input would
    /// raise GNOME's remote-interaction portal dialog every run.
    /// </summary>
    internal static class XdotoolRunner
    {
        public static string Run(string arguments)
        {
            System.Diagnostics.ProcessStartInfo info = new("xdotool", arguments)
            {
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
            };
            using System.Diagnostics.Process process = System.Diagnostics.Process.Start(info);
            string output = process.StandardOutput.ReadToEnd();
            string error = process.StandardError.ReadToEnd();
            if (!process.WaitForExit(10000) || process.ExitCode != 0)
                throw new InvalidOperationException($"xdotool {arguments} failed: {error}");
            return output;
        }
    }
}
