using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using FishNet;
using SS3D.Core;
using SS3D.Rendering.URP;
using SS3D.Systems.Entities;
using SS3D.Systems.Liquids;
using SS3D.Systems.Screens;
using SS3D.Systems.Substances;
using SS3D.Systems.Tile;
using UnityEngine;
using Object = UnityEngine.Object;

namespace SS3D.Systems.Testing
{
    /// <summary>
    /// The test script's <c>liquid_looks</c> step (Documents/plans/floor-liquid-looks.plan.md): pours each floor liquid in
    /// turn on open floor near the host, as a small splash, a pool, the pool half dried and the pool dried, and shoots each
    /// from above, at the game camera's turn and again turned 90°, into one sheet. A row a liquid, in the order given; each
    /// pair of pictures is one moment from the two turns, so a look that follows the camera shows as a difference between
    /// them. The pictures are of the screen, as a player sees it, with the host's own body hidden: its middle, clear of the
    /// HUD round its edges.
    /// </summary>
    [ReagentIdBoundary("reads liquids' ids from the test script")]
    internal static class LiquidLookAutomation
    {
        // Pixels a picture, and pictures across: splash, pool, half dried and dried, each from two turns.
        private const int Width = 400;
        private const int Height = 300;
        private const int Columns = 8;

        // Screen pixels to a picture's: the picture is the middle 1000 × 750 of a 1080p screen.
        private const float ScreenPerPixel = 2.5f;

        // Litres of the splash and of the pool, and seconds each is left to spread before it is shot.
        private const float SplashLitres = 0.4f;
        private const float PoolLitres = 2.5f;
        private const float SplashSeconds = 3f;
        private const float PoolSeconds = 6f;

        // Tiles round the host searched for open floor, and tiles round the spot that must be floor so no wall stands
        // between it and the camera.
        private const int SearchReach = 10;
        private const int OpenReach = 2;

        // Metres the camera stands off what it shoots, and its slant down from level: steeper than the game's, so a wall
        // a few tiles off doesn't hide it.
        private const float SplashDistance = 2.2f;
        private const float PoolDistance = 3.6f;
        private const float Pitch = 62f;

        // Seconds the client is given to show a change the server made at once (drying, clearing).
        private const float ShownSeconds = 3f;

        // The deep flood: seconds it is left to spread, metres the far shot stands off, and the wade stirring it, metres
        // a second over this many metres.
        private const float DeepSeconds = 12f;
        private const float RunningSeconds = 1.5f;
        private const float DeepDistance = 6f;
        private const float WadeSpeed = 1.4f;
        private const float WadeLength = 3f;

        /// <summary>
        /// &lt;sheet png path&gt; &lt;litres&gt;: water poured over the 3 × 3 tiles round the spot, shot far while it runs
        /// out, then left to stand deep and shot near, then stirred by a body wading across (the waves only, no body drawn) and shot near and close.
        /// </summary>
        public static IEnumerator Deep(string path, float litres)
        {
            if (!InstanceFinder.IsServerStarted || !InstanceFinder.IsClientStarted
                || !SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own)
                || Camera.main == null)
            {
                throw new InvalidOperationException("liquid_deep pours on the server and draws on the client: run it on a host, embarked.");
            }

            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            Shots shots = new(Camera.main, own, 1);
            Directory.CreateDirectory(Path.GetDirectoryName(path) ?? ".");
            shots.Hold();
            try
            {
                shots.Row = 0;
                yield return Clear(liquids);
                for (int i = 0; i < 9; i++)
                {
                    liquids.Moves.Pour(shots.Spot + new Vector3(i % 3 - 1, 0f, i / 3 - 1), MatterSite.External(MatterAccount.Admin), CoreReagents.Water, litres / 9f);
                }

                yield return new WaitForSeconds(RunningSeconds);
                yield return shots.Shoot(DeepDistance, 0);
                yield return new WaitForSeconds(DeepSeconds);
                yield return shots.Shoot(PoolDistance, 2);

                Vector3 from = shots.Spot + new Vector3(-WadeLength * 0.5f, 0f, 0.3f);
                FloorLiquidWaves.Drop(from, 0.2f);
                for (float walked = 0f; walked < WadeLength; walked += WadeSpeed * Time.deltaTime)
                {
                    FloorLiquidWaves.Push(from + new Vector3(walked, 0f, 0f), new Vector2(WadeSpeed, 0f));
                    yield return null;
                }

                yield return shots.Shoot(PoolDistance, 4);
                yield return shots.Shoot(SplashDistance, 6);
            }
            finally
            {
                shots.Release();
            }

