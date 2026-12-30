#if UNITY_EDITOR
using System;
using System.Collections;
using System.Linq;
using SS3D.Core;
using SS3D.Data.Generated;
using SS3D.Interactions;
using SS3D.Systems.Atmospherics;
using SS3D.Systems.Audio;
using SS3D.Systems.Combat;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid.Body;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.ScreenEffects;
using SS3D.Systems.Settings;
using SS3D.Systems.Tile;
using SS3D.Systems.Tile.Connections;
using SS3D.Systems.Vision;
using SS3D.Tests.Recording;
using UnityEngine;
using UnityEngine.InputSystem;
using AudioType = SS3D.Systems.Audio.AudioType;

namespace SS3D.Tests.Recordings
{
    /// <summary>
    /// Flashbangs (combat.md §5): thrown at someone while you wear the gear for it, and caught in one yourself: close, far, with
    /// only sunglasses, and behind a wall. The view and the ears are the player's own, so the game view tells most of it.
    /// </summary>
    public sealed class FlashbangRecording : Recording.Recording
    {
        // RuntimeStation's Crew Quarters: open floor from x 5 to 15 and z -12 to -2; the east wall's face is at x 16.5.
        private static readonly Vector3 OpenFloor = new(7f, 0f, -7f);
        private static readonly Vector3 AtWall = new(15.5f, 0f, -11f);
        private static readonly ContainerType[] Gear = { ContainerType.Glasses, ContainerType.Mask, ContainerType.Head, ContainerType.EarLeft, ContainerType.EarRight };

        private const float Away = 2.3f;

        /// <summary>The jukebox's first song (Title1), which this plays from a boombox: that one is an item and has no songs.</summary>
        private const string Song = "ec8b849764a7e9147b2a565f81a1ca42";

        private Entity _person;
        private Flashbang _flashbang;
        private Item _boombox;
        private Item _crowbar;
        private Light _lamp;

        protected override void Script()
        {
            Scene("Thrown at someone, in the right gear", OpenFloor, ReadyToThrow, ThrowIt,
                new Shot("Side", 90f, 10f, 3.4f, Away * 0.75f), new Shot("Behind the thrower", -145f, 22f, 3f, Away * 0.6f), Shot.GameView);
            Scene("Caught at 2 metres", OpenFloor, () => ReadyToBeCaught(2f), () => Caught("Blind, deaf and down", 13.5f), Shot.GameView, Shot.Front);
            Scene("The same with Dark flashes on", OpenFloor, () => ReadyToBeCaught(2f, dark: true), () => Caught("Dark flashes: the view goes dark instead", 8f), Shot.GameView);
            Scene("Caught at 6 metres", OpenFloor, () => ReadyToBeCaught(6f), () => Caught("Half blind, and what was held is dropped", 4f), Shot.GameView, Shot.Front);
            Scene("Sunglasses only", OpenFloor, () => ReadyToBeCaught(2f, Items.Sunglasses), () => Caught("They see, but fall and hear nothing", 6f), Shot.GameView, Shot.Front);
            Scene("Behind a wall", AtWall, ReadyBehindAWall, () => Caught("Nothing happens to them", 2.5f),
                new Shot("Over the wall", 90f, 50f, 5f, 1.2f), Shot.GameView);
        }

        private IEnumerator ReadyToThrow()
        {
            yield return Ready();
            Wear(Body, Items.Sunglasses, ContainerType.Glasses);
            Wear(Body, Items.HeadsetSecurity, ContainerType.EarLeft);
            _person = Person(Away);
            yield return Hold(0.2f);
            TakeOff(_person);
            _crowbar = PutInHand(_person, Items.Crowbar);
            Light(_person.transform.position);
            _flashbang = Give(Items.Flashbang).GetComponent<Flashbang>();
        }

        private IEnumerator ThrowIt()
        {
            Player.Aim = () => _person.transform.position + (Forward * -0.6f);
            yield return Hold(0.3f);
            Say("Primes a flashbang: five seconds");
            _flashbang.ServerPrime(Body.NetworkObject);
            yield return Hold(1.3f);
            Say("Throws it");
            yield return Player.Tap(Key.R);
            yield return Hold(0.6f);
            yield return Player.Click();
            yield return WaitForBang();
            Say("They fall and drop their crowbar; sunglasses and a security headset save the thrower", replay: true);
            yield return Hold(3.2f);
        }

        /// <summary>Stands the player in front of a primed flashbang <paramref name="metres"/> away, a wrench in hand and music playing.</summary>
        private IEnumerator ReadyToBeCaught(float metres, string glasses = null, bool dark = false)
        {
            yield return Ready();
            SubSystems.Get<PlayerSettingsSubSystem>().SetDarkFlashes(dark);
            if (glasses != null)
            {
                Wear(Body, glasses, ContainerType.Glasses);
            }

            Give(Items.Wrench);
            _boombox = OnFloor(Items.Boombox, -1.3f);
            _flashbang = OnFloor(Items.Flashbang, metres).GetComponent<Flashbang>();
            yield return Hold(1f);
            SubSystems.Get<AudioSubSystem>().PlayAudioSource(AudioType.Music, Song, _boombox.transform.position, _boombox.NetworkObject,
                false, 0.7f, 1f, 4f, 18f, 12f);
            _flashbang.ServerPrime(null);
            yield return Hold(1.4f);
        }

