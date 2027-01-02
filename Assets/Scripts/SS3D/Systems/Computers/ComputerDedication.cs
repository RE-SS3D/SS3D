namespace SS3D.Systems.Computers
{
    /// <summary>A station computer set up for one job: that job's app is on it, and up when it is turned on.</summary>
    public static class ComputerDedication
    {
        /// <summary>
        /// Server: dedicates <paramref name="computer"/> to the app <paramref name="appId"/>, or takes the app off again. What
        /// it was dedicated to otherwise stays.
        /// </summary>
        public static void ServerDedicate(this ComputerDevice computer, string appId, bool on)
        {
            if (on && ComputerAppCatalog.TryGet(appId, out ComputerAppDefinition app))
            {
                computer.StartApp = app.Id;
                computer.ServerInstall(app); // refused when it has it, which is as good
            }
            else if (!on)
            {
                if (computer.StartApp == appId)
                {
                    computer.StartApp = null;
                }

                computer.ServerRemove(appId);
            }

            computer.ServerChanged();
        }
    }
}
