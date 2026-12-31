#if UNITY_EDITOR
using System;
using System.Collections;
using SS3D.Core;
using SS3D.Interactions;
using SS3D.Systems.Tile;
using SS3D.Tests.Recording;
using UnityEngine;

namespace SS3D.Tests.Recordings
{
    /// <summary>Knocking on glass (construction.md §7): a window, a thin pane, and the punch the same click is in harm.</summary>
    public sealed class WindowKnockRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2. The glass stands in the middle of it, someone behind.
        private const float Z = -7f;
        private static readonly Vector3 Mark = new(7.7f, 0f, Z);
        private static readonly Vector3 Cell = new(9f, 0f, Z);
        private static readonly Shot[] Angles = { new("Side", 100f, 8f, 2.9f, 0.5f), new("Behind", -140f, 18f, 2.9f, 0.5f), Shot.GameView };

        private string _built;

        protected override void Script()
        {
            Scene("Knock on a window", Mark, () => Ready("DualGridSteelWindow", TileLayer.Turf, IntentType.Help), () => Knock(8.5f), Angles);
            Scene("In harm it is a punch", Mark, () => Ready("DualGridSteelWindow", TileLayer.Turf, IntentType.Harm), Punch, Angles);
            Scene("Knock on a glass pane", Mark, () => Ready("GlassPane", TileLayer.GlassPane, IntentType.Help), () => Knock(8.5f), Angles);
        }

        private IEnumerator Ready(string tile, TileLayer layer, IntentType intent)
        {
            yield return SetIntent(intent);
            UseRightHand();
            Build(tile, layer);
            Person(2.6f);
            yield return Hold(0.3f);
        }

        /// <summary>Three of them side by side, across the body's way.</summary>
        private void Build(string tile, TileLayer layer)
        {
            if (_built == tile)
            {
                return;
            }

            _built = tile;
            IConstructionService construction = SubSystems.Get<TileSubSystem>().Construction;
            for (int i = -1; i <= 1; i++)
            {
                Vector3 cell = Cell + (Vector3.forward * i);
                construction.TryClearTile(cell, TileLayer.Turf, Direction.North);
                if (!construction.TryPlaceTile((TileObjectSo)SubSystems.Get<TileSubSystem>().GetAsset(tile), cell, layer == TileLayer.GlassPane ? Direction.West : Direction.North,
                        replaceExisting: true, skipBuildCheck: true).Success)
                {
                    throw new InvalidOperationException($"{tile} was not placed");
                }
            }
        }

        private IEnumerator Knock(float glass)
        {
            Player.Aim = () => new Vector3(glass, 1.45f, Z);
            yield return Hold(0.5f);
            Say("Click a window with an empty hand: a knock", replay: true);
            yield return Player.Click();
            yield return Hold(1.2f);
            Say("And again");
            yield return Player.Click();
            yield return Hold(1.4f);
        }

        private IEnumerator Punch()
        {
            Player.Aim = () => new Vector3(8.5f, 1.45f, Z);
            yield return Hold(0.5f);
            Say("In harm the same click is a punch", replay: true);
            yield return Player.Click();
            yield return Hold(1.8f);
        }
    }
}
#endif
