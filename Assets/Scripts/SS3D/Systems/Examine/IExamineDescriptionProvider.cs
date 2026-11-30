namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Rewords an examinable's description when it is examined, for objects whose description depends on their
    /// state (a supply crate names its style). Put it on the same GameObject as the examinable. The static
    /// description from its <see cref="ExamineData"/> stays the fallback, and audits still require one.
    /// </summary>
    public interface IExamineDescriptionProvider
    {
        /// <summary>The description to show. <paramref name="staticDescription"/> is the localized one from the data.</summary>
        string Describe(string staticDescription);
    }
}
