using UnityEngine;

namespace SS3D.Systems.Interactions
{
    /// <summary>
    /// Owner: the hand actions in flight, mirroring the server's one pending action (revised Decision 15). A click while one
    /// reaches is dropped, except that a replaceable one (moving items about the body) takes the next, which the server
    /// lands at once before starting it.
    /// </summary>
    internal sealed class OwnerActionGate
    {
        private float _until = float.NegativeInfinity;
        private bool _replaceable;

        /// <summary>False when another action is in flight and this one may not replace it.</summary>
        public bool TryBegin(float seconds, bool replaceable)
        {
            if (Time.time < _until && !(replaceable && _replaceable))
            {
                return false;
            }

            _until = Time.time + seconds;
            _replaceable = replaceable;
            return true;
        }
    }
}
