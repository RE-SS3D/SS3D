namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// A part of an item that looks different while it runs, such as a lit lighter. The inventory icon is a picture of a copy of the
    /// item as it is when first shown, with its materials swapped, so a flame would come out as a solid white shape.
    /// </summary>
    public interface IIconPose
    {
        /// <summary>Puts this copy as it looks at rest: no flames or glow, lids shut. The copy is thrown away after its picture.</summary>
        void PoseForIcon();
    }
}
