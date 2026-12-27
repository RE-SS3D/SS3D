namespace SS3D.Systems.Inventory.Items
{
    /// <summary>
    /// A part of an item that looks different while it runs, such as a lit lighter. The inventory icon is a picture of a copy of the
    /// item with its materials swapped, so a flame would come out as a solid white shape. A part whose icon follows its state keeps
    /// that state in a serialized field, which the copy gets too, and calls <see cref="ItemStateIcons.Show"/> as it changes.
    /// </summary>
    public interface IIconPose
    {
        /// <summary>Puts this copy as its icon shows it: at rest, with no flames or glow, unless the icon follows its state. The copy is thrown away after its picture.</summary>
        void PoseForIcon();
    }
}
