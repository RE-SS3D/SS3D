using FishNet.Object.Synchronizing;
using SS3D.Core.Behaviours;
using SS3D.Systems.Examine;
using System.Collections.Generic;

namespace SS3D.Systems.Furniture.Disposal
{
    /// <summary>
    /// The handheld destination tagger (/tg/ <c>dest_tagger</c>): set to a destination in its window, then used on a
    /// <see cref="Parcel"/>.
    /// </summary>
    public sealed class DestinationTagger : NetworkActor, IExamineContentProvider
    {
        private readonly SyncVar<byte> _destination = new((byte)DisposalDestination.Disposals);

        public DisposalDestination Destination => (DisposalDestination)_destination.Value;

        public void ServerSetDestination(DisposalDestination destination)
        {
            if (destination != DisposalDestination.None && (int)destination < DisposalDestinations.Count)
            {
                _destination.Value = (byte)destination;
            }
        }

        void IExamineContentProvider.AppendSections(IExaminable examinable, List<ExamineSection> sections) =>
            sections?.Add(new ExamineSection(
                ExamineText.Get(DisposalExamineKeys.TaggerSet, DisposalExamineKeys.TaggerSetFallback,
                    DisposalDestinations.NameOf(Destination)), ExamineBand.Close));
    }
}
