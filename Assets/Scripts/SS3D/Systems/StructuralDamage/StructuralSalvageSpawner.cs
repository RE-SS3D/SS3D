using System;
using System.Collections.Generic;
using SS3D.Core;
using SS3D.Systems.Assembly;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.StructuralDamage
{
    /// <summary>
    /// Spawns salvage items and handles /tg/station wall-to-girder downgrades when structural tiles break,
    /// enforcing per-blast entity caps and skipping surface-snapping/logging during bulk blast demolition.
    /// </summary>
    public sealed class StructuralSalvageSpawner
    {
        /// <summary>
        /// Maximum salvage items spawned across a single blast demolition wave so large explosions
        /// do not flood the server with networked item Rigidbodies. Non-blast destruction is uncapped.
        /// </summary>
        public const int MaxBlastSalvageSpawns = 24;

        private readonly List<StructuralSalvageDrop> _drops = new(3);
        private readonly Func<string, int, Vector3, float, bool, bool, bool> _spawnOverride;
        private int _blastSalvageSpawned;

        public StructuralSalvageSpawner(Func<string, int, Vector3, float, bool, bool, bool> spawnOverride = null)
        {
            _spawnOverride = spawnOverride;
        }

        public void ResetBlastBudget() => _blastSalvageSpawned = 0;

        /// <summary>
        /// /tg/station wall destruction: non-devastating hits strip a steel wall down to a
        /// <see cref="AssemblyNames.Girder"/> and drop its plating salvage. Devastating blasts obliterate the girder too.
        /// </summary>
        public bool TryDowngradeWallToGirder(
            IConstructionService construction,
            PlacedTileObject placed,
            TileObjectSo so,
            Vector3 world,
            Vector3 dropPosition,
            float dropYaw,
            Vector3 breakPoint,
            StructuralMaterial material,
            StructuralDamageSource source,
            float force,
            bool hasSurvivingPlenum)
        {
            if (construction == null || !StructuralSalvageRules.ShouldDowngradeWallToGirder(so, source, force))
                return false;

            if (source == StructuralDamageSource.Blast && !hasSurvivingPlenum)
                return false;

            if (!SubSystems.TryGet(out TileSubSystem tiles) || !tiles.IsServerInitialized
                || tiles.GetAsset(AssemblyNames.Girder) is not TileObjectSo girderSo)
            {
                return false;
            }

            PlaceResult result = construction.TryPlaceTile(girderSo, world, placed.Direction, replaceExisting: true,
                skipBuildCheck: true);
            if (!result.Success)
                return false;

            SpawnWallDowngrade(so, dropPosition, dropYaw, source, force, hasSurvivingPlenum);
            tiles.ServerNotifyStructuralImpact(breakPoint, Vector3.zero, material, StructuralImpactCues.Break(source));
            return true;
        }

        public void SpawnDestroyed(TileObjectSo so, Vector3 dropPosition, float dropYaw,
            StructuralDamageSource source, float force, bool hasSurvivingPlenum)
        {
            if (so == null || !CanSpawn(source, hasSurvivingPlenum))
                return;

            _drops.Clear();
            if (!StructuralSalvageRules.TryGetDrops(so, source, force, _drops))
                return;

            SpawnDrops(dropPosition, dropYaw, source);
        }

        public void SpawnGlassBreak(TileObjectSo so, Vector3 dropPosition, float dropYaw,
            StructuralDamageSource source, float force, bool hasSurvivingPlenum)
        {
            if (so == null || !CanSpawn(source, hasSurvivingPlenum))
                return;

            _drops.Clear();
            if (!StructuralSalvageRules.TryGetGlassBreakDrops(so, source, force, _drops))
                return;

            SpawnDrops(dropPosition, dropYaw, source);
        }

        private void SpawnWallDowngrade(TileObjectSo so, Vector3 dropPosition, float dropYaw,
            StructuralDamageSource source, float force, bool hasSurvivingPlenum)
        {
            if (so == null || !CanSpawn(source, hasSurvivingPlenum))
                return;

            _drops.Clear();
            if (!StructuralSalvageRules.TryGetWallDowngradeDrops(so, source, force, _drops))
                return;

            SpawnDrops(dropPosition, dropYaw, source);
        }

        private bool CanSpawn(StructuralDamageSource source, bool hasSurvivingPlenum)
        {
            if (source == StructuralDamageSource.Blast)
            {
                if (_blastSalvageSpawned >= MaxBlastSalvageSpawns || !hasSurvivingPlenum)
                    return false;
            }

            if (_spawnOverride != null)
                return true;

            return SubSystems.TryGet(out ItemSubSystem items) && items.IsServerInitialized;
        }

        private void SpawnDrops(Vector3 dropPosition, float dropYaw, StructuralDamageSource source)
        {
            bool isBlast = source == StructuralDamageSource.Blast;
            for (int i = 0; i < _drops.Count; i++)
            {
                if (isBlast && _blastSalvageSpawned >= MaxBlastSalvageSpawns)
                    break;

                StructuralSalvageDrop drop = _drops[i];
                bool spawned = _spawnOverride != null
                    ? _spawnOverride(drop.AssetName, drop.Count, dropPosition, dropYaw, !isBlast, !isBlast)
                    : AssemblyItemSpawner.SpawnDropped(
                        drop.AssetName,
                        drop.Count,
                        dropPosition,
                        dropYaw,
                        isLogged: !isBlast,
                        snapToSurface: !isBlast) != null;
                if (isBlast && spawned)
                    _blastSalvageSpawned++;
            }
        }
    }
}
