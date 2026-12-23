using System;
using System.Collections.Generic;
using SS3D.Attributes;
using SS3D.Systems.Entities;
using SS3D.Systems.Health;
using SS3D.Systems.Inventory.Containers;
using SS3D.Systems.Inventory.Items;
using SS3D.Systems.Tile;
using UnityEngine;

namespace SS3D.Systems.Cleaning
{
    /// <summary>
    /// Cleaner foam washing who and what stands in it (cleaning.md §3, /tg/ <c>foam/process</c> and <c>atom/wash</c>): people,
    /// with the clothes that show on them and what they hold, and loose items on the floor. The server washes off what is
    /// synced, a gib's blood is each client's own look, so each client washes that itself as its own foam gets there
    /// (<see cref="CleanerFoamView"/>). What is worn under something, packed away or up on a table stays as it is.
    /// </summary>
    internal static class FoamBath
    {
        /// <summary>Seconds between two washes of a tile, for who walks in later.</summary>
        internal const float Every = 0.5f;

        /// <summary>Feet, or an item's underside, this far over or under the foam's floor (m) are not in it.</summary>
        internal const float Depth = 0.6f;

        [RoundScoped]
        private static readonly Collider[] Hits = new Collider[128];

        [RoundScoped]
        private static readonly HashSet<GameObject> Washed = new();

        private static readonly int Layers = LayerMask.GetMask("Items", "Characters", "BodyParts");

        /// <summary>Server: takes the dirt off the soles and the soot off the clothes of all that stand on <paramref name="tile"/>.</summary>
        public static void ServerWash(Vector2Int tile, float floor) => Wash(tile, floor, true);

        /// <summary>Client: takes a gib's blood off all that stand on <paramref name="tile"/>.</summary>
        public static void ClientWash(Vector2Int tile, float floor) => Wash(tile, floor, false);

        private static void Wash(Vector2Int tile, float floor, bool asServer)
        {
            int count = Physics.OverlapBoxNonAlloc(new Vector3(tile.x, floor + (Depth * 0.5f), tile.y),
                new Vector3(0.5f, Depth * 0.5f, 0.5f), Hits, Quaternion.identity, Layers, QueryTriggerInteraction.Collide);
            Washed.Clear();
            for (int i = 0; i < count; i++)
            {
                Entity person = Hits[i].GetComponentInParent<Entity>();
                if (person != null)
                {
                    if (Washed.Add(person.gameObject) && Mathf.Abs(person.transform.position.y - floor) < Depth)
                    {
                        WashPerson(person, asServer);
                    }

                    continue;
                }

                Item item = Hits[i].GetComponentInParent<Item>();
                if (item != null && item.Container == null && Washed.Add(item.gameObject) && Hits[i].bounds.min.y - floor < Depth)
                {
                    WashItem(item, asServer);
                }
            }

            Washed.Clear();
        }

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

        private static void WashItem(Item item, bool asServer)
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
