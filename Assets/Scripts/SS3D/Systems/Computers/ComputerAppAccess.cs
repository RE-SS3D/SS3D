using SS3D.Systems.IdAccess;

namespace SS3D.Systems.Computers
{
    /// <summary>
    /// What the card in a device may do with an app (pda.md §3), as /tg/'s <c>download_access</c> and <c>run_access</c>: any
    /// one of the levels is enough, and an app that names none is open to all.
    /// </summary>
    public static class ComputerAppAccess
    {
        public static bool MayDownload(ComputerAppDefinition app, AccessMask card) => card.HasAny(new AccessMask(app.DownloadAccess));

        public static bool MayRun(ComputerAppDefinition app, AccessMask card) => card.HasAny(new AccessMask(app.RunAccess));
    }
}
