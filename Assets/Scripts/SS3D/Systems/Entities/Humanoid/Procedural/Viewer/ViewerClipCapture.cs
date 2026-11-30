using System;
using System.Collections.Generic;
using SS3D.Systems.Entities.Data;
using UnityEngine;

namespace SS3D.Systems.Entities.Humanoid.Procedural.Viewer
{
    /// <summary>
    /// What the captures from the twin share: sampling its clips into an action with as few keys as keep it on the clip,
    /// and saving the libraries they write.
    /// </summary>
    public sealed class ViewerClipCapture
    {
        /// <summary>How far the keys may let the hands and the weapon's far end stray from the clip, metres.</summary>
        public const float ActionKeyTolerance = 0.02f;

        internal const float ActionSampleRate = 60f;

        private readonly ProceduralAnimationViewer _viewer;

        internal ViewerClipCapture(ProceduralAnimationViewer viewer)
        {
            _viewer = viewer;
        }

        internal HumanoidAction CaptureAction(ViewerCaptureSpec spec, Transform hips, Func<ProceduralRig, Vector3> tip, out int keyCount, out float worst,
            out Vector3 contactHand)
        {
            float length = spec.Length;
            float mark = spec.Mark;
            bool hasMark = spec.MarkName != null;
            // Every timing mark is a sample and a key: the main one, and any others (the reload's).
            List<float> markTimes = new();
            if (hasMark)
            {
                markTimes.Add(mark);
            }

            foreach (ActionMark extra in spec.ExtraMarks)
            {
                markTimes.Add(extra.Time);
            }

            List<float> times = new();
            for (int i = 0; i / ActionSampleRate < length; i++)
            {
                float t = i / ActionSampleRate;
                if (!markTimes.Exists(m => Mathf.Abs(t - m) <= 0.5f / ActionSampleRate))
                {
                    times.Add(t);
                }
            }

            times.AddRange(markTimes);
            times.Add(length);
            times.Sort();
            int markIndex = hasMark ? times.IndexOf(mark) : -1;
            int[] forced = markTimes.ConvertAll(m => times.IndexOf(m)).ToArray();

            // Each moment of the clip on the twin: an Upper Body clip at full weight (Peaceful keeps it at zero) over its
            // standing legs, a whole-body clip on the Base Layer with the Upper Body at zero.
            List<HumanoidKeyPose> samples = new();
            _viewer.Twin.Animator.SetLayerWeight(ViewerTwin.UpperBodyLayer, spec.Part == ActionBodyPart.UpperBody ? 1f : 0f);
            foreach (float t in times)
            {
                samples.Add(SampleTwin(spec, t, hips));
            }

            // Where the samples put both hands and the item's tip (and the feet and head), posed on the procedural rig (the same skeleton).
            bool wholeBody = spec.Part != ActionBodyPart.UpperBody;
            bool leftFinger = spec.ExtraMarks.Length > 0;
            ProceduralRig rig = _viewer.ProceduralAnimator.Rig;
            Vector3[][] reference = new Vector3[samples.Count][];
            contactHand = Vector3.zero;
            for (int i = 0; i < samples.Count; i++)
            {
                rig.ApplyPose(samples[i]);
                reference[i] = TrackedPoints(rig, tip, wholeBody, leftFinger);
                if (i == markIndex && rig.HoldRight != null)
                {
                    contactHand = rig.ToRootSpace(rig.HoldRight.position);
                }
            }

            int[] map = rig.BoneMap(samples[0].BoneNames);
            Quaternion[] scratch = new Quaternion[samples[0].BoneCount];
            bool cyclic = spec.Part == ActionBodyPart.Loop;
            List<int> keys = ActionKeyPicker.Pick(samples.Count, forced, ActionKeyTolerance, keyIndices =>
            {
                ActionCurve curve = new(Select(times, keyIndices), Select(samples, keyIndices), cyclic);
                float[] misses = new float[samples.Count];
                for (int i = 0; i < samples.Count; i++)
                {
                    curve.Evaluate(times[i], scratch, out Vector3 hipsPosition, out Quaternion hipsRotation);
                    rig.ApplyRotations(map, scratch, hipsPosition, hipsRotation);
                    Vector3[] points = TrackedPoints(rig, tip, wholeBody, leftFinger);
                    for (int p = 0; p < points.Length; p++)
                    {
                        misses[i] = Mathf.Max(misses[i], Vector3.Distance(points[p], reference[i][p]));
                    }
                }

                return misses;
            }, out worst);

            keyCount = keys.Count;
            List<ActionMark> marks = new(spec.ExtraMarks);
            if (hasMark)
            {
                marks.Insert(0, new ActionMark(spec.MarkName, mark));
            }

            return HumanoidAction.FromPoses(spec.ActionName, length, spec.Part, spec.BlendIn, spec.BlendOutStart,
                spec.BlendOut, marks, Select(times, keys), Select(samples, keys));
        }

