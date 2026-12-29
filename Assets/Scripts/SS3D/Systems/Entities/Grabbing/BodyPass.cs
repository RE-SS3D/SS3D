using UnityEngine;

namespace SS3D.Systems.Entities.Grabbing
{
    /// <summary>
    /// Server: two objects that pass through each other for a while. Someone thrown or slammed starts in the holder's arms, and
    /// their bones caught on them.
    /// </summary>
    internal sealed class BodyPass
    {
        private readonly Collider[] _one;
        private readonly Collider[] _other;

        public BodyPass(Component one, Component other)
        {
            _one = one.GetComponentsInChildren<Collider>();
            _other = other.GetComponentsInChildren<Collider>();
        }

        public void Begin() => Set(true);

        public void End() => Set(false);

        private void Set(bool pass)
        {
            foreach (Collider one in _one)
            {
                foreach (Collider other in _other)
                {
                    if (one != null && other != null)
                    {
                        Physics.IgnoreCollision(one, other, pass);
                    }
                }
            }
        }
    }
}
