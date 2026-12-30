using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural
{
    /// <summary>
    /// What a swing meets at its contact, asked anew until then (<see cref="ProceduralGameBody"/>): the server lands the blow at
    /// the contact too, and whoever was in reach at the click may have stepped out of it, or in. The hold there, the kick back
    /// and the body carried on past follow it; the arm keeps the click's target
    /// (<see cref="ProceduralCombatState.ActionTarget"/>). The default meets nothing.
    /// </summary>
    public readonly struct SwingContact
    {
        /// <summary>The swing meets something, the floor included.</summary>
        public readonly bool Meets;
        public readonly Vector3 Point;
        /// <summary>What it strikes, nothing for the floor.</summary>
        public readonly StruckKind Struck;

        public SwingContact(Vector3 point, StruckKind struck)
        {
            Meets = true;
            Point = point;
            Struck = struck;
        }
    }
}
