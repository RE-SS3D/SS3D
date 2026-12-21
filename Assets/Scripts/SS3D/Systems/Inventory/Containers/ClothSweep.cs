#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Inventory.Containers
{
    /// <summary>
    /// A suit's helmet sweeping on over the head, or off it, on every client (armor.md §3; owner, 2026-12-20). The
    /// helmet's worn materials are swapped for copies with the station shader's <c>_SWEEP_REVEAL</c> keyword, which shows
    /// only the part a sweep from the back of the head has reached: up the back, over the crown, down the face to the
    /// chin, behind a jagged, blue-white edge. Retracting runs it backwards. The sweep turns about the head's left-right
    /// axis through the helmet's centre, both kept in the head bone's space, so it follows the head as it moves and aims.
    /// What the helmet covers (the hair under it, and the masks, glasses and headsets) takes the same sweep the other way
    /// round, so it goes where the helmet comes and comes back where it leaves, and never pokes through the shell meanwhile.
    /// <see cref="ClothesDisplayer"/> drives it; the server's item is on or off the head at once, this is only its look.
    /// </summary>
    internal sealed class ClothSweep
    {
        /// <summary>How long a sweep takes, seconds (0.7 s was a touch slow; owner, 2026-12-20).</summary>
        public const float Seconds = 0.56f;

        private const string Keyword = "_SWEEP_REVEAL";

        /// <summary>The slot that stands for a renderer's whole property block, not one material's.</summary>
        private const int WholeRenderer = -1;

        private const float FullTurn = Mathf.PI * 2f;

        /// <summary>The glowing band behind the edge, radians of the sweep.</summary>
        private const float EdgeWidth = 0.22f;

        /// <summary>How far the jagged edge strays either way, radians.</summary>
        private const float Jag = 0.32f;

        /// <summary>The sweep starts this far below straight back, so the nape fills in with the back and the chin last.</summary>
        private const float StartBelowBack = 35f;

        private static readonly Color GlowColor = new Color(0.15f, 0.55f, 1f) * 2.2f;

        private static readonly int ToggleId = Shader.PropertyToID("_SweepReveal");
        private static readonly int PivotId = Shader.PropertyToID("_SweepPivot");
        private static readonly int AxisId = Shader.PropertyToID("_SweepAxis");
        private static readonly int BackId = Shader.PropertyToID("_SweepBack");
        private static readonly int GlowId = Shader.PropertyToID("_SweepGlow");

        // One sweeping copy per worn material, shared by every body: the sweep itself is set per renderer.
        private static readonly Dictionary<Material, Material> SweepCopies = new();
        private static readonly Dictionary<Material, Material> Sources = new();

        private readonly Transform _root;
        private readonly Animator _animator;
        private readonly List<Run> _runs = new();
        private readonly MaterialPropertyBlock _block = new();

        public ClothSweep(Transform root, Animator animator)
        {
            _root = root;
            _animator = animator;
        }

        /// <summary>Whether <paramref name="type"/>'s cloth is sweeping on, so it doesn't hide what it covers yet.</summary>
        public bool IsDeploying(ClothType type)
        {
            Run run = Find(type);
            return run != null && run.Deploying;
        }

        /// <summary>
        /// Sweeps <paramref name="renderer"/>'s cloth on (<paramref name="deploying"/>) or off. A sweep already running on it
        /// turns round where it is. False, and nothing changes, when there is no head to sweep about.
        /// </summary>
        /// <param name="covered">
        /// What the cloth covers and hides once it is on (hair, glasses, masks): shown only where the sweep hasn't reached.
        /// Renderers whose materials have no sweep are left to the caller to hide and show. Null keeps what a sweep already
        /// running covers.
        /// </param>
        public bool Begin(ClothType type, SkinnedMeshRenderer renderer, bool deploying, IEnumerable<Renderer> covered = null)
        {
            Transform head = _animator != null ? _animator.GetBoneTransform(HumanBodyBones.Head) : null;
            if (renderer == null || head == null)
            {
                return false;
            }

            Run run = Find(type);
            if (run != null && run.Renderer != renderer)
            {
                Cancel(type);
                run = null;
            }

            if (run == null)
            {
                run = new Run { Type = type, Renderer = renderer, Head = head, Progress = deploying ? 0f : 1f };
                Vector3 back = Quaternion.AngleAxis(-StartBelowBack, _root.right) * -_root.forward;
                run.LocalPivot = head.InverseTransformPoint(renderer.bounds.center);
                run.LocalAxis = head.InverseTransformDirection(_root.right);
                run.LocalBack = head.InverseTransformDirection(back);
                _runs.Add(run);
            }

            run.Deploying = deploying;
            run.Originals = SourcesOf(renderer.sharedMaterials);
            renderer.sharedMaterials = SweepingCopies(run.Originals);
            if (covered != null)
            {
                Cover(run, covered);
            }

            Apply(run);
            return true;
        }

        /// <summary>Stops <paramref name="type"/>'s sweep and gives its renderer its own materials back.</summary>
        public void Cancel(ClothType type)
        {
            Run run = Find(type);
            if (run == null)
            {
                return;
            }

            Restore(run);
            _runs.Remove(run);
        }

        /// <summary>Moves every sweep on; each one that ends goes into <paramref name="finished"/> with whether it put the cloth on.</summary>
        public void Tick(float deltaTime, List<(ClothType Type, bool Deployed)> finished)
        {
            for (int i = _runs.Count - 1; i >= 0; i--)
            {
                Run run = _runs[i];
                if (run.Renderer == null)
                {
                    _runs.RemoveAt(i);
                    continue;
                }

                run.Progress = Mathf.Clamp01(run.Progress + (run.Deploying ? deltaTime : -deltaTime) / Seconds);
                bool done = run.Deploying ? run.Progress >= 1f : run.Progress <= 0f;
                if (!done)
                {
                    Apply(run);
                    continue;
                }

                Restore(run);
                _runs.RemoveAt(i);
                finished.Add((run.Type, run.Deploying));
            }
        }

        /// <summary>The swept angle at <paramref name="progress"/>: from before the start (none) to past a full turn (all).</summary>
        public static float SweptAngle(float progress)
        {
            float eased = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(progress));
            return Mathf.Lerp(-Jag, FullTurn + Jag + EdgeWidth, eased);
        }

        private Run Find(ClothType type)
        {
            foreach (Run run in _runs)
            {
                if (run.Type == type)
                {
                    return run;
                }
            }

            return null;
        }

        private void Apply(Run run)
        {
            Vector3 pivot = run.Head.TransformPoint(run.LocalPivot);
            Vector3 axis = run.Head.TransformDirection(run.LocalAxis).normalized;
            Vector3 back = Vector3.ProjectOnPlane(run.Head.TransformDirection(run.LocalBack), axis).normalized;
            float swept = SweptAngle(run.Progress);
            int slots = run.Renderer.sharedMaterials.Length;
            for (int slot = 0; slot < slots; slot++)
            {
                Write(run.Renderer, slot, pivot, axis, back, swept, EdgeWidth);
            }

            foreach (Hidden hidden in run.Covered)
            {
                if (hidden.Renderer == null)
                {
                    continue;
                }

                // A negative edge width is the shader's way of keeping what the sweep has not reached.
                if (!hidden.PerSlot)
                {
                    Write(hidden.Renderer, WholeRenderer, pivot, axis, back, swept, -EdgeWidth);
                    continue;
                }

                for (int slot = 0; slot < hidden.Copies.Length; slot++)
                {
                    Write(hidden.Renderer, slot, pivot, axis, back, swept, -EdgeWidth);
                }
            }
        }

        // Read first: soot and blood write their own properties into a slot's block, the hair its tint into the whole renderer's.
        private void Write(Renderer renderer, int slot, Vector3 pivot, Vector3 axis, Vector3 back, float swept, float edgeWidth)
        {
            if (slot == WholeRenderer)
            {
                renderer.GetPropertyBlock(_block);
            }
            else
            {
                renderer.GetPropertyBlock(_block, slot);
            }

            _block.SetVector(PivotId, pivot);
            _block.SetVector(AxisId, new Vector4(axis.x, axis.y, axis.z, swept));
            _block.SetVector(BackId, new Vector4(back.x, back.y, back.z, edgeWidth));
            _block.SetVector(GlowId, new Vector4(GlowColor.r, GlowColor.g, GlowColor.b, Jag));
            if (slot == WholeRenderer)
            {
                renderer.SetPropertyBlock(_block);
            }
            else
            {
                renderer.SetPropertyBlock(_block, slot);
            }
        }

        // Swaps what the cloth covers for sweeping copies of its materials; what has no sweep is left as it is.
        private void Cover(Run run, IEnumerable<Renderer> renderers)
        {
            RestoreCovered(run);
            run.Covered.Clear();
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null)
                {
                    continue;
                }

                Material[] originals = SourcesOf(renderer.sharedMaterials);
                Material[] copies = SweepingCopies(originals);
                if (!Array.Exists(copies, copy => copy != null && Sources.ContainsKey(copy)))
                {
                    continue;
                }

                // The sweep goes where the renderer already keeps its own properties: the hair its tint in the whole
                // renderer's block, worn clothing its blood and soot in its slots'. The two are never mixed on one renderer.
                renderer.GetPropertyBlock(_block);
                bool perSlot = _block.isEmpty;
                renderer.sharedMaterials = copies;
                run.Covered.Add(new Hidden { Renderer = renderer, Originals = originals, Copies = copies, PerSlot = perSlot });
            }
        }

        private static void Restore(Run run)
        {
            if (run.Renderer != null && run.Originals != null)
            {
                run.Renderer.sharedMaterials = run.Originals;
            }

            RestoreCovered(run);
        }

        private static void RestoreCovered(Run run)
        {
            foreach (Hidden hidden in run.Covered)
            {
                // Glasses put on mid-sweep already have their own materials: those stay.
                if (hidden.Renderer != null && IsWearing(hidden.Renderer, hidden.Copies))
                {
                    hidden.Renderer.sharedMaterials = hidden.Originals;
                }
            }
        }

        private static bool IsWearing(Renderer renderer, Material[] materials)
        {
            Material[] current = renderer.sharedMaterials;
            if (current.Length != materials.Length)
            {
                return false;
            }

            for (int i = 0; i < current.Length; i++)
            {
                if (current[i] != materials[i])
                {
                    return false;
                }
            }

            return true;
        }

        private static Material[] SourcesOf(Material[] materials)
        {
            Material[] sources = new Material[materials.Length];
            for (int i = 0; i < materials.Length; i++)
            {
                sources[i] = materials[i] != null && Sources.TryGetValue(materials[i], out Material source) ? source : materials[i];
            }

            return sources;
        }

        private static Material[] SweepingCopies(Material[] sources)
        {
            Material[] copies = new Material[sources.Length];
            for (int i = 0; i < sources.Length; i++)
            {
                copies[i] = SweepingCopy(sources[i]);
            }

            return copies;
        }

        // A material whose shader has no sweep keeps itself: it shows at once.
        private static Material SweepingCopy(Material source)
        {
            if (source == null || !source.HasProperty(ToggleId))
            {
                return source;
            }

            if (!SweepCopies.TryGetValue(source, out Material copy) || copy == null)
            {
                copy = new Material(source) { name = source.name + " (sweep)" };
                copy.EnableKeyword(Keyword);
                copy.SetFloat(ToggleId, 1f);
                SweepCopies[source] = copy;
                Sources[copy] = source;
            }

            return copy;
        }

        private sealed class Run
        {
            public ClothType Type;
            public SkinnedMeshRenderer Renderer;
            public Transform Head;
            public Material[] Originals;
            public bool Deploying;
            public float Progress;
            public Vector3 LocalPivot;
            public Vector3 LocalAxis;
            public Vector3 LocalBack;
            public readonly List<Hidden> Covered = new();
        }

        /// <summary>A renderer the sweeping cloth covers, with the materials it gets back and the sweeping ones it wears meanwhile.</summary>
        private sealed class Hidden
        {
            public Renderer Renderer;
            public Material[] Originals;
            public Material[] Copies;

            /// <summary>The sweep is set in each slot's block (worn clothing), not the whole renderer's (hair).</summary>
            public bool PerSlot;
        }
    }
}