        /// <summary>
        /// The twin's pose at <paramref name="time"/> into the spec's action: its clip, then (for a reach with a return segment)
        /// the crossfade into the return and the return itself, as the controller chains them.
        /// </summary>
        private HumanoidKeyPose SampleTwin(ViewerCaptureSpec spec, float time, Transform hips)
        {
            int layer = spec.Layer >= 0 ? spec.Layer : spec.Part == ActionBodyPart.UpperBody ? ViewerTwin.UpperBodyLayer : 0;
            if (spec.ReturnStateName != null && time >= spec.ReturnStart)
            {
                HumanoidKeyPose back = PoseTwinAt(spec.ReturnStateName, layer, (time - spec.ReturnStart) / spec.ReturnLength, false, hips);
                float blend = (time - spec.ReturnStart) / Mathf.Max(0.001f, spec.ReturnBlend);
                if (blend >= 1f)
                {
                    return back;
                }

                HumanoidKeyPose clip = PoseTwinAt(spec.StateName, layer, time / spec.ClipLength, false, hips);
                return HumanoidKeyPose.Blend(spec.StateName, clip, back, blend);
            }

            return PoseTwinAt(spec.StateName, layer, time / spec.ClipLength, spec.Part == ActionBodyPart.Loop, hips);
        }

        /// <summary>The twin held at <paramref name="normalizedTime"/> of a state (wrapped for a loop), captured.</summary>
        private HumanoidKeyPose PoseTwinAt(string stateName, int layer, float normalizedTime, bool loop, Transform hips)
        {
            float time = loop ? Mathf.Repeat(normalizedTime, 1f) : Mathf.Clamp(normalizedTime, 0f, 0.9999f);
            _viewer.Twin.Animator.Play(Animator.StringToHash(stateName), layer, time);
            _viewer.Twin.Animator.Update(0f);
            return HumanoidKeyPose.Capture(stateName, _viewer.Twin.Body.transform, hips);
        }

        /// <summary>
        /// Both hands and the item's tip (in the right hand) in the rig's root space; for a whole-body clip both feet and the head
        /// too, and with <paramref name="leftFinger"/> the left middle finger's last joint (the left hand's turn, for the reload's magazine).
        /// </summary>
        private static Vector3[] TrackedPoints(ProceduralRig rig, Func<ProceduralRig, Vector3> tip, bool wholeBody = false, bool leftFinger = false)
        {
            if (leftFinger)
            {
                return new[]
                {
                    rig.ToRootSpace(rig.ArmLeft.End.position),
                    rig.ToRootSpace(rig.ArmRight.End.position),
                    rig.ToRootSpace(tip(rig)),
                    rig.ToRootSpace(MiddleFingerEnd(rig, true)),
                };
            }

            if (!wholeBody)
            {
                return new[]
                {
                    rig.ToRootSpace(rig.ArmLeft.End.position),
                    rig.ToRootSpace(rig.ArmRight.End.position),
                    rig.ToRootSpace(tip(rig)),
                };
            }

            return new[]
            {
                rig.ToRootSpace(rig.ArmLeft.End.position),
                rig.ToRootSpace(rig.ArmRight.End.position),
                rig.ToRootSpace(tip(rig)),
                rig.ToRootSpace(rig.LegLeft.End.position),
                rig.ToRootSpace(rig.LegRight.End.position),
                rig.ToRootSpace(rig.Head.position),
            };
        }

        /// <summary>The right middle finger's last joint (the hand itself when the rig has no fingers).</summary>
        internal static Vector3 MiddleFingerEnd(ProceduralRig rig)
        {
            return MiddleFingerEnd(rig, false);
        }

        /// <summary>The right or left middle finger's last joint (the hand itself when the rig has no fingers).</summary>
        internal static Vector3 MiddleFingerEnd(ProceduralRig rig, bool left)
        {
            IReadOnlyList<Transform[]> fingers = left ? rig.FingersLeft : rig.FingersRight;
            if (fingers.Count > 1 && fingers[1].Length > 0)
            {
                return fingers[1][fingers[1].Length - 1].position;
            }

            return (left ? rig.ArmLeft : rig.ArmRight).End.position;
        }

        internal static List<T> Select<T>(IReadOnlyList<T> items, IReadOnlyList<int> indices)
        {
            List<T> selected = new(indices.Count);
            foreach (int index in indices)
            {
                selected.Add(items[index]);
            }

            return selected;
        }

        internal void SaveActionLibrary()
        {
#if UNITY_EDITOR
            if (_viewer.ActionLibrary != null)
            {
                UnityEditor.EditorUtility.SetDirty(_viewer.ActionLibrary);
                UnityEditor.AssetDatabase.SaveAssetIfDirty(_viewer.ActionLibrary);
            }
#endif
        }

        internal void SaveKeyPoses()
        {
#if UNITY_EDITOR
            if (_viewer.PoseLibrary != null)
            {
                UnityEditor.EditorUtility.SetDirty(_viewer.PoseLibrary);
                UnityEditor.AssetDatabase.SaveAssetIfDirty(_viewer.PoseLibrary);
            }
#endif
        }
    }
}
