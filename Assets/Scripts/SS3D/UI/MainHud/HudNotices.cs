using SS3D.Core;
using SS3D.Systems.Comms;

namespace SS3D.UI.MainHud
{
    /// <summary>What the HUD has to tell the player in words (the map editor's and the body's gear refusals): a line in the action feed.</summary>
    internal static class HudNotices
    {
        public static void Show(string message)
        {
            if (SubSystems.TryGet(out CommsFeedController feed))
            {
                feed.ShowNotice(message);
            }
        }
    }
}
