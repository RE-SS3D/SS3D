namespace SS3D.Systems.Combat
{
    /// <summary>
    /// An item with no weapon profile of its own that hits differently while something is true of it (a lit welder burns).
    /// Asked at the click, on the server and on the swinging client, so it must answer from replicated state; and again on
    /// the server when the swing lands, if the item is still in the hand.
    /// </summary>
    public interface IMeleeProfileSource
    {
        /// <summary>False leaves the item swinging as <see cref="MeleeWeaponProfile.Improvised"/>.</summary>
        bool TryGetMeleeProfile(out MeleeWeaponProfile profile);

        /// <summary>Server: a swing begun with it landed while it was still in the hand.</summary>
        void ServerHitLanded();
    }
}
