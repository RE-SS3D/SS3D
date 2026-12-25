using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Something the custodial locator points to (/tg/ <c>GLOB.janitor_devices</c>). It keeps itself in
    /// <c>SceneRegistry&lt;ICustodialTool&gt;</c> while it exists.
    /// </summary>
    public interface ICustodialTool
    {
        /// <summary>What it is and the state it is in, such as: Mop, wet.</summary>
        string LocatorName { get; }

        Vector3 LocatorPosition { get; }
    }
}
