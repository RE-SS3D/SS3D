using System;

namespace SS3D.Systems.Admin.Inspector
{
    /// <summary>
    /// Thrown by a kind's setter or action when the domain refuses: the engine answers the admin with
    /// <see cref="Exception.Message"/> ("Only 3 of 5 fit") instead of a generic failure, and logs nothing.
    /// </summary>
    public sealed class InspectRefusedException : Exception
    {
        public InspectRefusedException(string reason) : base(reason)
        {
        }
    }
}
