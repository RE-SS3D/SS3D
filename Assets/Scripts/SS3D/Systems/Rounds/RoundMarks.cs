using SS3D.Attributes;

namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The marks a round leaves that each machine keeps for itself, off the map: bullet holes, spent casings, gibbed
    /// remains, blood splats, blast scorch, cleaner foam and liquid drops in flight (blood on the floor is the floor liquid's, cleared on
    /// the server). Taken away when the round stops and when the whole station is cleared for another map
    /// (<see cref="Tile.TileSubSystem.NotifyStationClearing"/>), so none reach the next round.
    /// </summary>
    public static class RoundMarks
    {
        /// <summary>Removes every mark and returns how many there were.</summary>
        public static int ClearLocal()
        {
            return Combat.BulletHoleDecalSpawner.Clear()
                + Combat.GunLitter.Clear()
                + Health.GibRemains.ClearAll()
                + Health.BloodSplats.Clear()
                + StructuralDamage.BlastScorchSpawner.Clear()
                + Cleaning.CleanerFoam.Clear()
                + Cleaning.CleanerFoamView.Clear()
                + Liquids.LiquidDrops.Clear();
        }

        /// <summary>
        /// The Stopped clear takes the marks the moment a round stops; this catches a session that ended mid-round
        /// (a lost connection), which never sees Stopped.
        /// </summary>
        [SessionReset(StateScope.Round, ResetExpect.Clears, Reason = "client-local marks; a session lost mid-round never sees Stopped")]
        private static int ClearRound() => ClearLocal();
    }
}
