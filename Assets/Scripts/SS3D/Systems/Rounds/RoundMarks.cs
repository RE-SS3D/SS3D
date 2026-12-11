namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The marks a round leaves that each machine keeps for itself, off the map: bullet holes, spent casings, gibbed
    /// remains, blood splats, blast scorch and liquid drops in flight (blood on the floor is the floor liquid's, cleared on
    /// the server). Taken away when the round stops and when the whole station is cleared for another map
    /// (<see cref="Tile.TileSubSystem.NotifyStationClearing"/>), so none reach the next round.
    /// </summary>
    public static class RoundMarks
    {
        public static void ClearLocal()
        {
            Combat.BulletHoleDecalSpawner.Clear();
            Combat.GunLitter.Clear();
            Health.GibRemains.ClearAll();
            Health.BloodSplats.Clear();
            StructuralDamage.BlastScorchSpawner.Clear();
            Liquids.LiquidDrops.Clear();
        }
    }
}