        private IEnumerator Caught(string text, float seconds)
        {
            Say("A primed flashbang");
            yield return WaitForBang();
            Say(text, replay: true);
            yield return Hold(seconds);
            if (seconds > 10f)
            {
                Say("The music comes back");
                yield return Hold(1.5f);
            }

            StopMusic();
            SubSystems.Get<PlayerSettingsSubSystem>().SetDarkFlashes(false);
        }

        /// <summary>Hands the pooled source back before the boombox goes, or it goes with it.</summary>
        private void StopMusic()
        {
            if (_boombox != null)
            {
                SubSystems.Get<AudioSubSystem>().StopAudioSource(_boombox.NetworkObject);
                _boombox = null;
            }
        }

        private IEnumerator ReadyBehindAWall()
        {
            yield return Ready();
            Give(Items.Wrench);
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItemAtRest(Items.Flashbang, OutOfSight(), 0f);
            _flashbang = item.GetComponent<Flashbang>();
            yield return Hold(1f);
            _flashbang.ServerPrime(null);
            yield return Hold(1.4f);
        }

        private IEnumerator Ready()
        {
            yield return SetIntent(IntentType.Help);
            if (_flashbang != null)
            {
                ItemLifecycle.ServerDelete(_flashbang.GetComponent<Item>());
            }

            // Dropped too far out for the studio to sweep it up.
            if (_crowbar != null)
            {
                ItemLifecycle.ServerDelete(_crowbar);
            }

            TakeOff(Body);
            Light(Body.transform.position + (Vector3.back * 50f));
            if (Body.GetComponent<OutsideEyes>() == null)
            {
                Body.gameObject.AddComponent<OutsideEyes>();
            }
        }

        private IEnumerator WaitForBang() => WaitFor(() => _flashbang == null || !_flashbang.IsSpawned, "the flashbang goes off", 7f);

        /// <summary>The nearest floor with air that the player can't see from where they stand.</summary>
        private Vector3 OutOfSight()
        {
            Vector3 feet = Body.transform.position;
            Vector3 eye = feet + (Vector3.up * VisionOccluder.EyeHeight);
            AtmosSubSystem atmos = SubSystems.Get<AtmosSubSystem>();
            Vector3 found = Enumerable.Range(-6, 13).SelectMany(x => Enumerable.Range(-6, 13).Select(z => new Vector3(Mathf.Round(feet.x) + x, feet.y, Mathf.Round(feet.z) + z)))
                .Where(at => HumanoidSpaceSupport.GetDeckAt(at) == HumanoidSupportState.Supported
                    && atmos.Simulation.GetCellPressure(TileMaps.TileUnder(at)) > 50f
                    && !VisionLineOfSight.HasSight(at + (Vector3.up * VisionOccluder.EyeHeight), eye))
                .OrderBy(at => (at - feet).sqrMagnitude).First();
            Debug.Log($"[FlashbangRecording] out of sight at {found}, {(found - feet).magnitude:F1} m away");
            return found;
        }

        /// <summary>The studio's own light is over the player.</summary>
        private void Light(Vector3 feet)
        {
            if (_lamp == null)
            {
                _lamp = new GameObject("Studio light on whoever is hit").AddComponent<Light>();
                _lamp.type = LightType.Point;
                _lamp.range = 6f;
                _lamp.intensity = 4f;
            }

            _lamp.transform.position = feet + new Vector3(-0.6f, 2.6f, -1.2f);
        }

        private static void TakeOff(Entity body)
        {
            foreach (AttachedContainer worn in body.GetComponent<HumanInventory>().Containers.Where(worn => Gear.Contains(worn.ContainerType)))
            {
                foreach (Item item in worn.Items.ToList())
                {
                    ItemLifecycle.ServerDelete(item);
                }
            }
        }

        private static void Wear(Entity body, string item, ContainerType slot) =>
            SubSystems.Get<ItemSubSystem>().SpawnItemInContainer(item,
                body.GetComponent<HumanInventory>().Containers.First(worn => worn.ContainerType == slot));

        private static Item PutInHand(Entity body, string asset)
        {
            Item item = SubSystems.Get<ItemSubSystem>().SpawnItem(asset, body.transform.position, Quaternion.identity);
            if (!body.GetComponent<Hands>().SelectedHand.Container.AddItem(item))
            {
                throw new InvalidOperationException($"{item.name} did not go in the hand");
            }

            return item;
        }

        /// <summary>
        /// The white and the blur are in the player's own eyes. A camera standing beside them has neither, so the angles that
        /// aren't the game view go without what the body feels, as the map editor's camera does.
        /// </summary>
        private sealed class OutsideEyes : MonoBehaviour
        {
            private bool _outside;

            private void Update()
            {
                bool outside = SubSystems.TryGet(out VisionSubSystem vision) && vision.State == VisionState.Suppressed;
                if (outside != _outside && SubSystems.TryGet(out ScreenEffectsSubSystem effects))
                {
                    _outside = outside;
                    effects.SetGameplayFeedbackSuppressed(outside);
                }
            }
        }
    }
}
#endif
