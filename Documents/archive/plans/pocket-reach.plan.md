---
name: Pocket reach and item tween
overview: "Moving an item between a hand and storage reaches to where the storage is on the body, takes the item out growing it into the hand, or shrinks it away as it is put in. Owner request, 2026-11-30."
todos:
  - id: spots
    content: "BodyStorageSpots: where each container sits on the body, contact times; ItemTransferCurve; EditMode tests"
    status: completed
  - id: reach
    content: "HumanoidReachIk reaches a body-relative spot that follows the bones; storing opens the fingers instead of tossing"
    status: completed
  - id: network
    content: "Owner predicts the reach; the server moves the item at contact as a replaceable pending action; observers' RPC; protocol bump"
    status: completed
  - id: tween
    content: "Grow out of storage and shrink into it on the grip pivot, on every client"
    status: completed
  - id: hud
    content: "Dim the moving slot at the click; the next click counts waiting moves as done"
    status: completed
  - id: tests
    content: "EditMode and PlayMode scenarios; pictures of each spot on both bodies"
    status: completed
  - id: docs
    content: "inventory.md, interactions-runtime.md, entities.md pitfalls"
    status: completed
  - id: review
    content: "Owner reviews the decisions below and the feel in a round"
    status: completed
---

# Pocket reach and item tween

## What moves with a reach

One end of the transfer is one of the body's own hands and the other is storage: pocket, belt slot, back slot, ID/PDA, suit
storage, storage on a held item, or a container in the world. Everything else stays instant: hand to hand, panel to panel,
and clothing slots (head, mask, jumpsuit, suit, gloves, shoes and the rest), which are equipping, not storing.

## Decisions (taken for the owner, who accepted them on 2026-11-30)

| Decision | Choice | Why |
|---|---|---|
| Contact times | Pocket, belt, chest, other hand 0.2 s; suit storage 0.24; world 0.25; back 0.28 | The request's 0.2–0.3 s; drawing from the bag is the longest reach |
| Rapid clicks | A second storage move **lands the first at once** and starts its own reach (replaceable pending action) | Dropping clicks feels broken when shuffling; queuing lags further behind each click; landing early loses nothing, since these moves were instant before |
| Pickups meanwhile | Unchanged: one pending action; a storage click during a pickup (or the reverse) is dropped | Keeps the animation pass's decision 15 for world interactions |
| Store gesture | Fingers open and close at contact (a tuck); no arm toss | The reach already moves the arm; the toss reads as throwing the item away |
| Other removals from a hand (equip, hand-to-hand, used up) | Tuck, not toss | The toss now means the item left for the world |
| Tween | Out: 0.2 → 1.06 → 1 over 0.15 s. In: shrinks to 0.05 over the last 0.12 s before contact | Request's values; the overshoot reads cartoony |
| What grows | Only items arriving from hidden storage (not floor pickups, hand-to-hand or visible worn slots) | Request |
| HUD | The moving item's well dims from the click; clicks read the hands as they will be once waiting moves land | Acknowledges the click without pretending it happened |
| Facing | A body spot turns nothing; a world container turns the body as other interactions do | Request |

## How it fits

`HumanInventory.ClientTransferItem` plans the move (`HumanInventory.Storage.cs`), starts the owner's replaceable action on
`InteractionController`, and sends the command. The server first lands any waiting replaceable move, checks the transfer,
then holds it as the pending action for the spot's contact time and shows the reach to the other peers. At contact it checks
again (item still there and fitting, hand usable) and runs `TransferItemToOther`; a knockdown, stun or hand swap cancels it.
Clients grow items arriving from storage (`ContainerItemDisplay`, `ItemStorageHistory`) and shrink ones going in
(`HeldItemScaleTween` on the grip pivot, restored before the item leaves it, so its own scale never changes).

## Implementation notes

- The planning moved out of `HumanInventory` into `StorageMovePlanner` and `StorageMoveView` for the class-size ratchet.
- The avatar maps no chest bone: the back and chest spots ride the spine.
- A second click could not take into the hand still showing the item on its way out; `TwoHandedWeaponRules` now counts a
  vacating hand as free.
- Verified in a hosted session: the pocket take on both bodies at 0.88 and 1.12 height, every spot within 5 cm of the
  hand (12 cm for the other hand) on both bodies, storing without a toss, a knockdown before contact, quick clicks and
  size after round trips. Pictures of each spot on both bodies were checked by eye.
- Not checked: a second client in another process (the observers' RPC), the HUD dimming by eye, and the feel in a round.
