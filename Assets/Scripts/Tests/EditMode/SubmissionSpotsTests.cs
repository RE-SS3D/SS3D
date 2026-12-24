using NUnit.Framework;
using SS3D.Systems.Tile.Validation;
using UnityEngine;

namespace SS3D.Tests.EditMode
{
    /// <summary>The spot list Tools/maps/applymap.py writes into a merged map, read back as Map Check warnings.</summary>
    public sealed class SubmissionSpotsTests
    {
        // The payload as applymap.py writes it (markers()).
        private const string Payload = "{\"spots\":[{\"title\":\"Spot 1: Medbay, at 12, -40\",\"body\":\"Yours: Firelock.\","
            + "\"hasCell\":true,\"x\":12,\"z\":-40},{\"title\":\"Spot 2: the room \\\"Bar\\\"\",\"body\":\"Now: Bar.\",\"hasCell\":false}]}";

        [Test]
        public void EachSpot_IsAWarningAtItsCell()
        {
            MapValidationReport report = new();
            SubmissionSpots.Add(report, Payload);

            Assert.AreEqual(2, report.Issues.Count);
            Assert.IsTrue(report.CanStart, "spots never block a round");
            MapValidationIssue first = report.Issues[0];
            Assert.AreEqual(SubmissionSpots.Category, first.Category);
            Assert.IsTrue(first.HasPosition);
            Assert.AreEqual(new Vector3(12f, 0f, -40f), first.Position);
            StringAssert.Contains("Yours: Firelock.", first.Body);
            Assert.IsFalse(report.Issues[1].HasPosition);
        }

        [Test]
        public void NoChunkOrABrokenOne_AddsNothing()
        {
            MapValidationReport report = new();
            SubmissionSpots.Add(report, null);
            SubmissionSpots.Add(report, "{not json");
            Assert.IsEmpty(report.Issues);
        }
    }
}
