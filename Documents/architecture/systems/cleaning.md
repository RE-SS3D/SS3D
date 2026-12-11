> Code paths: Assets/Scripts/SS3D/Systems/Cleaning/, Assets/Scripts/SS3D/Systems/Entities/Humanoid/SlipLaunch.cs
> Entry points: Mop, Sink, Spillable, BodyWaste, BodySoles, WetFloor, Slippery, SlipLaunch.ServerSlip, JanitorPrefabSetup, BodyWastePrefabSetup, BananaPrefabSetup
> Status: partial
> Verified: cf0add59d — 2026-12-11

# Cleaning and slipping

## Overview

What feet do on a dirty floor ([cleaning.md](../../design/cleaning.md) §2, §3): they carry liquid off and print it, get dirty, and slip. And what takes it away: the mop, its bucket and the sink. And what puts it there that isn't a wound: a bucket knocked over, and a body throwing up, peeing or pooping. The liquid itself is [liquids](liquids.md). The banana peel slips too. The janitorial cart, trash bags and wet floor signs are not built.

**Mopping.** A `Mop` holds its liquid in an ordinary `SubstanceContainer` (500 ml) with `PoursByHand` off, so it takes no Pour or Transfer. `MopFloorInteraction` ("Mop", 1.5 s) is offered on any floor, dirty or not, above Drop; with a dry mop it narrates `action.mop_is_dry` and ends. It takes 100 ml out of the mop and hands that mix to `FloorLiquidSubSystem.ServerMop`, which clears the tile and lays a film of it. `WetMopInteraction` ("Wet mop") fills the mop from a container with `MopBucket` on it, or at a `Sink` rinses it and fills it with water. A `Sink` also fills and empties the held container ("Fill with water", "Empty"): `OpenVessel` says which, anything with `PourOutExtension` that isn't locked. `CleaningSounds` plays /tg/'s slosh and tap.

**Spills.** `Spillable` sits on the bucket, next to its `SubstanceContainer`, and acts on the server. In a hand (`ContainerType.Hand`), it watches the holder's `Ragdoll`: when the body goes down (`IsKnockedDown` or `IsDowned`, from standing), it spills everything on the body's `StepVelocity`, or forward if it stood still. Picked up by a body already down, it waits for the next fall. In any other container it does nothing; the rest is while it lies loose (no `Item.Container`). Tilted past `_tipAngle` (65°), it spills everything. Thrown (`IThrowReleaseHandler.ServerOnThrown`), it spills everything at the first thing it touches; in practice the throw's spin tips it over in flight first. A hard knock (`_sloshSpeed`) slops out a share. A body whose feet come within `_reach` pushes it the way it was going, once until it steps away: at a walk low and gently, slopping out 8%, at a run at the rim, which knocks it over (`_knockSpeed`, `_kick`, `_bumpSlop`). A spill takes the liquid out of the container, finds where it comes down with `LiquidDrops.Land`, pours it there with `FloorLiquidSubSystem.ServerPour`, and sends one `ObserversSpill` so every peer throws the drops (`LiquidDrops.Splash`). It plays /tg/'s `splash.ogg`.

