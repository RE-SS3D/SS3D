using System.Collections.Generic;
using FishNet.Object;
using FishNet.Object.Synchronizing;
using SS3D.Systems.Combat.Interactions;
using SS3D.Systems.Examine;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// Replicates a gun's loaded rounds (or an energy weapon's charges) to every observer for examine
    /// (examine.md §7: rounds in the loaded magazine, up close). The fire state itself stays on
    /// <see cref="RangedWeaponItemExtension"/>, which only the server and the holder track; this mirrors
    /// the one number examine needs. It also tells observers that a reload started, so they see the magazine go.
    /// It carries the gun's fire mode too (<see cref="Automatic"/>): the holder's client paces held fire by it, and it
    /// stays with the gun when it changes hands. Added by <c>RangedPrefabSetup.Configure</c>.
    /// </summary>
    [RequireComponent(typeof(RangedWeaponItemExtension))]
    public sealed class RangedWeaponRoundsReadout : NetworkBehaviour, IExamineContentProvider
    {
        private readonly SyncVar<int> _rounds = new(-1);
        private readonly SyncVar<bool> _automatic = new(false);

        private RangedWeaponItemExtension _weapon;

        /// <summary>The count the server last published, or -1 before the first publish (a fresh gun is full).</summary>
        public int PublishedRounds => _rounds.Value;

        /// <summary>The fire selector is on automatic. Only a gun whose profile has auto fire is ever set to it.</summary>
        public bool Automatic => _automatic.Value;

        /// <summary>Server: set the fire selector. A pure client or unspawned object ignores it.</summary>
        public bool ServerSetAutomatic(bool automatic)
        {
            if (NetworkObject == null || !NetworkObject.IsSpawned || !IsServerInitialized)
            {
                return false;
            }

            _automatic.Value = automatic;
            return true;
        }

        /// <summary>Server: publish the current count. A pure client or unspawned object ignores it.</summary>
        public void ServerPublish(int rounds)
        {
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized && _rounds.Value != rounds)
            {
                _rounds.Value = rounds;
            }
        }

        /// <summary>Server: a reload started, which only the server and the holder know. A pure client or unspawned object ignores it.</summary>
        public void ServerAnnounceReload()
        {
            if (NetworkObject != null && NetworkObject.IsSpawned && IsServerInitialized)
            {
                ObserversReloadStarted();
            }
        }

        [ObserversRpc]
        private void ObserversReloadStarted()
        {
            if (_weapon != null || TryGetComponent(out _weapon))
            {
                MagazineDrop.ShowReload(_weapon);
            }
        }

        public void AppendSections(IExaminable examinable, List<ExamineSection> sections)
        {
            if (_weapon == null && !TryGetComponent(out _weapon))
            {
                return;
            }

            // Before the first publish (fresh spawn) the gun is full.
            int rounds = _rounds.Value >= 0 ? _rounds.Value : _weapon.MagazineSize;
            string line = _weapon.Profile.VisualStyle == RangedVisualStyle.Flame
                ? ExamineText.GetAmount(ExamineWeaponKeys.Fuel, ExamineWeaponKeys.FuelFallback, ExamineText.IsLow(rounds, _weapon.MagazineSize), rounds)
                : Line(_weapon.Profile.VisualStyle != RangedVisualStyle.Ballistic, rounds, _weapon.MagazineSize);
            sections.Add(new ExamineSection(line, ExamineBand.Close));
            if (_weapon.Profile.HasAutoFire)
            {
                sections.Add(new ExamineSection(FireModeLine(_automatic.Value), ExamineBand.Close));
            }
        }

        public static string FireModeLine(bool automatic)
        {
            return automatic
                ? ExamineText.Get(ExamineWeaponKeys.FireAuto, ExamineWeaponKeys.FireAutoFallback)
                : ExamineText.Get(ExamineWeaponKeys.FireSemi, ExamineWeaponKeys.FireSemiFallback);
        }

        /// <summary>A gun's rounds or charge: a charge reads as low below a quarter, rounds only when there are none (examine.md §3).</summary>
        public static string Line(bool energy, int rounds, int magazineSize)
        {
            if (rounds <= 0)
            {
                return energy
                    ? ExamineText.Get(ExamineWeaponKeys.ChargeEmpty, ExamineWeaponKeys.ChargeEmptyFallback)
                    : ExamineText.Get(ExamineWeaponKeys.RoundsEmpty, ExamineWeaponKeys.RoundsEmptyFallback);
            }

            return energy
                ? ExamineText.GetAmount(ExamineWeaponKeys.Charge, ExamineWeaponKeys.ChargeFallback, ExamineText.IsLow(rounds, magazineSize), rounds)
                : ExamineText.Get(ExamineWeaponKeys.Rounds, ExamineWeaponKeys.RoundsFallback, rounds);
        }
    }
}
