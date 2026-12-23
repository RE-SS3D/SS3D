using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Comms
{
    /// <summary>
    /// A radio that is part of the body, for robots and the AI (comms.md §6): it has these channels with no headset.
    /// </summary>
    public class BuiltInRadio : MonoBehaviour
    {
        [SerializeField]
        private List<CommsChannel> _channels = new();

        public bool Carries(CommsChannel channel) => channel != null && _channels.Contains(channel);
    }
}