**Body waste.** `BodyWaste`, on every human, keeps a bladder and a bowel on the server that refill over 8 and 15 minutes. It throws up (`ServerVomit`, 0.3 L from the head bone) on its own when the body is conscious and `ToxinConcentration` is at least 0.25, at random, 40 s apart on average and never closer than 15 s. `HandWasteExtension`, on both hand prefabs, offers `PeeInteraction` (2.5 s) and `PoopInteraction` (1.5 s), aimed at the open container under the cursor (`OpenVessel`), or else, as source-only entries, at the floor. `WasteAim` resolves which from the event: a container's mouth (the top middle of its solid colliders), or a floor point within reach (`FloorLiquidGround.IsFloorAt`). Both are `IMetabolismInteraction`, so only the menu M opens shows them (`InteractionController.HandleMetabolism`, [interactions-runtime](interactions-runtime.md)); the right-click menu and the plain click leave them out. Both fly on `ThrowRules.LaunchVelocity` from the hips to the aim, 0.3 s a metre (0.18–0.5 s), and the drops live just that long, so they end at a container's mouth rather than falling through it. A pee is a stream: the server puts a quarter-second's worth at a time into the container or onto the floor at the aim, and every peer emits drops each frame until `ObserversStopStream`; moving cancels it. A poop puts the whole bowel there at once. What a container can't take is poured onto the floor at its mouth. Each narrates its action line (`action.throws_up`, `action.pees`, `action.poops`, or `action.pees_into` and `action.poops_into` with the container's name), or `action.no_need_to_go` to the player alone.

**The stroke.** The server tells everyone who mops where (`ObserversBeginStroke`). `MopStroke` then runs on that body, after the holds and the reach: it leans the back, takes the mop's `_visual` child out of the hand, sweeps its head over the tile in a figure of eight, and puts both hands on the shaft, or one if the other is full. The networked root stays in the hand, and the child goes back when the stroke ends.

**Soles.** `BodySoles`, on every human, listens on the server to the procedural gait's `FootLanded`. A foot that lands in a pool (`ServerTryUnderfoot`, not one dried past 0.6) fills its `Sole`; one that lands on a dry floor leaves a print (`ServerMark`) and the sole keeps 87% of what it had, so a step in a pool gives some 15 prints. A `Sole` holds two mixes: what still prints, and the dirt that stays. Kinds that dry up leave no dirt and rinse it. What is on the soles belongs to the footwear, not the body: the pair of `Sole`s hangs off the item's `ClothSoot` in a `ConditionalWeakTable` (Inventory can't use Liquids), and the body has a pair of its own for bare feet. A sealed suit counts as the footwear.

**Dirt on shoes.** The dirt is synced as one packed colour and level per foot: `ClothSoot.Soles` on shoes, a SyncVar on `BodySoles` for bare feet. `SoleDirtView` sends each worn shoe or foot renderer where its soles are, after the skeleton has posed, and `StationSoles.hlsl` colours what lies within a few centimetres of them. `ClothSoot` draws the same on shoes lying about. A renderer with no dirt costs one shader branch.

**Wet floors.** `BodySoles` also looks at the liquid under a body that moves faster than a shuffle. `WetFloor` holds the rule: water and its like slip above 1.2 times the walk speed, lube and ice from 0.6 m/s. The slippery part must be 0.04 L and 30% of the mix, and a stain dried past half slips nobody. Where there is no pool it looks for a mop's film (`ServerTryFilm`). `Galoshes` on the worn shoe stop `FloorLiquidSlip.Water` only. A slip goes through `SlipLaunch` like a peel's, and the body can't slip on that tile again before it has left it.

`Slippery` sits on an item. On the server it checks every standing body in `BodySoftContact.Bodies` each frame. A body whose feet come within reach of the item while it lies loose (no `Item.Container`) has **stepped on** it. If the body's server step velocity is at least a slow walk, `SlipLaunch.ServerSlip` floors it, and the item squishes on every peer, plays /tg/'s `Slip` (a careful step plays a soft `Splat`), skids away and narrates `action.slipped_on`. The skid is frictionless with linear damping (so it goes about `speed / damping` metres on any floor), ignores the slipper's own colliders so the falling body can't catch it, and stops dead when the item's friction comes back below `StopSpeed`. While it skids it slips nobody (`Slippery.Slips`'s `skidding`): bodies don't collide with items, so the skid would otherwise run under people who never walked onto it. A body it passes under still squishes it. A body has to step off before it can slip on the same item again. `SlipLaunch` picks a random `SlipStyle` (strength with a rare huge roll, a veer of the feet, a sideways roll, the flip's speed, 2.1–2.9 s down), calls the ragdoll's own `ServerKnockdown` (which applies `KnockdownPush`'s carried movement first), then throws the bones (legs forward and up, head back, a backward spin on the hips, random flailing above the hips). That works because the server runs the ragdoll physics and floors the body synchronously. Clients see the result through the body timeline's pose. `SquishVisual` squashes the item's `Visual` child on clients. The networked root and its collider never change.

## Start here

