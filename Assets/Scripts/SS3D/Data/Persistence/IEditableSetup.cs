namespace SS3D.Data.Persistence
{
    /// <summary>
    /// A setup component the map editor's Select tool can show and change in its Settings panel, for objects whose own
    /// interface is out of reach while the editor is open (Documents/architecture/2026-11_object-setup-persistence.md
    /// Q1: "objects with no in-world interface get editor fields"). The panel shows the fields of
    /// <see cref="DescribeSetup"/> marked <see cref="SetupFieldAttribute"/>; an edit runs on the server inside the editor's
    /// setup tracker, so it is an undo step and saves with the map like any other setup change.
    /// </summary>
    public interface IEditableSetup : IPersistentSetup
    {
        /// <summary>The panel's heading for this component's fields, such as "Vent" or "Airlock".</summary>
        string SetupTitle { get; }

        /// <summary>
        /// The current setup with every field filled in, defaults included: the object <see cref="IPersistentSetup.CaptureSetup"/>
        /// serialises, which may be <c>null</c> at the default and so can't feed the panel. Server only.
        /// </summary>
        object DescribeSetup();

        /// <summary>Whether the panel shows <paramref name="field"/> on this object (a digital valve has no target).</summary>
        bool ShowsSetupField(string field);

        /// <summary>Server: applies an edited <see cref="DescribeSetup"/> object, as the object's own interface would.</summary>
        void ApplyEditedSetup(object setup);
    }
}
