namespace SS3D.Systems.Electricity
{
    /// <summary>
    /// An SMES's input and output switches and rates, which its panel holds (<c>SmesController</c>, in the machine
    /// interface assembly), for code that cannot see the panel: the admin inspector. No access check: the caller already
    /// checked who is asking.
    /// </summary>
    public interface ISmesControls
    {
        bool InputEnabled { get; }

        bool OutputEnabled { get; }

        float InputMaxKw { get; }

        float OutputMaxKw { get; }

        /// <summary>The most either rate can be set to, before the capacitor's grade.</summary>
        float RateLimitKw { get; }

        void ServerSetInputEnabled(bool on);

        void ServerSetOutputEnabled(bool on);

        void ServerSetInputMaxKw(float kw);

        void ServerSetOutputMaxKw(float kw);
    }
}