- `Systems/Cleaning/Mop.cs`, `MopStroke.cs` — the mop (ml a tile, seconds a tile on `Mop.prefab`), and the body working it
- `Systems/Cleaning/Interactions/` — `MopFloorInteraction`, `WetMopInteraction`, `FillAtSinkInteraction`, `EmptyIntoSinkInteraction`
- `Systems/Cleaning/Sink.cs`, `MopBucket.cs`, `Galoshes.cs` — on `Sink.prefab`, `Bucket.prefab`, `ShoeGaloshes.prefab`
- `Systems/Inventory/Containers/Editor/JanitorPrefabSetup.cs` — builds the mop, bucket and galoshes and wires the sink, on **SS3D → Inventory → Run Content Prefab Recipes**
- `Systems/Cleaning/Spillable.cs` — the bucket's tip, throw, knock and bump spills, and the spill when its holder falls
- `Systems/Cleaning/BodyWaste.cs`, `HandWasteExtension.cs`, `WasteAim.cs`, `Interactions/PeeInteraction.cs`, `PoopInteraction.cs` — throwing up, and peeing and pooping where M aims them
- `Systems/Entities/Editor/BodyWastePrefabSetup.cs` — puts `BodyWaste` on `Human.prefab` and `HandWasteExtension` on both hands, from **SS3D → Entities → Run All Human Prefab Recipes**
- `Systems/Cleaning/BodySoles.cs` — the gait's footfalls, prints, the wet floor slip; on `Human.prefab` through `FootstepContentSetup.WireHuman`
- `Systems/Cleaning/Sole.cs`, `SolePair.cs` — what one sole holds: `TreadIn`, `TryPrint`, `PackDirt`
- `Systems/Cleaning/WetFloor.cs` — which mixes slip, and who
- `Systems/Cleaning/SoleDirtView.cs` + `Simple Toon/Shaders/StationSoles.hlsl` — the dirt on shoes and bare feet
- `Systems/Cleaning/Slippery.cs` — stepping on, the slip decision, the squish RPC, the skid, sound and action line
- `Systems/Cleaning/SquishVisual.cs` — the client squash-and-stretch on a visual child, with the bottom held on the floor
- `Systems/Entities/Humanoid/SlipLaunch.cs` — `CanSlip`, `ServerSlip`, `PickStyle`, the feet-first launch numbers and their random ranges
- `Systems/Inventory/Containers/Editor/BananaPrefabSetup.cs` — builds `Banana` and `BananaPeel` from `Tools/export_item_meshes.py` output, on **SS3D → Inventory → Run Content Prefab Recipes**

(Paths under `Assets/Scripts/SS3D/`.)

## Extension points

