using SS3D.Systems.Tile.GasMarkers;
using SS3D.Systems.Tile.MapEditor;
using SS3D.Systems.Tile.MapEditor.Gases;
using SS3D.Systems.Tile.MapEditor.Liquids;
using SS3D.Systems.Tile.SpawnPoints;
using UnityEngine;

namespace SS3D.Systems.Tile.TileMapCreator
{
    /// <summary>
    /// The pin ghost for map editor markers (spawn points, starting air), which have no prefab of their own: a stem and a
    /// head, coloured by the marker's kind. A liquid's is the ball a click places, and a gas's the cloud.
    /// </summary>
    internal static class ConstructionMarkerGhost
    {
        /// <param name="amounts">How much liquid the ball of a liquid holds, and gas the cloud of a gas.</param>
        public static GameObject Create(Vector3 position, string markerAssetName, IMapEditorAmounts amounts)
        {
            var root = new GameObject("MarkerHologram");
            root.transform.position = position + Vector3.up * 0.15f;

            if (MapEditorLiquidCatalog.TryDecode(markerAssetName, out _))
            {
                float litres = amounts.LiquidLitres;
                GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                ball.transform.SetParent(root.transform, false);
                ball.transform.localScale = Vector3.one * (2f * MapEditorLiquids.BallRadius(litres));
                ball.transform.localPosition = Vector3.up * MapEditorLiquids.BallHeight(litres);
                Object.Destroy(ball.GetComponent<Collider>());
                return root;
            }

            if (MapEditorGasCatalog.TryDecode(markerAssetName, out string gasId))
            {
                var cloud = new GameObject("Cloud");
                cloud.transform.SetParent(root.transform, false);
                cloud.transform.localScale = Vector3.one * MapEditorGases.CloudRadius(amounts.GasMoles);
                cloud.transform.localPosition = Vector3.up * (MapEditorGases.CloudHeight - 0.15f);
                Color shade = MapEditorGasCloudShape.Shade(MapEditorGasCatalog.ColorOf(gasId), MapEditorGasCloudShape.FloatingAlpha);
                MapEditorGases.Shape?.Build(cloud.transform, shade);
                return root;
            }

            GameObject stem = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            stem.transform.SetParent(root.transform, false);
            stem.transform.localScale = new Vector3(0.08f, 0.45f, 0.08f);
            stem.transform.localPosition = Vector3.up * 0.45f;
            Object.Destroy(stem.GetComponent<Collider>());

            GameObject head = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            head.transform.SetParent(root.transform, false);
            head.transform.localScale = Vector3.one * 0.28f;
            head.transform.localPosition = Vector3.up * 0.95f;
            Object.Destroy(head.GetComponent<Collider>());

            Color color = ColorOf(markerAssetName);
            Tint(stem, color);
            Tint(head, color);
            if (MapEditorSpawnCatalog.TryDecode(markerAssetName, out SpawnPointKind kind, out _, out _) && kind != SpawnPointKind.PatrolBeacon)
            {
                // The placed pin's pointer, so the side it faces shows before the click.
                GameObject facing = GameObject.CreatePrimitive(PrimitiveType.Cube);
                facing.transform.SetParent(root.transform, false);
                facing.transform.localScale = new Vector3(0.08f, 0.08f, 0.35f);
                facing.transform.localPosition = new Vector3(0f, 0.2f, 0.25f);
                Object.Destroy(facing.GetComponent<Collider>());
                Tint(facing, color);
                DockGhost.AddTo(root, kind);
            }

            return root;
        }

        private static Color ColorOf(string markerAssetName)
        {
            if (MapEditorGasMarkerCatalog.TryDecode(markerAssetName, out GasMarkerKind gasKind))
            {
                Color color = MapEditorGasMarkerCatalog.PinColor(gasKind);
                color.a = 0.7f;
                return color;
            }

            if (!MapEditorSpawnCatalog.TryDecode(markerAssetName, out SpawnPointKind kind, out _, out _)
                || kind == SpawnPointKind.Job)
                return new Color(0.25f, 0.75f, 1f, 0.7f);

            return kind switch
            {
                SpawnPointKind.PatrolBeacon => new Color(1f, 0.82f, 0.2f, 0.7f),
                SpawnPointKind.DeliveryBeacon => new Color(1f, 0.55f, 0.15f, 0.7f),
                SpawnPointKind.EvacDock => new Color(0.35f, 0.9f, 0.5f, 0.7f),
                SpawnPointKind.CargoDock => new Color(0.8f, 0.6f, 0.35f, 0.7f),
                _ => new Color(1f, 0.35f, 0.25f, 0.7f),
            };
        }

        private static void Tint(GameObject go, Color color)
        {
            var renderer = go.GetComponent<MeshRenderer>();
            if (renderer == null)
                return;

            Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null)
                shader = Shader.Find("Unlit/Color");
            if (shader == null)
                shader = Shader.Find("Sprites/Default");

            Material material = new(shader);
            material.color = color;
            renderer.sharedMaterial = material;
        }
    }
}
