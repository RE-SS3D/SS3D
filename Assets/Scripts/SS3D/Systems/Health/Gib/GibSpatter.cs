#pragma warning disable SS3D0013, SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace SS3D.Systems.Health
{
    /// <summary>
    /// Client: a gibbed body's blood sprayed on what stands round it (<see cref="GibRemains.Burst"/>), thick close by and
    /// thinning out to <see cref="GibVfxCatalog.SpatterReach"/>, drawn by the station shader's blood blotches
    /// (<c>StationBlood.hlsl</c>). It is set up once per burst and costs nothing a frame after:
    /// <list type="bullet">
    /// <item>What stays put (walls, floors, furniture, machines) gets the <see cref="DecalRenderingLayers.BloodSpatter"/>
    /// bit. The shader lays the blood out in world space from a global list of the latest <see cref="MostSpatters"/>
    /// bursts, on the side that faced each, so these keep no property block and stay SRP-batched.</item>
    /// <item>What moves (items, anything on a rigidbody, door leaves) gets the burst through its property blocks, as one
    /// more cut in its own space (<see cref="BodyPartLook"/>'s blood), so the blood goes where it goes.</item>
    /// <item>People (anyone with <see cref="CharacterSoot"/>, the living and the dead) keep the burst on their bone
    /// capsules (<see cref="CharacterSoot.AddBlood"/>), drawn the way their soot is, so it stays on the side of each limb
    /// that faced it as they move.</item>
    /// </list>
    /// Mopping takes it off what stays put (<see cref="GibSpatterWash"/>), and cleaner foam off people and items too (<see cref="WashItem"/>). A wall or table between the burst and a thing shields it. Body parts are left out, being bloody already. Only the
    /// look: a player who joins later sees none of it.
    /// </summary>
    internal static class GibSpatter
    {
        /// <summary>Bursts the shader remembers (<c>SS3D_MOST_SPATTERS</c>); an older one's spray leaves what stays put.</summary>
        public const int MostSpatters = 16;

        // _SS3DBloodCuts' length.
        private const int MostCuts = 6;

        // The least level on a moving thing, so the shader draws its soak (it skips renderers at 0).
        private const float MovingBlood = 0.01f;

        // Metres short of a thing a shielding ray stops, so its own surface isn't taken for a shield.
        private const float Clearance = 0.03f;

        private static readonly int SpatterId = Shader.PropertyToID("_SS3DSpatter");
        private static readonly int SpatterCountId = Shader.PropertyToID("_SS3DSpatterCount");
        private static readonly int BloodId = Shader.PropertyToID("_SS3DBlood");
        private static readonly int BloodCutsId = Shader.PropertyToID("_SS3DBloodCuts");

        // The shaders whose forward pass draws blood (StationFlat.hlsl's).
        private static readonly string[] BloodShaderNames = { "SS3D/Station", "SS3D/Station Floor Tile" };

        private static readonly Vector4[] Spatters = new Vector4[MostSpatters];
        private static readonly (int MapId, Vector3 Position, float Reach, int Layout)[] Bursts = new (int, Vector3, float, int)[MostSpatters];
        private static readonly Vector4[] CutArray = new Vector4[MostCuts];

        [RoundScoped]
        private static readonly Collider[] Hits = new Collider[256];

        private static readonly HashSet<Transform> Owners = new();
        private static readonly HashSet<Renderer> Seen = new();
        private static readonly Dictionary<CharacterSoot, Collider> People = new();
        private static readonly List<Found> Candidates = new();
        private static readonly List<Renderer> Renderers = new();
        private static readonly List<Material> Materials = new();
        private static readonly List<Vector4> Cuts = new();
        private static readonly Comparison<Found> Nearest = (a, b) => a.SqrDistance.CompareTo(b.SqrDistance);

        private static MaterialPropertyBlock Block;
        private static HashSet<Shader> BloodShaders;
        private static int SprayLayers;
        private static int ShieldLayers;
        private static int SpatterCount;
        private static int NextSpatter;

        private struct Found
        {
            public Renderer Renderer;
            public Transform Owner;
            public float SqrDistance;
            public bool Moves;
        }

        /// <summary>
        /// Sprays the blood of <paramref name="body"/>, burst at <paramref name="centre"/>, on what and who is round it, as far
        /// as the catalog's reach times <paramref name="spread"/> (<see cref="GibRemains.Spread"/>).
        /// </summary>
        public static void Spray(Vector3 centre, GibVfxCatalog catalog, GameObject body, float spread = 1f)
        {
            using ProfilerMarker.AutoScope scope = GibProfiling.Spatter.Auto();
            float reach = catalog.SpatterReach * spread;
            if (reach <= 0f || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null)
            {
                return;
            }

            Setup();
            // On the chart of tiles, as the shader reads the floors and walls it lands on: it stays on a shuttle that moves.
            AddSpatter(MapPoint.Under(centre), reach);
            Gather(centre, reach, body);
            Candidates.Sort(Nearest);

            foreach ((CharacterSoot person, Collider nearest) in People)
            {
                if (!Shielded(centre, nearest.bounds, null))
                {
                    person.AddBlood(centre, reach);
                }
            }

            float seed = Mathf.Repeat(centre.x * 12.9898f + centre.z * 78.233f, 97f) * 1.37f;
            int sprayed = 0;
            foreach (Found found in Candidates)
            {
                if (sprayed >= catalog.SpatterMost)
                {
                    break;
                }

                if (Shielded(centre, found.Renderer.bounds, found.Owner))
                {
                    continue;
                }

                if (found.Moves)
                {
                    SprayMoving(found.Renderer, centre, reach, seed);
                }
                else
                {
                    found.Renderer.renderingLayerMask |= DecalRenderingLayers.BloodSpatter;
                }

                sprayed++;
            }

            Candidates.Clear();
            Owners.Clear();
            Seen.Clear();
            People.Clear();
        }

        /// <summary>Washes the spray off what stays put (a round's end); what moves keeps it until it goes.</summary>
        public static void Clear()
        {
            SpatterCount = 0;
            NextSpatter = 0;
            Shader.SetGlobalFloat(SpatterCountId, 0f);
        }

        /// <summary>
        /// Washes the spray off <paramref name="item"/>, and off a garment what it caught while worn. A cut-off body part and
        /// what comes out of one stay as bloody as they are made.
        /// </summary>
        internal static void WashItem(Item item)
        {
            if (item.TryGetComponent(out ClothSoot cloth))
            {
                cloth.ClientForgetBlood();
            }

            if (item.TryGetComponent(out BodyPartLook _) || item.TryGetComponent(out GutRope _))
            {
                return;
            }

            Block ??= new MaterialPropertyBlock();
            item.GetComponentsInChildren(true, Renderers);
            foreach (Renderer renderer in Renderers)
            {
                if (renderer.GetComponentInParent<Item>(true) != item)
                {
                    continue;
                }

                renderer.GetSharedMaterials(Materials);
                for (int slot = 0; slot < Materials.Count; slot++)
                {
                    renderer.GetPropertyBlock(Block, slot);
                    if (Block.HasVector(BloodId) && Block.GetVector(BloodId) != Vector4.zero)
                    {
                        Block.SetVector(BloodId, Vector4.zero);
                        renderer.SetPropertyBlock(Block, slot);
                    }
                }
            }

            Renderers.Clear();
            Materials.Clear();
        }

        private static void Setup()
        {
            if (BloodShaders != null)
            {
                return;
            }

            Block = new MaterialPropertyBlock();
            BloodShaders = new HashSet<Shader>();
            foreach (string name in BloodShaderNames)
            {
                Shader shader = Shader.Find(name);
                if (shader != null)
                {
                    BloodShaders.Add(shader);
                }
            }

            ShieldLayers = LayerMask.GetMask("Default", "Walls");
            SprayLayers = ShieldLayers | LayerMask.GetMask("Items", "Characters", "BodyParts");
        }

        /// <summary>The chart moves the bursts on a shuttle when it is laid out anew, as another shuttle comes or goes.</summary>
        public static void Tick()
        {
            if (SpatterCount > 0 && SubSystems.TryGet(out TileSubSystem tiles) && tiles.Maps.Chart.Version != Bursts[0].Layout)
            {
                Place(tiles.Maps.Chart.Version);
            }
        }

        private static void AddSpatter(MapPoint at, float reach)
        {
            Bursts[NextSpatter] = (at.Tile.MapId, at.Position, reach, 0);
            GibSpatterWash.Begin(NextSpatter, at.Tile);
            NextSpatter = (NextSpatter + 1) % MostSpatters;
            SpatterCount = Mathf.Min(SpatterCount + 1, MostSpatters);
            Place(SubSystems.TryGet(out TileSubSystem tiles) ? tiles.Maps.Chart.Version : 0);
        }

        private static void Place(int layout)
        {
            for (int i = 0; i < SpatterCount; i++)
            {
                (int mapId, Vector3 position, float reach, _) = Bursts[i];
                Vector3 chart = TileMaps.OnChart(mapId, position);
                Spatters[i] = new Vector4(chart.x, chart.y, chart.z, reach);
                Bursts[i].Layout = layout;
            }

            Shader.SetGlobalVectorArray(SpatterId, Spatters);
            Shader.SetGlobalFloat(SpatterCountId, SpatterCount);
        }

        // Every blood-drawing renderer within reach of the burst, with the thing it belongs to, and every person in reach
        // but the burst body, with the collider of theirs nearest the burst.
        private static void Gather(Vector3 centre, float reach, GameObject body)
        {
            int count = Physics.OverlapSphereNonAlloc(centre, reach, Hits, SprayLayers, QueryTriggerInteraction.Ignore);
            float sqrReach = reach * reach;
            for (int i = 0; i < count; i++)
            {
                Collider hit = Hits[i];
                CharacterSoot person = hit.GetComponentInParent<Item>() == null ? hit.GetComponentInParent<CharacterSoot>() : null;
                if (person != null)
                {
                    if (person.gameObject != body
                        && (!People.TryGetValue(person, out Collider nearest)
                            || hit.bounds.SqrDistance(centre) < nearest.bounds.SqrDistance(centre)))
                    {
                        People[person] = hit;
                    }

                    continue;
                }

                if (!TryOwner(hit, out Transform owner, out bool moves) || !Owners.Add(owner))
                {
                    continue;
                }

                owner.GetComponentsInChildren(false, Renderers);
                foreach (Renderer renderer in Renderers)
                {
                    if (!renderer.enabled || RendererHiding.IsHidden(renderer, RendererHiding.Gone) || !Seen.Add(renderer)
                        || !DrawsBlood(renderer))
                    {
                        continue;
                    }

                    float sqrDistance = renderer.bounds.SqrDistance(centre);
                    if (sqrDistance > sqrReach)
                    {
                        continue;
                    }

                    bool leaf = (renderer.renderingLayerMask & DecalRenderingLayers.DoorwayLeaf) != 0;
                    Candidates.Add(new Found { Renderer = renderer, Owner = owner, SqrDistance = sqrDistance, Moves = moves || leaf });
                }
            }

            Renderers.Clear();
        }

        // The thing a collider belongs to: an item, a placed tile object, or what carries the collider.
        private static bool TryOwner(Collider hit, out Transform owner, out bool moves)
        {
            owner = null;
            moves = hit.attachedRigidbody != null;

            Item item = hit.GetComponentInParent<Item>();
            if (item != null)
            {
                // Body parts are bloody already; a gut's tube is rebuilt as it swings, so blood in its space would slide.
                if (item.TryGetComponent(out BodyPartLook _) || item.TryGetComponent(out GutRope _))
                {
                    return false;
                }

                owner = item.transform;
                moves = true;
                return true;
            }

            if (hit.GetComponentInParent<Entity>() != null)
            {
                return false;
            }

            PlacedTileObject placed = hit.GetComponentInParent<PlacedTileObject>();
            owner = placed != null ? placed.transform : hit.transform;
            return true;
        }

        private static bool DrawsBlood(Renderer renderer)
        {
            renderer.GetSharedMaterials(Materials);
            foreach (Material material in Materials)
            {
                if (material != null && BloodShaders.Contains(material.shader))
                {
                    return true;
                }
            }

            return false;
        }

        // Something fixed between the burst and the nearest point of bounds, other than the thing itself (owner, if any).
        private static bool Shielded(Vector3 centre, Bounds bounds, Transform owner)
        {
            Vector3 toThing = bounds.ClosestPoint(centre) - centre;
            float distance = toThing.magnitude;
            if (distance <= Clearance)
            {
                return false;
            }

            return Physics.Raycast(centre, toThing / distance, out RaycastHit hit, distance - Clearance, ShieldLayers,
                       QueryTriggerInteraction.Ignore)
                   && (owner == null || !hit.collider.transform.IsChildOf(owner));
        }

        // The burst as one more cut in the renderer's own space, on every material slot (read first: tints and soot
        // share the slot blocks). Full, the newest burst takes the last place.
        private static void SprayMoving(Renderer renderer, Vector3 centre, float reach, float seed)
        {
            Transform transform = renderer.transform;
            Vector3 local = transform.InverseTransformPoint(centre);
            float scale = Mathf.Max(transform.lossyScale.x, 1e-4f);
            Vector4 cut = new(local.x, local.y, local.z, reach / scale);

            renderer.GetSharedMaterials(Materials);
            for (int slot = 0; slot < Materials.Count; slot++)
            {
                renderer.GetPropertyBlock(Block, slot);
                Vector4 blood = Block.GetVector(BloodId);
                int cuts = Mathf.Clamp((int)blood.w, 0, MostCuts);
                Cuts.Clear();
                if (cuts > 0)
                {
                    Block.GetVectorArray(BloodCutsId, Cuts);
                }

                for (int c = 0; c < MostCuts; c++)
                {
                    CutArray[c] = c < Cuts.Count ? Cuts[c] : Vector4.zero;
                }

                CutArray[Mathf.Min(cuts, MostCuts - 1)] = cut;
                blood = new Vector4(Mathf.Max(blood.x, MovingBlood), blood.y != 0f ? blood.y : seed, blood.z,
                    Mathf.Min(cuts + 1, MostCuts));

                Block.SetVector(BloodId, blood);
                Block.SetVectorArray(BloodCutsId, CutArray);
                renderer.SetPropertyBlock(Block, slot);
            }

            Materials.Clear();
        }

        /// <summary>Play keeps no spray from the last session.</summary>
        [SessionReset(StateScope.Domain)]
        private static int ResetStatics()
        {
            Clear();
            BloodShaders = null;
            Owners.Clear();
            Seen.Clear();
            Candidates.Clear();
            People.Clear();
            return 0;
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Hits, 0, Hits.Length);
            return 0;
        }
    }
}