            yield return Clear(liquids);
            File.WriteAllBytes(path, shots.EncodeSheet());
            Debug.Log($"[liquid-looks] wrote {path}");
        }

        /// <summary>
        /// &lt;sheet png path&gt; &lt;reagent&gt;...: the sheet of those liquids, and each liquid's row on its own beside it. The
        /// pictures' order is written beside it too, in a text file of the same name.
        /// </summary>
        public static IEnumerator Sheet(string path, IReadOnlyList<string> reagents)
        {
            if (!InstanceFinder.IsServerStarted || !InstanceFinder.IsClientStarted
                || !SubSystems.Get<EntitySubSystem>().TryGetOwnedEntity(InstanceFinder.ClientManager.Connection, out Entity own))
            {
                throw new InvalidOperationException("liquid_looks pours on the server and draws on the client: run it on a host, embarked.");
            }

            FloorLiquidSubSystem liquids = SubSystems.Get<FloorLiquidSubSystem>();
            Camera camera = Camera.main;
            if (camera == null || FloorLiquidKinds.Current is not { } kinds)
            {
                throw new InvalidOperationException("liquid_looks needs the game camera and the floor liquids.");
            }

            Shots shots = new(camera, own, reagents.Count);
            List<string> order = new();
            string folder = Path.GetDirectoryName(path) ?? ".";
            Directory.CreateDirectory(folder);
            shots.Hold();
            try
            {
                for (int row = 0; row < reagents.Count; row++)
                {
                    string reagent = reagents[row];
                    if (!kinds.TryGetKind(reagent, out byte kind))
                    {
                        throw new InvalidOperationException($"liquid_looks: no floor liquid called '{reagent}'.");
                    }

                    float drySeconds = kinds.Reagent(kind).Floor.DrySeconds;
                    shots.Row = reagents.Count - 1 - row;
                    order.Add(reagent);

                    yield return Clear(liquids);
                    liquids.Moves.Pour(shots.Spot, MatterSite.External(MatterAccount.Admin), FloorLiquidKinds.ReagentOf(kind), SplashLitres);
                    yield return new WaitForSeconds(SplashSeconds);
                    yield return shots.Shoot(SplashDistance, 0);

                    yield return Clear(liquids);
                    liquids.Moves.Pour(shots.Spot, MatterSite.External(MatterAccount.Admin), FloorLiquidKinds.ReagentOf(kind), PoolLitres);
                    yield return new WaitForSeconds(PoolSeconds);
                    yield return shots.Shoot(PoolDistance, 2);

                    Age(liquids, drySeconds * 0.35f);
                    yield return new WaitForSeconds(ShownSeconds);
                    yield return shots.Shoot(PoolDistance, 4);

                    Age(liquids, drySeconds);
                    yield return new WaitForSeconds(ShownSeconds);
                    yield return shots.Shoot(PoolDistance, 6);

                    File.WriteAllBytes(Path.Combine(folder, $"{Path.GetFileNameWithoutExtension(path)}_{reagent}.png"), shots.EncodeStrip());
                }
            }
            finally
            {
                shots.Release();
            }

            yield return Clear(liquids);
            File.WriteAllBytes(path, shots.EncodeSheet());
            File.WriteAllText(Path.ChangeExtension(path, ".txt"),
                "Rows, top down: " + string.Join(", ", order) + "\nColumns: splash, pool, half dried, dried; each at the camera's turn, then turned 90°\n");
            shots.Dispose();
            Debug.Log($"[liquid-looks] wrote {path}");
        }

