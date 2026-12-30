using System;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Items;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The actions done with the held item itself (<see cref="HeldItemGestures"/>: drinking it, opening a can, smoking), and the
    /// clip an item does them with, in the game and in the viewer: its own once the action library holds one ("Interact Drink SodaCanBeepsSoda"), else the one its
    /// kind shares, the soda cans' or, for a cup its prefab says is drunk by the handle (<see cref="ItemHoldStyle.DrunkByHandle"/>), the mug's.
    /// </summary>
    internal static class ItemActionClips
    {
        private const string Mug = "Mug";

        /// <summary><paramref name="interaction"/>, an <see cref="InteractionAnimation"/> index, is done with the held item.</summary>
        internal static bool Plays(int interaction) => !InteractionAnimation.TouchesSomeone(interaction) && HeldItemGestures.TryGet(interaction, out _);

        /// <summary>Whether the item, a prefab or a spawned copy, is drunk from as the mug is.</summary>
        internal static bool ByHandle(GameObject item) => item.TryGetComponent(out ItemHoldStyle hold) && hold.DrunkByHandle;

        /// <summary>The clip the item uses unless it has its own.</summary>
        internal static string Shared(int interaction, GameObject item) => ByHandle(item)
            ? InteractionAnimation.ActionName(interaction) + " " + Mug
            : InteractionAnimation.ActionName(interaction);

        /// <summary>The name the item's own clip has in the action library.</summary>
        internal static string Own(int interaction, string item) => InteractionAnimation.ActionName(interaction) + " " + item;

        /// <summary>The clip an item plays, by its prefab's name (a spawned copy's name ends in "(Clone)").</summary>
        internal static string For(HumanoidActionLibrary library, int interaction, GameObject item)
        {
            const string clone = "(Clone)";
            string name = item.name;
            name = name.EndsWith(clone, StringComparison.Ordinal) ? name.Substring(0, name.Length - clone.Length).TrimEnd() : name;
            string own = Own(interaction, name);
            return library != null && library.TryGetClip(own, out _) ? own : Shared(interaction, item);
        }
    }
}
