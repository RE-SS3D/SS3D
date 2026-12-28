using System.Collections.Generic;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Vision
{
    /// <summary>
    /// Shows people, items and wall mounts whole or not at all (fov.md §4, systems/fov.md People, items, wall mounts). A person or
    /// item shows when any of three points is in sight: the middle of its footprint and both sides of it across
    /// the line of sight. A wall mount shows when the floor tile it faces is in sight. Hidden ones get
    /// <see cref="RendererHiding.Reason.OutOfSight"/>, which also drops their shadows; lights they carry keep
    /// shining. Every renderer handled also carries <see cref="VisionRenderingLayers.Entity"/>, so the mask never
    /// cuts one that is shown. Under the tile views one going out of sight stays until the floor has faded, so nothing
    /// pops on a lit floor or flickers at a tile's edge. Client only; owned by <see cref="VisionSubSystem"/>.
    /// </summary>
    internal sealed class VisionEntityCuller
    {
        /// <summary>
        /// Renderer lists are re-read this often (frames), for clothes put on or items picked up. What an item or a wall
        /// mount is made of seldom changes, and one changing hands is noticed at once.
        /// </summary>
        private const int RefreshInterval = 30;
        private const int ItemRefreshInterval = 60;
        private const int MountRefreshInterval = 120;

        /// <summary>
        /// Loose items and wall mounts are tested in turns, one in this many each frame: a station holds hundreds, and one
        /// shown or hidden a frame later doesn't show.
        /// </summary>
        private const int Turns = 2;

        /// <summary>The same for one that lies still while nothing changes what is in sight, which is nearly all of them.</summary>
        private const int RestInterval = 4;

        /// <summary>
        /// A loose item or wall mount out of the view's reach is looked at once in this many frames: it stays hidden, and nothing
        /// crosses into reach and gets noticed in that time. Most of a station's are out of reach, so only a share of them is
        /// gone over each frame.
        /// </summary>
        private const int FarInterval = 8;

        /// <summary>
        /// Targets that are gone are looked for once in this many frames: it asks the engine about every one of them.
        /// </summary>
        private const int ForgetInterval = 8;

        /// <summary>
        /// A wall mount or item not looked at for this many frames is gone. Each has its turn within <see cref="FarInterval"/>,
        /// later when others leaving the list moved it up past its turn.
        /// </summary>
        private const int ForgetAfter = 4 * FarInterval;

        private const float MinRadius = 0.1f;
        private const float MaxRadius = 0.6f;

        /// <summary>Height above the floor at which a wall mount's floor tile is tested; any height off the floor works.</summary>
        private const float FloorProbeHeight = 1f;

        private sealed class Target
        {
            public Component Owner;
            public Item Item;
            public Transform Transform;
            public Renderer[] Renderers = System.Array.Empty<Renderer>();
            public float Radius = MinRadius;
            public float CentreHeight;
            public int NextRefresh;
            public bool IsRead;
            public bool Hidden;
            public bool Held;
            public Transform Parent;
            public Vector3 FacingFloor;
            public int SeenFrame;
            public float InSightAt;
            public int NextTest;
            public bool IsNear;

            // The last answer about its sight, which holds while neither it nor the sight changes.
            public Vector3 TestedAt;
            public int TestedSight;
            public bool WasInSight;
        }

        /// <summary>The loose items and wall mounts within the view's reach, held items included.</summary>
        private readonly List<Target> _near = new();

        private readonly Dictionary<Component, Target> _targets = new(ReferenceComparer<Component>.Instance);

        // Which target decides each renderer, so a holder and the item it drops never undo each other.
        private readonly Dictionary<Renderer, Target> _owners = new(ReferenceComparer<Renderer>.Instance);
        private readonly List<Component> _gone = new();
        private readonly List<Renderer> _scratch = new();
        private readonly List<Renderer> _ownersScratch = new();
        private int _frame;

        // Counts up whenever a point's sight may have changed; the vision's own count, and which view it was in.
        private int _sight;
        private (int Changes, VisionMode Mode) _sightOf;

        // How long one that left sight stays shown.
        private float _linger;

        public void Cull(VisionSubSystem vision, Entity viewer)
        {
            _frame++;
            if (_sightOf != (vision.SightChanges, vision.Mode))
            {
                _sightOf = (vision.SightChanges, vision.Mode);
                _sight++;
            }

            _linger = vision.Mode == VisionMode.LineOfSight ? 0f : vision.HideSeconds;
            Vector3 eye = vision.DetectionCenter;
            float reach = VisionSubSystem.ViewRange + MaxRadius;

            // Index loops: foreach over an IReadOnlyList boxes its enumerator every frame.
            IReadOnlyList<Entity> entities = SceneRegistry<Entity>.All;
            for (int i = 0; i < entities.Count; i++)
            {
                Entity entity = entities[i];
                if (entity == null)
                    continue;

                // The viewer is tracked too, for the rendering-layer bit, but always shows.
                Target target = Track(entity);
                Vector3 position = target.Transform.position;
                bool isNear = IsNear(position, eye, reach);
                RefreshIfDue(target, isNear);
                Apply(target, ReferenceEquals(entity, viewer) || (isNear && IsBodyVisible(vision, eye, position, target)));
            }

            IReadOnlyList<VisionCulledBody> bodies = SceneRegistry<VisionCulledBody>.All;
            for (int i = 0; i < bodies.Count; i++)
            {
                VisionCulledBody body = bodies[i];
                if (body == null)
                    continue;

                // A creature the player is in always shows, as their own person does.
                Target target = Track(body);
                Vector3 position = target.Transform.position;
                bool isNear = IsNear(position, eye, reach);
                RefreshIfDue(target, isNear);
                Apply(target, (viewer != null && body.gameObject == viewer.gameObject) || (isNear && IsBodyVisible(vision, eye, position, target)));
            }

            // Near ones in their turn, and a share of all the others to find who came near.
            for (int i = _near.Count - 1; i >= 0; i--)
            {
                Target target = _near[i];
                if (target.TestedSight != _sight ? (i + _frame) % Turns != 0 : _frame < target.NextTest)
                    continue;

                if (target.IsNear && IsThere(target))
                    Test(vision, target, eye, reach);
                else
                    target.IsNear = false;

                if (!target.IsNear)
                {
                    _near[i] = _near[^1];
                    _near.RemoveAt(_near.Count - 1);
                }
            }

            LookForNear(vision, SceneRegistry<Item>.All, eye, reach);
            LookForNear(vision, ClientWallMounts.All, eye, reach);

            if (_frame % ForgetInterval == 0)
                ForgetGone();
        }

        private void LookForNear<T>(VisionSubSystem vision, IReadOnlyList<T> all, Vector3 eye, float reach)
            where T : Component
        {
            // New ones join at the end: they don't wait for their turn, or one spawned out of sight would show for a moment.
            for (int i = all.Count - 1; i >= 0 && !_targets.ContainsKey(all[i]); i--)
                Look(vision, all[i], eye, reach);

            for (int i = _frame % FarInterval; i < all.Count; i += FarInterval)
                Look(vision, all[i], eye, reach);
        }

        private void Look(VisionSubSystem vision, Component owner, Vector3 eye, float reach)
        {
            // Spawned only: inventory icon previews instantiate items that must keep drawing.
            if (owner == null || (owner is Item item && !item.IsSpawned))
                return;

            Target target = Track(owner);
            if (target.IsNear)
                return;

            Test(vision, target, eye, reach);
            if (target.IsNear)
                _near.Add(target);
        }

        private static bool IsThere(Target target) =>
            target.Item is not null ? target.Item.IsLive && target.Item.IsSpawned : target.Owner != null;

        private void Test(VisionSubSystem vision, Target target, Vector3 eye, float reach)
        {
            target.SeenFrame = _frame;
            bool isItem = target.Item is not null;
            if (!isItem && target.Owner is PlacedTileObject { MapId: not TileMapRegistry.StationId } mount)
                target.FacingFloor = ClientWallMounts.FacingFloor(mount); // a shuttle's moves
            Vector3 position = isItem ? target.Transform.position : target.FacingFloor;
            RefreshIfDue(target, IsNear(position, eye, reach));
            if (!isItem)
                position = target.FacingFloor;

            target.IsNear = IsNear(position, eye, reach);
            if (target.Held)
            {
                target.TestedSight = _sight;
                target.NextTest = _frame + Turns;
                return;
            }

            bool isStill = target.TestedSight == _sight && (!isItem || target.TestedAt == position);
            bool isInSight = target.IsNear && (isItem
                ? IsBodyVisible(vision, eye, position, target)
                : IsPointVisible(vision, position + (Vector3.up * FloorProbeHeight), target));
            Apply(target, isInSight);
            // One that left sight stays shown for a while yet, and is watched until it goes.
            target.NextTest = _frame + (isStill && target.Hidden != isInSight ? RestInterval : Turns);
        }

        /// <summary>Whether <paramref name="owner"/> is out of sight as of the last <see cref="Cull"/>.</summary>
        public bool IsHidden(Component owner) => _targets.TryGetValue(owner, out Target target) && target.Hidden;

        /// <summary>Shows everything this culler hid, when the field of view turns off.</summary>
        public void ShowAll()
        {
            foreach (Target target in _targets.Values)
                SetHidden(target, false);

            _targets.Clear();
            _owners.Clear();
            _near.Clear();
        }

        private static bool IsNear(Vector3 position, Vector3 eye, float reach)
        {
            float dx = position.x - eye.x;
            float dz = position.z - eye.z;
            return (dx * dx) + (dz * dz) <= reach * reach;
        }

        // For a target within reach of the eye.
        private bool IsBodyVisible(VisionSubSystem vision, Vector3 eye, Vector3 root, Target target)
        {
            // Most things lie still, and most frames nothing changes what is in sight.
            if (target.TestedSight != _sight || target.TestedAt != root)
            {
                target.WasInSight = TestBody(vision, eye, root, target);
                target.TestedSight = _sight;
                target.TestedAt = root;
            }

            return target.WasInSight;
        }

        private bool IsPointVisible(VisionSubSystem vision, Vector3 point, Target target)
        {
            if (target.TestedSight != _sight || target.TestedAt != point)
            {
                target.WasInSight = vision.IsVisible(point);
                target.TestedSight = _sight;
                target.TestedAt = point;
            }

            return target.WasInSight;
        }

        private static bool TestBody(VisionSubSystem vision, Vector3 eye, Vector3 root, Target target)
        {
            Vector3 centre = root + (Vector3.up * target.CentreHeight);
            Vector3 across = new(centre.z - eye.z, 0f, eye.x - centre.x);
            float distance = across.magnitude;
            if (vision.IsVisible(centre))
                return true;

            // Tiles are seen whole, so a body is where its middle is: its sides would reach through a wall.
            if (vision.Mode != VisionMode.LineOfSight || distance < 1e-3f)
                return false;

            across *= target.Radius / distance;
            return vision.IsVisible(centre + across) || vision.IsVisible(centre - across);
        }

        private Target Track(Component owner)
        {
            if (!_targets.TryGetValue(owner, out Target target))
            {
                target = new Target { Owner = owner, Item = owner as Item, Transform = owner.transform, NextRefresh = _frame };
                _targets.Add(owner, target);
            }

            target.SeenFrame = _frame;
            return target;
        }

        // One out of reach is hidden whatever it is made of, so its renderers wait to be read until it is near again.
        private void RefreshIfDue(Target target, bool isNear)
        {
            // An item picked up or dropped changes hands at once.
            if ((_frame >= target.NextRefresh && (isNear || !target.IsRead))
                || (target.Owner is Item && target.Transform.parent != target.Parent))
                Refresh(target);
        }

        private void Refresh(Target target)
        {
            // Stagger re-reads so a station full of items doesn't refresh on one frame.
            int interval = target.Owner switch
            {
                PlacedTileObject => MountRefreshInterval,
                Item => ItemRefreshInterval,
                _ => RefreshInterval,
            };
            target.NextRefresh = _frame + interval + (target.Owner.GetInstanceID() & 7);

            target.IsRead = true;
            _scratch.Clear();
            target.Owner.GetComponentsInChildren(true, _scratch);
            Transform parent = target.Transform.parent;
            bool isMoved = parent != target.Parent;
            target.Parent = parent;

            // Held and worn items show or hide with whoever carries them: their renderers join the holder's list.
            bool wasHeld = target.Held;
            Entity holder = target.Owner is Item ? target.Owner.GetComponentInParent<Entity>(true) : null;
            target.Held = holder != null;
            if (target.Held)
            {
                _scratch.Clear();
                target.Hidden = false;
                // Only when it changed hands: worn items are re-read too, and each made its wearer re-read everything.
                if ((isMoved || !wasHeld) && _targets.TryGetValue(holder, out Target holderTarget))
                    holderTarget.NextRefresh = _frame;
            }

            bool isSame = SameRenderers(target.Renderers, _scratch);
            if (!isSame)
                LetGo(target, wasHeld);

            Vector3 root = target.Transform.position;
            if (target.Owner is PlacedTileObject mount)
                target.FacingFloor = ClientWallMounts.FacingFloor(mount);

            Bounds bounds = default;
            bool hasBounds = false;
            foreach (Renderer renderer in _scratch)
            {
                uint layers = renderer.renderingLayerMask;
                if (layers != VisionRenderingLayers.WithEntity(layers))
                    renderer.renderingLayerMask = VisionRenderingLayers.WithEntity(layers);

                // Nearly always it was this target's already, shown or hidden as the target is.
                if (!isSame || !_owners.TryGetValue(renderer, out Target owner) || owner != target)
                {
                    _owners[renderer] = target;
                    RendererHiding.Set(renderer, RendererHiding.Reason.OutOfSight, target.Hidden);
                }

                if (!renderer.enabled || RendererHiding.IsHidden(renderer, RendererHiding.Gone) || renderer is ParticleSystemRenderer)
                    continue;

                if (hasBounds)
                    bounds.Encapsulate(renderer.bounds);
                else
                    bounds = renderer.bounds;

                hasBounds = true;
            }

            if (!isSame)
                target.Renderers = _scratch.ToArray();
            if (hasBounds)
            {
                target.Radius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z), MinRadius, MaxRadius);
                target.CentreHeight = bounds.center.y - root.y;
                target.TestedSight = 0;
            }
        }

        // Gives up the renderers a target no longer has, before its new list (_scratch) is taken.
        private void LetGo(Target target, bool wasHeld)
        {
            foreach (Renderer old in target.Renderers)
            {
                if (old == null || _scratch.Contains(old) || !_owners.TryGetValue(old, out Target owner) || owner != target)
                    continue;

                _owners.Remove(old);
                // Handed to a holder: it decides from its next refresh, so don't flash the item in between.
                if (!target.Held || wasHeld)
                    RendererHiding.Set(old, RendererHiding.Reason.OutOfSight, false);
            }
        }

        private static bool SameRenderers(Renderer[] current, List<Renderer> next)
        {
            if (current.Length != next.Count)
                return false;

            for (int i = 0; i < current.Length; i++)
            {
                if (!ReferenceEquals(current[i], next[i]))
                    return false;
            }

            return true;
        }

        private void Apply(Target target, bool visible)
        {
            if (visible)
                target.InSightAt = Time.unscaledTime;
            else if (!target.Hidden && target.InSightAt > 0f && Time.unscaledTime - target.InSightAt < _linger)
                return;

            if (target.Hidden == !visible)
                return;

            SetHidden(target, !visible);
        }

        private void SetHidden(Target target, bool hidden)
        {
            target.Hidden = hidden;
            foreach (Renderer renderer in target.Renderers)
            {
                if (renderer != null && _owners.TryGetValue(renderer, out Target owner) && owner == target)
                    RendererHiding.Set(renderer, RendererHiding.Reason.OutOfSight, hidden);
            }
        }

        private void PruneOwners()
        {
            _ownersScratch.Clear();
            foreach (KeyValuePair<Renderer, Target> pair in _owners)
            {
                if (pair.Key == null)
                    _ownersScratch.Add(pair.Key);
            }

            foreach (Renderer renderer in _ownersScratch)
                _owners.Remove(renderer);
        }

        private void ForgetGone()
        {
            _gone.Clear();
            foreach (KeyValuePair<Component, Target> pair in _targets)
            {
                Target target = pair.Value;
                bool isPerson = target.Item is null && pair.Key is not PlacedTileObject;
                if (pair.Key == null || (target.Item is not null && !target.Item.IsLive)
                    || target.SeenFrame < _frame - (isPerson ? 0 : ForgetAfter))
                    _gone.Add(pair.Key);
            }

            foreach (Component owner in _gone)
            {
                Target target = _targets[owner];
                target.IsNear = false;
                SetHidden(target, false);
                foreach (Renderer renderer in target.Renderers)
                {
                    if (renderer != null && _owners.TryGetValue(renderer, out Target current) && current == target)
                        _owners.Remove(renderer);
                }

                _targets.Remove(owner);
            }

            if (_owners.Count > 4 * (_targets.Count + 64))
                PruneOwners();
        }
    }
}
