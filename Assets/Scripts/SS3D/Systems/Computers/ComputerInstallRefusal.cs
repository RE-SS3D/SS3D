namespace SS3D.Systems.Computers
{
    /// <summary>Why an app can't be installed.</summary>
    public enum ComputerInstallRefusal
    {
        None = 0,
        AlreadyInstalled = 1,
        NotForThisDevice = 2,
        NoSpace = 3,
    }
}
