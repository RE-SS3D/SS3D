namespace SS3D.Systems.Substances
{
    /// <summary>
    /// Server: a container's open <see cref="SubstanceContainer.BatchPut"/> scopes. While one is, its working list is the
    /// truth: puts and takes keep the heat in step but wait to sync, report the change and react until the last scope closes.
    /// It keeps the nesting depth and what happened inside; the container does the syncing.
    /// </summary>
    internal sealed class PutBatch
    {
        private int _depth;
        private bool _changed;
        private bool _put;

        /// <summary>A scope is open: the working list is ahead of the synced one.</summary>
        public bool IsOpen => _depth > 0;

        /// <summary>Opens a scope. Returns true when it is the outermost.</summary>
        public bool Open() => _depth++ == 0;

        /// <summary>Something left the mix inside the scope.</summary>
        public void MarkTaken() => _changed = true;

        /// <summary>Something arrived inside the scope: the mix reacts once the last scope closes.</summary>
        public void MarkPut()
        {
            _changed = true;
            _put = true;
        }

        /// <summary>
        /// Closes a scope. Returns true when it was the last, with whether the mix changed and whether anything arrived;
        /// then it starts clean.
        /// </summary>
        public bool Close(out bool changed, out bool put)
        {
            changed = false;
            put = false;
            if (_depth <= 0)
            {
                return false;
            }

            _depth--;
            if (_depth > 0)
            {
                return false;
            }

            changed = _changed;
            put = _put;
            _changed = false;
            _put = false;
            return true;
        }
    }
}
