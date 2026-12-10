using SS3D.Systems.Furniture;

namespace SS3D.UI.MachineInterface
{
    /// <summary>
    /// <c>AssetDatabases.Sounds</c> clip ids for a machine's wire panel (<see cref="WirePanelController"/>), the owner's
    /// Sound Bible picks: /tg/'s tools' <c>usesound</c>s.
    /// </summary>
    public static class WirePanelAudioTrackIds
    {
        /// <summary>A wire cut or mended: /tg/'s wirecutters' <c>wirecutter.ogg</c>, the recording the nuke's wires use.</summary>
        public const string Cut = NukeAudioTrackIds.WireCut;

        /// <summary>A wire pulsed: /tg/'s multitool's <c>empty.ogg</c>, the clip the energy guns click with.</summary>
        public const string Pulse = "f81c57554fbf4295a474b3b2afe5c27b";
    }
}
