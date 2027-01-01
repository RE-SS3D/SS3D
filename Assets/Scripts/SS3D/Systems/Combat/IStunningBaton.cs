using FishNet.Object;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Combat
{
    /// <summary>
    /// A baton that Help intent's click stuns with (combat.md §5, /tg/ <c>/obj/item/melee/baton</c>):
    /// <see cref="Interactions.BatonStunInteraction"/> asks it what a stun does and when it may.
    /// </summary>
    public interface IStunningBaton
    {
        Item Item { get; }

        NetworkObject NetworkObject { get; }

        /// <summary>Ready to stun (/tg/ <c>active</c>): switched on, or extended.</summary>
        bool IsOn { get; }

        /// <summary>Server: the last stun's cooldown is still running.</summary>
        bool IsRecharging { get; }

        /// <summary>The line that tells the one who tried that it is recharging (/tg/ <c>wait_desc</c>), or null for none.</summary>
        string RechargingKey { get; }

        /// <summary>What a stun lands: its stamina drain and its knockdown.</summary>
        MeleeWeaponProfile StunProfile { get; }

        /// <summary>Server: stuns with it, as <paramref name="stun"/> says. What it returns has no knockdown when it didn't.</summary>
        MeleeWeaponProfile ServerStun(MeleeWeaponProfile stun, GameObject attacker, GameObject target);
    }
}
