namespace SS3D.Systems.Rounds
{
    /// <summary>
    /// The marks a round leaves that each machine keeps for itself, off the map: bullet holes, spent casings, blood
    /// decals, gibbed remains, blood splats and blast scorch. Taken away when the round stops and when the whole station
    /// is cleared for another map (<see cref="Tile.TileSubSystem.NotifyStationClearing"/>), so none reach the next
    /// round.
    /// </summary>
    public static class RoundMarks
    {
        public static void ClearLocal()
        {
            Combat.BulletHoleDecalSpawner.Clear();
            Combat.GunLitter.Clear();
            Health.BloodDecalSpawner.Clear();
            Health.GibRemains.ClearAll();
            Health.BloodSplats.Clear();
            StructuralDamage.BlastScorchSpawner.Clear();
        }
    }
}