        private static IEnumerator Clear(FloorLiquidSubSystem liquids)
        {
            liquids.ServerClear();
            yield return new WaitForSeconds(ShownSeconds);
        }

        // Lets drying time pass over the floor at once. The run is a test tool, so it reaches the server's tiles itself
        // rather than the game offering a way to age them.
        private static void Age(FloorLiquidSubSystem liquids, float seconds)
        {
            const BindingFlags flags = BindingFlags.NonPublic | BindingFlags.Instance;
            object tiles = typeof(FloorLiquidSubSystem).GetField("_tiles", flags)?.GetValue(liquids)
                           ?? throw new InvalidOperationException("liquid_looks: the floor liquids have no tiles to age.");
            tiles.GetType().GetMethod("Age", BindingFlags.Public | BindingFlags.Instance)?.Invoke(tiles, new object[] { seconds });
        }

        // The nearest floor tile to a point with floor all round it, so a pool spreads evenly and no wall hides it.
        private static Vector3 OpenFloor(Vector3 point)
        {
            TileSubSystem tiles = SubSystems.Get<TileSubSystem>();
            ITileQueryService query = tiles.QueryService;
            int map = tiles.CurrentMap.MapId;
            Vector2Int home = query.WorldToTile(point, map).Grid;
            Vector2Int best = home;
            float nearest = float.MaxValue;
            for (int x = -SearchReach; x <= SearchReach; x++)
            {
                for (int y = -SearchReach; y <= SearchReach; y++)
                {
                    Vector2Int grid = home + new Vector2Int(x, y);
                    if (x * x + y * y < nearest && IsOpen(query, map, grid))
                    {
                        nearest = x * x + y * y;
                        best = grid;
                    }
                }
            }

            Vector3 middle = query.TileToWorld(new TileCoord(map, best));
            middle.y = point.y;
            return middle;
        }

