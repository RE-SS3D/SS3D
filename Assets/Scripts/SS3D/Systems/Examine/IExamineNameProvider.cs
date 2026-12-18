namespace SS3D.Systems.Examine
{
    /// <summary>
    /// Renames an examinable whose one <see cref="ExamineData"/> stands for several things, such as a loose disposal
    /// piece. Read by <see cref="ExamineContentResolver"/> for the hover label and the panel's title.
    /// </summary>
    public interface IExamineNameProvider
    {
        string ExamineName(string name);
    }
}
