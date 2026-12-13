using SS3D.Systems.Entities.Humanoid.Body;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// What COPY took in the Item holds mode, for PASTE to put on another item (or this one again): on the Item grip tab the
    /// open hold of the item (its carry grips and style, a throw grip, its point grip or its combat grips), on the Hand pose
    /// tab the hand pose of the open hold (the hold style's for the carry hold, else the item's fingers in that hold).
    /// </summary>
    internal sealed class ViewerHoldClip
    {
        private ViewerHoldClip()
        {
        }

        /// <summary>The tab it was copied from, which is the tab it pastes on.</summary>
        internal ViewerHoldTab Tab { get; private set; }

        /// <summary>The hold a grip was copied from (a grip pastes into the same kind of hold).</summary>
        internal ViewerHoldContext Context { get; private set; }

        /// <summary>The item's state when it was copied (a grip clip).</summary>
        internal ViewerHoldState State { get; private set; }

        /// <summary>The copied hand pose (a pose clip).</summary>
        internal HoldGuide.Pose Pose { get; private set; }

        /// <summary>The clip is the bones an item sets in a hold (its fingers and wrist turn, or in carry its arm too), not a hold style's whole pose.</summary>
        internal bool Fingers { get; private set; }

        /// <summary>The hold the copied fingers were in (a fingers clip).</summary>
        internal HeldItemSituation Situation { get; private set; }

        /// <summary>What it is, for the panel: "CROWBAR · CARRY GRIP".</summary>
        internal string Label { get; private set; }

        internal static ViewerHoldClip OfGrip(ViewerHoldState state, ViewerHoldContext context, string item) => new()
        {
            Tab = ViewerHoldTab.Grip,
            Context = context,
            State = state,
            Label = $"{item.ToUpperInvariant()} · {ContextName(context)}",
        };

        internal static ViewerHoldClip OfPose(HoldGuide.Pose pose, string style) => new()
        {
            Tab = ViewerHoldTab.Pose,
            Pose = pose,
            Label = $"{style.ToUpperInvariant()} · HAND POSE",
        };

        internal static ViewerHoldClip OfFingers(HoldGuide.Pose pose, HeldItemSituation situation, string item) => new()
        {
            Tab = ViewerHoldTab.Pose,
            Fingers = true,
            Situation = situation,
            Pose = pose,
            Label = $"{item.ToUpperInvariant()} · {SituationText(situation)} HAND POSE",
        };

        /// <summary>The name of a hold, in caps.</summary>
        internal static string ContextName(ViewerHoldContext context) => context switch
        {
            ViewerHoldContext.Throw => "THROW GRIP · ABOVE",
            ViewerHoldContext.ThrowUnder => "THROW GRIP · BELOW",
            ViewerHoldContext.Point => "POINT GRIP",
            ViewerHoldContext.Combat => "COMBAT GRIP",
            _ => "CARRY GRIP",
        };

        /// <summary>The name of a situation, in caps.</summary>
        internal static string SituationText(HeldItemSituation situation) => situation switch
        {
            HeldItemSituation.ThrowOver => "THROW ABOVE",
            HeldItemSituation.ThrowUnder => "THROW BELOW",
            HeldItemSituation.Point => "POINT",
            HeldItemSituation.Carry => "CARRY",
            _ => "COMBAT",
        };
    }
}
