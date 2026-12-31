using System;
using SS3D.Systems.Entities.Humanoid.Body;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>One action to capture: its clip (and return segment), length, timing mark and the controller's blend times.</summary>
    internal readonly struct ViewerCaptureSpec
    {
        /// <summary>The Animator state, and the name its action is captured under.</summary>
        public readonly string StateName;
        /// <summary>The action's length: the clip's, or the clip's into its return and the return's.</summary>
        public readonly float Length;
        /// <summary>The timing mark's name, or null for none.</summary>
        public readonly string MarkName;
        public readonly float Mark;
        public readonly float BlendIn;
        /// <summary>Action time at which the body starts blending back to its stance.</summary>
        public readonly float BlendOutStart;
        public readonly float BlendOut;
        public readonly ActionBodyPart Part;
        /// <summary>The clip state's own length, seconds.</summary>
        public readonly float ClipLength;
        /// <summary>The return segment's state (a reach that lowers the arm on its own take), or null.</summary>
        public readonly string ReturnStateName;
        public readonly float ReturnLength;
        /// <summary>Action time at which the controller starts its crossfade into the return.</summary>
        public readonly float ReturnStart;
        public readonly float ReturnBlend;
        /// <summary>Timing marks beside the main one (the reload's), each a key.</summary>
        public readonly ActionMark[] ExtraMarks;

        private ViewerCaptureSpec(string stateName, float length, string markName, float mark, float blendIn, float blendOutStart, float blendOut,
            ActionBodyPart part, float clipLength, string returnStateName, float returnLength, float returnStart, float returnBlend,
            ActionMark[] extraMarks = null)
        {
            ExtraMarks = extraMarks ?? Array.Empty<ActionMark>();
            StateName = stateName;
            Length = length;
            MarkName = markName;
            Mark = mark;
            BlendIn = blendIn;
            BlendOutStart = blendOutStart;
            BlendOut = blendOut;
            Part = part;
            ClipLength = clipLength;
            ReturnStateName = returnStateName;
            ReturnLength = returnLength;
            ReturnStart = returnStart;
            ReturnBlend = returnBlend;
        }

        /// <summary>An Upper Body clip on its own, leaving at <paramref name="exitTime"/> (normalized) over <paramref name="blendOut"/>.</summary>
        public static ViewerCaptureSpec Plain(string stateName, float length, string markName, float mark, float blendIn, float exitTime, float blendOut,
            ActionMark[] extraMarks = null)
        {
            return new ViewerCaptureSpec(stateName, length, markName, mark, blendIn, exitTime * length, blendOut, ActionBodyPart.UpperBody, length, null,
                0f, 0f, 0f, extraMarks);
        }

        /// <summary>A Base Layer clip over the whole body, leaving at <paramref name="exitTime"/> (normalized) over <paramref name="blendOut"/>.</summary>
        public static ViewerCaptureSpec Whole(string stateName, float length, float blendIn, float exitTime, float blendOut)
        {
            return new ViewerCaptureSpec(stateName, length, null, 0f, blendIn, exitTime * length, blendOut, ActionBodyPart.WholeBody, length, null, 0f, 0f, 0f);
        }

        /// <summary>
        /// An interaction as the controller plays it. A reach: on the Upper Body, through its return segment if it has one,
        /// blending out as the orchestrator fades the layer in Peaceful (from its play time, over a third of a second). A
        /// floor bend: on the Base Layer, leaving at its exit time. A held loop: one cycle, in and out over the kneel blend.
        /// </summary>
        public static ViewerCaptureSpec Interaction(InteractionAnimation.Clip clip)
        {
            float length = clip.LengthSeconds;
            string mark = clip.WaitsForContact ? HumanoidAction.ContactMark : null;
            if (clip.Loop)
            {
                return new ViewerCaptureSpec(clip.StateName, length, null, 0f, InteractionAnimation.KneelBlendSeconds, length,
                    InteractionAnimation.KneelBlendSeconds, ActionBodyPart.Loop, length, null, 0f, 0f, 0f);
            }

            if (clip.FullBody)
            {
                return new ViewerCaptureSpec(clip.StateName, length, mark, clip.ContactSeconds, InteractionAnimation.EntrySeconds,
                    InteractionAnimation.ExitTime * length, InteractionAnimation.ExitSeconds, ActionBodyPart.WholeBody, length, null, 0f, 0f, 0f);
            }

            float returnStart = clip.HasReturn ? length - InteractionAnimation.ReturnBlendSeconds : length;
            float total = clip.HasReturn ? returnStart + clip.ReturnSeconds : length;
            return new ViewerCaptureSpec(clip.StateName, total, mark, clip.ContactSeconds, InteractionAnimation.EntrySeconds,
                Mathf.Min(clip.PlaySeconds, total), InteractionAnimation.LayerFadeOutSeconds, ActionBodyPart.UpperBody, length,
                clip.HasReturn ? clip.ReturnStateName : null, clip.ReturnSeconds, returnStart, InteractionAnimation.ReturnBlendSeconds);
        }
    }
}