        private static bool IsOpen(ITileQueryService query, int map, Vector2Int middle)
        {
            for (int x = -OpenReach; x <= OpenReach; x++)
            {
                for (int y = -OpenReach; y <= OpenReach; y++)
                {
                    if (!query.TryGetOccupancy(new TileCoord(map, middle + new Vector2Int(x, y)), out TileOccupancy occupancy)
                        || !occupancy.HasPlenum || occupancy.HasWall || occupancy.IsDoor)
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        /// <summary>The sheet being shot, and what is set aside while it is: the camera's follow and the host's body.</summary>
        private sealed class Shots
        {
            private readonly Camera _camera;
            private readonly CameraFollow _follow;
            private readonly Renderer[] _body;
            private readonly Texture2D _sheet;
            private readonly Texture2D _strip;
            private readonly Vector3 _slant;
            private Vector3 _position;
            private Quaternion _rotation;

            public Shots(Camera camera, Entity own, int rows)
            {
                _camera = camera;
                _follow = camera.GetComponentInParent<CameraFollow>();
                _body = own.GetComponentsInChildren<Renderer>();
                _sheet = new Texture2D(Width * Columns, Height * rows, TextureFormat.RGBA32, false);
                _strip = new Texture2D(Width * Columns, Height, TextureFormat.RGBA32, false);
                Transform host = own.transform;
                Spot = OpenFloor(host.position);
                Vector3 back = Vector3.ProjectOnPlane(camera.transform.position - host.position, Vector3.up).normalized;
                _slant = Quaternion.AngleAxis(Pitch, Vector3.Cross(back, Vector3.up)) * back;
                Debug.Log($"[liquid-looks] spot {Spot}, camera slant {_slant}");
            }

            /// <summary>The middle of the open floor tile it pours on.</summary>
            public Vector3 Spot { get; }

            /// <summary>The sheet's row being shot, counted up from the bottom, as a texture's rows are.</summary>
            public int Row { get; set; }

            /// <summary>Takes the camera from its follow, and hides the host's body, until <see cref="Release"/>.</summary>
            public void Hold()
            {
                Transform view = _camera.transform;
                _position = view.position;
                _rotation = view.rotation;
                if (_follow != null)
                {
                    _follow.enabled = false;
                }

                SetBodyShown(false);
            }

            public void Release()
            {
                _camera.transform.SetPositionAndRotation(_position, _rotation);
                if (_follow != null)
                {
                    _follow.enabled = true;
                }

                SetBodyShown(true);
            }

            /// <summary>Shoots the spot from this far off at the camera's turn and turned 90°, into this column and the next.</summary>
            public IEnumerator Shoot(float distance, int column)
            {
                for (int turn = 0; turn < 2; turn++)
                {
                    Transform view = _camera.transform;
                    view.position = Spot + Quaternion.Euler(0f, turn * 90f, 0f) * _slant * distance;
                    view.LookAt(Spot);
                    // A frame for the floor liquid's late mesh build and the camera's motion blur to catch up, then the next
                    // drawn whole.
                    yield return null;
                    yield return null;
                    yield return new WaitForEndOfFrame();
                    Texture2D screen = ScreenCapture.CaptureScreenshotAsTexture();
                    Color32[] picture = Shrink(screen);
                    Object.Destroy(screen);
                    _sheet.SetPixels32((column + turn) * Width, Row * Height, Width, Height, picture);
                    _strip.SetPixels32((column + turn) * Width, 0, Width, Height, picture);
                }
            }

            public byte[] EncodeStrip()
            {
                _strip.Apply();
                return _strip.EncodeToPNG();
            }

            public byte[] EncodeSheet()
            {
                _sheet.Apply();
                return _sheet.EncodeToPNG();
            }

            public void Dispose()
            {
                Object.Destroy(_sheet);
                Object.Destroy(_strip);
            }

            // The middle of the screen, ScreenPerPixel times the picture's size (less on a small screen), shrunk to the
            // picture's size by averaging.
            private static Color32[] Shrink(Texture2D screen)
            {
                Color32[] pixels = screen.GetPixels32();
                int across = screen.width;
                float scale = Mathf.Min(ScreenPerPixel, Mathf.Min((float)screen.width / Width, (float)screen.height / Height));
                int fromX = Mathf.FloorToInt((screen.width - Width * scale) * 0.5f);
                int fromY = Mathf.FloorToInt((screen.height - Height * scale) * 0.5f);
                int block = Mathf.Max(1, Mathf.FloorToInt(scale));
                Color32[] picture = new Color32[Width * Height];
                for (int y = 0; y < Height; y++)
                {
                    for (int x = 0; x < Width; x++)
                    {
                        int left = fromX + Mathf.FloorToInt(x * scale);
                        int bottom = fromY + Mathf.FloorToInt(y * scale);
                        int r = 0, g = 0, b = 0;
                        for (int dy = 0; dy < block; dy++)
                        {
                            for (int dx = 0; dx < block; dx++)
                            {
                                Color32 c = pixels[(bottom + dy) * across + left + dx];
                                r += c.r;
                                g += c.g;
                                b += c.b;
                            }
                        }

                        int count = block * block;
                        picture[y * Width + x] = new Color32((byte)(r / count), (byte)(g / count), (byte)(b / count), 255);
                    }
                }

                return picture;
            }

            private void SetBodyShown(bool shown)
            {
                foreach (Renderer renderer in _body)
                {
                    RendererHiding.Set(renderer, RendererHiding.Reason.Staged, !shown);
                }
            }
        }
    }
}
