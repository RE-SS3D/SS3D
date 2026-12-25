namespace SS3D.Systems.Computers.Apps
{
    /// <summary>What the Software Hub says of an app: why it can't be downloaded, or that it can.</summary>
    public enum HubState : byte
    {
        Available = 0,
        Installed = 1,
        Downloading = 2,
        NotForThisDevice = 3,
        NoSignal = 4,
        NoAccess = 5,
        NoSpace = 6,

        /// <summary>Another download is running: there is one at a time.</summary>
        Busy = 7,
    }
}
