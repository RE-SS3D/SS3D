using System;
using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// The actions done with the held item itself, drinking it and opening a can, and the clip an item does them with, in the
    /// game and in the viewer: its own once the action library holds one ("Interact Drink SodaCanBeepsSoda"), else the one its
    /// kind shares, the soda cans' or the mug's.
    /// </summary>
    internal static class ItemActionClips
    {
        internal const string Mug = "Mug";

        // Held by the handle, so drunk from as the mug is, whatever they are called.
        private static readonly string[] Mugs = { Mug, "CaffeLatte", "DukePurpleTea", "HotCocoa" };

        /// <summary><paramref name="interaction"/>, an <see cref="InteractionAnimation"/> index, is done with the held item.</summary>
        internal static bool Plays(int interaction) => interaction == InteractionAnimation.Drink || interaction == InteractionAnimation.OpenCan;

        /// <summary>The clip the item uses unless it has its own.</summary>
        internal static string Shared(int interaction, string item) => Array.Exists(Mugs, mug => item.StartsWith(mug, StringComparison.Ordinal))
            ? InteractionAnimation.ActionName(interaction) + " " + Mug
            : InteractionAnimation.ActionName(interaction);

        /// <summary>The name the item's own clip has in the action library.</summary>
        internal static string Own(int interaction, string item) => InteractionAnimation.ActionName(interaction) + " " + item;

        /// <summary>The clip an item plays, by its prefab's name (a spawned copy's name ends in "(Clone)").</summary>
        internal static string For(HumanoidActionLibrary library, int interaction, string item)
        {
            const string clone = "(Clone)";
            string name = item.EndsWith(clone, StringComparison.Ordinal) ? item.Substring(0, item.Length - clone.Length).TrimEnd() : item;
            string own = Own(interaction, name);
            return library != null && library.TryGetClip(own, out _) ? own : Shared(interaction, name);
        }
    }
}
