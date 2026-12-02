using SS3D.Core.Debugging;
using SS3D.Core;
using SS3D.Logging;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using InputSubSystem = SS3D.Systems.Inputs.InputSubSystem;

namespace SS3D.Hacks
{
    public class ClientCanSeeContentOfAllContainers : MonoBehaviour
    {
        public void Start()
        {
            DebugTools.Get(DebugToolNames.ListContainerContents).Invoked += SeeContents;
        }

        private void OnDestroy()
        {
            DebugTools.Get(DebugToolNames.ListContainerContents).Invoked -= SeeContents;
        }

        [System.Diagnostics.CodeAnalysis.SuppressMessage("SS3D", "SS3D0003:Don't search the scene for objects", Justification = "Debug hack, not gameplay (TECH_DEBT 1.12).")]
        private void SeeContents()
        {
            Log.Debug(this, "Listing contents of all containers");
            AttachedContainer[] containers = FindObjectsOfType<AttachedContainer>();
            foreach (AttachedContainer container in containers)
            {
                IEnumerable<Item> items = container.Items;
                foreach (Item item in items)
                {
                    Log.Debug(this, "{item} in container {containerName} at position {position}",
                        Logs.Generic, item, container.name, container.gameObject.transform.position);
                }
            }
        }
    }

}

