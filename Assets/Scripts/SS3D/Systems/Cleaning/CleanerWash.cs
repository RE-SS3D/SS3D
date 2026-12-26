using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Entities;
using SS3D.Systems.Entities.Humanoid;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Space cleaner washing who and what it gets on (cleaning.md §3, /tg/ <c>atom/wash</c>): foam and a spray everyone and
    /// every loose item on a tile, a sink the hands or what they hold (<see cref="WashAtSinkInteraction"/>). A person is washed
    /// with the clothes that show on them and what they hold. The server washes off what is synced; a gib's blood is each
    /// client's own look, so each client washes that itself, as its own foam or spray gets there. What is worn under something
    /// or packed away stays as it is.
    /// </summary>
    internal static class CleanerWash
    {
        /// <summary>Feet, or an item's underside, this far over or under the foam's floor (m) are not in it.</summary>
        internal const float FoamDepth = 0.6f;

        /// <summary>How high over the floor a spray gets (m): what lies on a table too.</summary>
        internal const float SprayHeight = 1.9f;

        [RoundScoped]
        private static readonly Collider[] Hits = new Collider[128];

        [RoundScoped]
        private static readonly HashSet<GameObject> Washed = new();

        private static readonly ClothType[] Gloves = { ClothType.GloveLeft, ClothType.GloveRight };

        private static readonly int Layers = LayerMask.GetMask("Items", "Characters", "BodyParts");

        /// <summary>
        /// Washes all on <paramref name="tile"/> up to <paramref name="height"/> over its floor but <paramref name="spared"/>: on
        /// the server the dirt off soles and the soot off clothes, on a client a gib's blood.
        /// </summary>
        public static void WashTile(TileCoord tile, float floor, float height, bool asServer, Entity spared = null) =>
            Wash(tile, floor, height, asServer, spared, false, null);

        /// <summary>
        /// A floor buffer going over <paramref name="tile"/> (/tg/ <c>element/cleaning</c>): washes the small things and the people
        /// lying on it, and adds those people to <paramref name="washed"/>.
        /// </summary>
        public static void WashFloor(TileCoord tile, float floor, bool asServer, List<Entity> washed = null) =>
            Wash(tile, floor, FoamDepth, asServer, null, true, washed);

        private static void Wash(TileCoord tile, float floor, float height, bool asServer, Entity spared, bool lying, List<Entity> washed)
        {
            int count = Physics.OverlapBoxNonAlloc(TileMaps.CentreOf(tile, floor + (height * 0.5f)),
                new Vector3(0.5f, height * 0.5f, 0.5f), Hits, TileMaps.FrameOf(tile.MapId).ToWorld(Quaternion.identity), Layers, QueryTriggerInteraction.Collide);
            Washed.Clear();
            for (int i = 0; i < count; i++)
            {
                Entity person = Hits[i].GetComponentInParent<Entity>();
                if (person != null)
                {
                    if (person != spared && Washed.Add(person.gameObject) && Mathf.Abs(person.transform.position.y - floor) < FoamDepth
                        && (!lying || IsLying(person)))
                    {
                        WashPerson(person, asServer);
                        washed?.Add(person);
                    }

                    continue;
                }

                Item item = Hits[i].GetComponentInParent<Item>();
                if (item != null && item.Container == null && Washed.Add(item.gameObject) && Hits[i].bounds.min.y - floor < height
                    && (!lying || item.SizeClass <= SizeClass.Small))
                {
                    WashItem(item, asServer);
                }
            }

            Washed.Clear();
        }

        /// <summary>Washes a person's hands, or the gloves on them.</summary>
        public static void WashHands(Entity person, bool asServer)
        {
            bool gloved = false;
            if (person.TryGetComponent(out ClothesDisplayer clothes))
            {
                foreach (ClothType type in Gloves)
                {
                    Item glove = asServer ? clothes.ServerShownCloth(type) : clothes.TryGetShownCloth(type, out Item shown) ? shown : null;
                    if (glove != null)
                    {
                        gloved = true;
                        WashItem(glove, asServer);
                    }
                }
            }

            if (!gloved && !asServer && person.TryGetComponent(out CharacterSoot look))
            {
                look.WashHands();
            }
        }

        private static bool IsLying(Entity person) =>
            person.TryGetComponent(out Ragdoll body) && body.Presentation != BodyPresentationState.Locomotion;

        private static void WashPerson(Entity person, bool asServer)
        {
            if (person.TryGetComponent(out Hands hands))
            {
                foreach (Hand hand in hands.PlayerHands)
                {
                    if (hand != null && hand.ItemInHand != null)
                    {
                        WashItem(hand.ItemInHand, asServer);
                    }
                }
            }

            if (asServer)
            {
                if (person.TryGetComponent(out BodySoles soles))
                {
                    soles.ServerWash();
                }

                if (person.TryGetComponent(out ClothesDisplayer clothes))
                {
                    foreach ((ClothType _, Item worn) in clothes.ServerShownClothes())
                    {
                        if (worn != null)
                        {
                            WashItem(worn, true);
                        }
                    }
                }

                return;
            }

            if (person.TryGetComponent(out CharacterSoot look))
            {
                look.WashBlood();
            }
        }

        public static void WashItem(Item item, bool asServer)
        {
            if (!asServer)
            {
                GibSpatter.WashItem(item);
            }
            else if (item.TryGetComponent(out ClothSoot cloth))
            {
                BodySoles.ServerWashShoes(cloth);
                cloth.ServerWash();
            }
        }

        /// <summary>Scratch of the last query, so what it holds is no leak: dropped here, or it keeps a round's objects alive.</summary>
        [SessionReset(StateScope.Round)]
        private static int ForgetRound()
        {
            Array.Clear(Hits, 0, Hits.Length);
            Washed.Clear();
            return 0;
        }
    }
}
