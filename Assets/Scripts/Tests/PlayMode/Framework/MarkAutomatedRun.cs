using System;
using NUnit.Framework;
using SS3D.Application;

/// <summary>
/// Marks every PlayMode test as an <see cref="AutomatedRun"/>: no paid calls to the station AI's service and no spoken
/// announcements. Outside any namespace, so that it holds for the whole assembly.
/// </summary>
[SetUpFixture]
public sealed class MarkAutomatedRun
{
    [OneTimeSetUp]
    public void Mark() => Environment.SetEnvironmentVariable(AutomatedRun.Variable, "1");

    [OneTimeTearDown]
    public void Unmark() => Environment.SetEnvironmentVariable(AutomatedRun.Variable, null);
}