- **Something else to wet a mop in** (the cart's bucket): add `MopBucket` beside its `SubstanceContainer`. **Another sink** (kitchen, shower): add `Sink`.
- **Something else that spills** (a mug, a beaker): add `Spillable` with `_mouth` at its rim. Throw-only spills (a bottle that only splashes when it breaks) want their own handler, not a `_tipAngle` of 180.
- **Another cause of throwing up** (drink, a punch to the gut): call `BodyWaste.ServerVomit`. Nothing may use Cleaning, so the caller has to live in Cleaning or reach it through an event of its own folder.
- **A better mop:** its capacity is on the `SubstanceContainer`, its ml and seconds a tile on `Mop`.
- **How long a trail is, how dirty shoes get:** the constants at the top of `Sole`. Print sizes are on `BodySoles` in `Human.prefab`.
- **A slippery liquid:** set **Slip** on its reagent ([liquids](liquids.md)). No code.
- **Another slippery item** (soap): add `Slippery` and `SquishVisual` the way `BananaPrefabSetup.WireSlippery` does, with the mesh on a `Visual` child. Tune `_reach` and `_minSlipSpeed` per prefab.
- **The next step-on effect** (shards that cut) should share one server step-on registry with `Slippery`, rather than copy its per-item poll of `BodySoftContact.Bodies`.

## Pitfalls

- **Nothing may `using SS3D.Systems.Cleaning`.** The folder uses Inventory, Liquids, Health, Entities and Audio and is used by none of them, so a use the other way makes a new mutual pair, which `SystemsFolderCycleTests` refuses. What another folder needs goes in that folder, as `ClothSoot.Soles` does.
- **M's menu is the client's alone.** The server offers Pee and Poop on every request it checks, as it does any interaction; what keeps them out of other menus is `IMetabolismInteraction`, filtered in `InteractionDispatch.FilterRadialInteractions`. An earlier version kept "M is held" on the server (`CmdAim`) and offered them only then: drop that idea, the menu needs none of it.
- **A full hand still pees.** A hand holding an item isn't the interaction source, the item is. `HandWasteExtension` is an `IBodySourceExtension`, which `InteractionSource.CreateSourceInteractions` also asks on the hand an item is in; `CanAim` reads the hand through `GetRootSource`.
- **A floor has no interaction target.** A click on bare floor brings no targets, so the floor entries are source-only (`InteractionEntry.SourceOnly`), with the point read from the event, as the mop's are.
- **A spill is one RPC, not one per drop.** Drops are thrown on each client from the spill's start, speed and colour. Keep it so: a bucket's 160 drops as separate messages would flood the network.
- **The stream's start is set on the server too.** On a dedicated server the observers RPC doesn't run, and the pours read `_streamFrom` and `_streamVelocity`; `ServerStartPee` sets them before it sends the RPC.
- **The galoshes' worn meshes are made once.** `JanitorPrefabSetup.InRubber` recolours copies of the jackboots' meshes. Written over while loaded, a mesh asset left the prefab pointing at a dead one, and the feet showed bare with no error. To remake them, delete the two assets first.
- **Hide part of an item by switching its object off, not its renderer.** The bucket's liquid had a disabled renderer, and the item's icon still showed it, as a white disc.
- **`SoleDirtView` measures the soles in `Awake`,** while the bones still stand as the prefab has them. Built later, it would take a posed foot for a flat one.
- **Don't add slip state to `Ragdoll`.** It's over the 900-line class-size cap, and a partial file still counts toward it. That's why the launch lives in `SlipLaunch` and runs after `ServerKnockdown`.
- **A teleported body never slips.** The rule reads `HumanoidLivingController.StepVelocity`, which only real movement steps set. Tests have to drive input (`SlipScenarios` presses W on a virtual keyboard), not teleport.
- **Randomness lives on the server.** `SlipLaunch` and the peel's kick use `UnityEngine.Random` on the server only; clients get the outcome through the body timeline and the peel's transform. Only `SquishVisual`'s jitter is rolled per client, which is fine for a cosmetic. Tests of the launch shape pass a `SlipStyle` (`SlipStyle.Plain`) instead of rolling one.
- **Friction can't tune a skid.** The project runs PhysX patch friction without the improved mode, so a box's effective friction comes out well above its material's value. The skid uses zero friction and damping instead.
- **Bodies don't collide with items** (Characters ignores the Items layer), so the slip uses a distance check, not a trigger collider. Ragdoll bones (BodyParts) do hit items, which is why a slipping body can knock the peel around.

## Tests

- EditMode: `JanitorPrefabTests` (the mop, bucket, galoshes and sink are wired; the bucket spills from its rim).
- EditMode: `BodyMessTests` (vomit, urine and feces are registered, their floor traits, the body and both hands are wired, Pee and Poop are only in M's menu and the hand offers them through a held item, where thrown liquid lands), and `InputKeyClashTests` (M is bound to nothing else in play). The tip, throw and bump spills, throwing up, and peeing and pooping into a bucket and onto the floor, with the overflow, were only tried in a look round on a host, with the interactions started directly and the bump as the push called directly, as the look round's body took no scripted input. A look round also built the menus for a held bucket (M's lists Pee and Poop alone, the right-click menu neither, a plain click on a puddle scoops) and knocked a holder down (`Ragdoll.ServerKnockdown`): the bucket emptied and stayed in hand. M's real key press, opening the wheel, is untried. Nothing checks them on a remote client. Mopping's effect on a tile is in [liquids](liquids.md)' tests. The interactions and the stroke have no automated test, and nothing checks them on a remote client.
- EditMode: `WetSolesTests` (prints fade and stop, dirt stays, water rinses, who slips on what). Nothing checks prints or dirty shoes on a remote client.
- EditMode: `SlipTests` (reach, who slips, a skidding peel slips nobody, launch directions, style ranges, veer and strength, squash curve).
- PlayMode: `SlipScenarios.MovingOntoABananaPeel_SlipsTheBody_AndAStoredPeelDoesNot` (real walking input on a live host; a peel stored in a bag but lying on the floor in the path slips nobody; legs thrown above 0.8 m, the peel skids out faster than 2.5 m/s, gets back up). It checks the skid's speed, not its distance: the test room's walls are about a metre away. The stored peel can't be a held one: a held peel hangs at the hand, out of `IsOver`'s vertical reach, so it wouldn't test the `Item.Container` guard.

## Depends on / Used by

- **Depends on:** [liquids](liquids.md) (pools underfoot, prints, mopping a tile, spills and their drops), [substances](substances.md) (what a mop and bucket hold), [examine](examine.md) (a wet or dry mop), [entities](entities.md) (`Ragdoll`, `BodySoftContact`, body timeline, the gait's `FootLanded`), [inventory](inventory.md) (`Item`, `ClothesDisplayer`, `ClothSoot`, `ImportedItemPrefab`), [health](health.md) (`EvaGearController`, a sealed suit, `ToxinConcentration`), [action-messages](action-messages.md), [audio](audio.md), [inputs](inputs.md) (`Metabolism`, M), [interactions-runtime](interactions-runtime.md) (M's menu)
- **Used by:** nothing yet

## Related docs

- Design: [cleaning.md](../../design/cleaning.md) §2, §3; knockdown: [combat.md](../../design/combat.md) §5
- Catalog: [expected-content-station.md](../../milestones/expected-content-station.md) (JAN2, JAN3, JAN8, JAN10, JAN14, JAN16, Clown)
