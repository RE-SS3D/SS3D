using SS3D.Data;
using SS3D.Data.Generated;
using UnityEngine;

namespace SS3D.Interactions
{
    /// <summary>
    /// Resolves interaction menu sprites from the InteractionIcons asset database.
    /// </summary>
    public static class InteractionIconLookup
    {
        public static Sprite Clean => Get(InteractionIcons.Clean);
        public static Sprite Configure => Get(InteractionIcons.Configure);
        public static Sprite Construct => Get(InteractionIcons.Construct);
        public static Sprite ContainerStore => Get(InteractionIcons.ContainerStore);
        public static Sprite Crafting => Get(InteractionIcons.Crafting);
        public static Sprite Deconstruct => Get(InteractionIcons.Deconstruct);
        public static Sprite Discard => Get(InteractionIcons.Discard);
        public static Sprite Dispose => Get(InteractionIcons.Dispose);
        public static Sprite Examine => Get(InteractionIcons.Examine);
        public static Sprite Expand => Get(InteractionIcons.Expand);
        public static Sprite Fill => Get(InteractionIcons.Fill);
        public static Sprite Grab => Get(InteractionIcons.Grab);
        public static Sprite Honk => Get(InteractionIcons.Honk);
        public static Sprite MachineInterface => Get(InteractionIcons.Power);
        public static Sprite Music => Get(InteractionIcons.Honk);
        public static Sprite Open => Get(InteractionIcons.Open);
        public static Sprite Power => Get(InteractionIcons.Power);
        public static Sprite Recycle => Get(InteractionIcons.Recycle);
        public static Sprite Reinforce => Get(InteractionIcons.Reinforce);
        public static Sprite Return => Get(InteractionIcons.Return);
        public static Sprite Search => Get(InteractionIcons.Search);
        public static Sprite Sit => Get(InteractionIcons.Sit);
        public static Sprite Take => Get(InteractionIcons.Take);
        public static Sprite Transfer => Get(InteractionIcons.Take);
        public static Sprite Wrench => Get(InteractionIcons.Fix);

        public static Sprite Get(string iconId)
        {
            return Assets.Get<Sprite>(AssetDatabases.InteractionIcons, iconId);
        }
    }
}
