namespace SS3D.Systems.Health
{
    /// <summary>
    /// Per-tick deltas on organ function and systemic pools from downstream systems (virology, chemistry, stamina overdraw).
    /// </summary>
    public interface IHealthEffectModifier
    {
        /// <summary>The liver clears no toxin while this is true (plasma in the blood).</summary>
        bool StopsToxinRecovery => false;

        /// <summary>How drunk it makes the body, on /tg/'s scale (<see cref="Drunkenness"/>).</summary>
        float Drunk => 0f;

        /// <summary>How hard it makes the body trip, 0–1 (<see cref="Tripping"/>).</summary>
        float Trip => 0f;

        /// <summary>The body is out cold from it, with nothing wrong with its brain.</summary>
        bool PassedOut => false;

        /// <summary>A critical body's heart and brain don't fail while this is true (epinephrine). A stopped heart still kills.</summary>
        bool HoldsCritical => false;

        /// <summary>Pain is dulled: hits bring less shock, and the patient's own warnings of shock and bleeding are gone (morphine).</summary>
        bool DullsPain => false;

        /// <summary>What its last <see cref="ApplyTick"/> did to the zones and the brain, for the controller to apply.</summary>
        BodyChange Change => default;

        void ApplyTick(ref SystemicPools pools, OrganState[] organs);
    }
}
