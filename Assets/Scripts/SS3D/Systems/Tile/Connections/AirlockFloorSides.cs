#pragma warning disable SS3D0015 // Grandfathered 2026-12-20: the Growth check keeps this file's count from rising (contributor-scale debt E2)
using System.Collections.Generic;
using UnityEngine;

namespace SS3D.Systems.Tile.Connections
{
    /// <summary>
    /// Rules for the floor under an airlock: two half tiles, one per side the door opens onto, each
    /// showing the floor of the cell on that side. A half with no floor to copy is left open, so the
    /// door cell's plenum shows through it.
    /// </summary>
    public static class AirlockFloorSides
    {
        private static readonly Dictionary<GameObject, AirlockHalfLook> HalfLookByFloorPrefab = new();
        private static readonly Dictionary<(Mesh, int, Vector2?), Mesh> HalfMeshes = new();

        /// <summary>North/south doors use the mesh whose halves lie north and south; east/west doors the other.</summary>
        public static bool UsesNorthSouthMesh(Direction doorDirection) =>
            doorDirection is Direction.North or Direction.South;

        /// <summary>
        /// Submesh of the airlock floor mesh that lies toward <paramref name="side"/>: submesh 0 is the
        /// north (or east) half, submesh 1 the south (or west) half.
        /// </summary>
        public static int SubmeshToward(Direction side) =>
            side is Direction.North or Direction.East ? 0 : 1;

        /// <summary>
        /// What a half tile copies from a floor prefab: the floor's material, or for a floor with a
        /// <see cref="FloorEdgeSwatch"/> (carpet) its plain border colour. Open when the floor has nothing
        /// worth copying: no single-material renderer, or no swatch on an adjacency-driven mesh or a shared
        /// atlas material such as Palette, whose UVs only make sense on the floor's own mesh.
        /// </summary>
        public static AirlockHalfLook GetHalfLook(GameObject floorPrefab, IReadOnlyList<Material> atlasMaterials)
        {
            if (floorPrefab == null)
                return default;

            if (HalfLookByFloorPrefab.TryGetValue(floorPrefab, out AirlockHalfLook cached))
                return cached;

            AirlockHalfLook look = ResolveHalfLook(floorPrefab, atlasMaterials);
            HalfLookByFloorPrefab[floorPrefab] = look;
            return look;
        }

        private static AirlockHalfLook ResolveHalfLook(GameObject floorPrefab, IReadOnlyList<Material> atlasMaterials)
        {
            MeshRenderer renderer = floorPrefab.GetComponentInChildren<MeshRenderer>(true);
            if (renderer == null || renderer.sharedMaterials.Length != 1)
                return default;

            Material material = renderer.sharedMaterial;
            if (material == null)
                return default;

            if (floorPrefab.TryGetComponent(out FloorEdgeSwatch swatch))
                return new AirlockHalfLook(material, swatch.AtlasUv);

            if (floorPrefab.GetComponent<IAdjacencyConnector>() != null)
                return default;

            if (atlasMaterials != null)
            {
                for (int i = 0; i < atlasMaterials.Count; i++)
                {
                    if (atlasMaterials[i] == material)
                        return default;
                }
            }

            return new AirlockHalfLook(material);
        }

        /// <summary>
        /// Re-dress the doors beside a turf that was placed. Plain floors have no adjacency connector,
        /// so the adjacency engine never reaches a neighbouring door for them; <see cref="TileMap"/>
        /// calls this on every turf place and clear instead.
        /// </summary>
        public static void RefreshDoorsBeside(TileMap map, PlacedTileObject turf)
        {
            foreach (Vector2Int cell in TileFootprint.WorldCells(turf))
                RefreshDoorsBeside(map, new Vector3(cell.x, 0f, cell.y));
        }

        /// <summary>Re-dress the doors on the four cardinal cells around <paramref name="cell"/>.</summary>
        public static void RefreshDoorsBeside(TileMap map, Vector3 cell)
        {
            for (Direction direction = Direction.North; direction <= Direction.NorthWest; direction += 2)
            {
                var offset = TileHelper.ToCardinalVector(direction);
                Vector3 neighbour = cell + new Vector3(offset.Item1, 0f, offset.Item2);
                if (map.TryGetTileLocation(TileLayer.Turf, neighbour, out ITileLocation location)
                    && location.TryGetPlacedObject(out PlacedTileObject turf)
                    && turf != null
                    && turf.TryGetComponent(out DoorAdjacencyConnector door))
                {
                    door.RefreshSideFloors(map);
                }
            }
        }

        /// <summary>
        /// One submesh of <paramref name="source"/> as its own mesh, so each half tile can be shown or
        /// hidden alone. With <paramref name="flatUv"/>, every vertex takes that one atlas point, so the half
        /// is a single plain colour. Cached per source mesh and colour; the source must be CPU-readable in builds.
        /// </summary>
        public static Mesh GetHalfMesh(Mesh source, int submesh, Vector2? flatUv = null)
        {
            if (source == null || submesh < 0 || submesh >= source.subMeshCount)
                return null;

            if (HalfMeshes.TryGetValue((source, submesh, flatUv), out Mesh cached) && cached != null)
                return cached;

            Mesh half = new()
            {
                name = $"{source.name}_Half{submesh}",
                hideFlags = HideFlags.DontSave,
            };
            // Keep only the vertices this submesh uses, so the half's bounds (and culling) are its own.
            Vector3[] vertices = source.vertices;
            Vector3[] normals = source.normals;
            Vector4[] tangents = source.tangents;
            Vector2[] uvs = source.uv;
            int[] sourceTriangles = source.GetTriangles(submesh);
            Dictionary<int, int> remap = new();
            List<Vector3> halfVertices = new();
            List<Vector3> halfNormals = new();
            List<Vector4> halfTangents = new();
            List<Vector2> halfUvs = new();
            int[] triangles = new int[sourceTriangles.Length];
            for (int i = 0; i < sourceTriangles.Length; i++)
            {
                int index = sourceTriangles[i];
                if (!remap.TryGetValue(index, out int mapped))
                {
                    mapped = halfVertices.Count;
                    remap[index] = mapped;
                    halfVertices.Add(vertices[index]);
                    if (normals.Length > 0)
                        halfNormals.Add(normals[index]);
                    if (tangents.Length > 0)
                        halfTangents.Add(tangents[index]);
                    if (flatUv.HasValue)
                        halfUvs.Add(flatUv.Value);
                    else if (uvs.Length > 0)
                        halfUvs.Add(uvs[index]);
                }

                triangles[i] = mapped;
            }

            half.SetVertices(halfVertices);
            half.SetNormals(halfNormals);
            half.SetTangents(halfTangents);
            half.SetUVs(0, halfUvs);
            half.SetTriangles(triangles, 0);
            half.RecalculateBounds();
            half.UploadMeshData(markNoLongerReadable: false);

            HalfMeshes[(source, submesh, flatUv)] = half;
            return half;
        }

        /// <summary>Copies render settings from the source tile renderer onto a half.</summary>
        internal static void CopyRendererSettings(Renderer from, Renderer to)
        {
            to.shadowCastingMode = from.shadowCastingMode;
            to.receiveShadows = from.receiveShadows;
            to.renderingLayerMask = from.renderingLayerMask;
            to.lightProbeUsage = from.lightProbeUsage;
            to.reflectionProbeUsage = from.reflectionProbeUsage;
            to.staticShadowCaster = from.staticShadowCaster;
        }
    }
}
