> Implements: infrastructure — a development loop in which agents pick, plan, build and validate work and the owner steers, decided in conversation with the owner on 2026-11-18
> Touches systems: docs governance (`Documents/milestones/`, `.claude/skills/`), CI (`.github/workflows/`), the test harness (`Testing/ui/`)
> Status: in-progress

**Progress:** stages 1, 2 and 5 built: the catalog, `autoplan` and `independent-review` (a go, owner, 2026-11-18). Stage 3 ran its first trial on M15 (drag and zero-g), built on a second editor machine and hand-tested; that code lands as its own PR. EditMode for fork PRs merged in RE-SS3D/SS3D#1542.

# Autonomous development loop (Nov 2026)

The owner was the bottleneck at every step: deciding what to work on, specifying it in a live grilling session, steering the build and validating it by hand. The editor was a second bottleneck, because one Unity instance ran every test. This effort moves the owner to **steering**: ranking the backlog, answering the few decisions that are theirs, and hand-testing feel. Agents do the rest, in parallel where the work allows.

## The loop

| Stage | What happens | Where | Owner's part |
|---|---|---|---|
| 1. Pick | Landing work first (open PRs with failing checks or review comments), then the milestone **Current focus**, then the catalog's **Ready next**, skipping work that overlaps open branches | any session | ranks the catalog |
| 2. Plan | `autoplan`: ground the target in the docs, /tg/station and SS14, run a self-grill with a blind questioner sub-agent, write a plan with a tagged decision log | any session | answers taste and low-confidence questions asynchronously; only deviations from a design doc and gate changes block |
| 3. Build, blind lane | Code, data, docs and EditMode tests, test-first | cloud session or any machine; no Unity needed | — |
| 4. Build, rig lane | Prefab wiring through recipes, PlayMode, MPPM, scenarios, the targeted smoke line | a machine with the Unity editor | — |
| 5. Review | `independent-review` from a fresh session, against design, architecture, correctness and proportionality; then the authoring agent fixes each point or answers it in the PR, and a scoped re-run checks the result | any session | reads the review comment; posting it sets the required check |
| 6. Accept | Hand test where the plan says feel or visuals need one, then a PR to RE-SS3D | owner | hand test, merge |

## Decisions

1. **/tg/station is the default gameplay spec.** When SS3D's design is silent, /tg/station's behaviour settles how something plays, and the plan cites its code. SS14's prototypes and guidebook are the readable source for item lists, kits and numbers that /tg/ leaves open. Where the two play differently, /tg/ wins (owner, 2026-12-01; this reverses the 2026-11-18 rule that SS14 beat /tg/). Agents escalate only 3D adaptations, taste and scope cuts.
2. **The catalog is the backlog.** [expected-content.md](../milestones/expected-content.md) lists the interactions a Nuke Ops round should have, crossed against SS3D and the art. Work outside it, or outside the milestone focus, is dilution unless the owner asks for it. Conflicts between the default spec and a recorded SS3D decision are settled by the owner in the catalog's **Decisions for the owner**, not by an agent.
3. **The self-grill keeps the questioner blind.** The questioner sub-agent reads the sources but never the answerer's plan, and challenges uncited or contradicted answers. The value of a grill is the pushback, and an agent grilling itself agrees with itself. The grill stops after four rounds; what's left goes to the owner list.
4. **Owner questions don't block, except deviations.** The build follows each recommendation, and the plan names the todos it touches, so an override is a small change. A recommendation that contradicts a design doc section blocks that point until the owner answers (review of #1565, 2026-11-30). Otherwise a proposed rule ships in code before the owner sees it, and decision 5 means nothing. The drag plan showed this: it ruled out dragging standing (SSD) bodies against `networking.md` §2 without recording the deviation. *Changed 2026-12-04:* a contradiction /tg/station backs revises the design section in the plan's PR instead of blocking (decision 5).
5. **Design rules go into the design docs** (owner, 2026-12-04; was "design rules stay owner-only"). A rule a plan settles from /tg/ or SS14 is written into the domain's `Documents/design/` doc on the plan's branch, with its precedent, and the plan lists it under **Design changes**. The independent review judges each on SS13 fit ([independent review](2026-11_independent-review.md) decision 36); `vision.md` stays the owner's.
6. **Two lanes, split by what needs a running game.** Every todo is tagged `blind` or `rig`. Blind work comes first, so a build needs only one rig visit. A second machine with an editor makes a second rig.
7. **CI is the blind lane's test run.** Compile and EditMode run in CI on push, so a cloud session doesn't need Unity. For PRs from a maintainer's fork, RE-SS3D/SS3D#1542 (merged 2026-11-18) dispatches EditMode for trusted authors. The rig re-runs EditMode itself after its own changes.
8. **Landing beats starting.** A session asked what to do next first checks open PRs for failing checks or review comments. Parallel sessions that only start work grow the owner's queue faster than it drains.
9. **`independent-review` is the stage-5 gate** (owner, 2026-11-18, after the pilot). Its branch is merged into this effort's; the CI phase still waits for Playtest 1.
10. **Tokens were measured during the trials, not as a standing report** (owner, 2026-11-30). For scale: catalog extraction about 266k (two agents), a self-grill questioner 90–120k over three or four rounds, an independent review 250–300k per PR.
11. **The owner moves finish lines.** Adding a slice to the current gate, or moving one between gates, needs the owner's yes; a plan proposes it as a blocking owner question (review of #1565). M14 was added to Playtest 1 before the owner answered; the owner confirmed it on 2026-11-30.
12. **The catalog breaks down the milestones** (review of #1565, owner, 2026-11-30). Each catalog row carries a **Gate** column (a slice, `after Playtest 1`, or `unscheduled`); only the owner assigns it, which makes decision 11 visible per row. **Ready next** draws from the current gate first and never from `unscheduled` rows. Catalog rulings are provisional until promoted to a design doc ([Documents/SKILL.md](../SKILL.md)). A later step: the roadmap generator shows rows done per milestone.

## Open

- **Merge on green.** Can work that passes its tests and doesn't touch feel or visuals merge without the owner's hand test? Until that's answered, the hand-test queue limits throughput.
- **Teleport or a local runner.** The rig visit is a manual hand-off today. A small runner that picks up branches marked ready for validation would remove the owner from it; build it only if the hand-off proves to be the bottleneck.

## Pieces

- Catalog: [Documents/milestones/expected-content.md](../milestones/expected-content.md)
- Planning skill: [.claude/skills/autoplan/](../../.claude/skills/autoplan/SKILL.md), with its questioner brief and plan template
- First plans: drag and zero-g (ships with its code on `feature/m13-drag-zero-g`) and the disk pinpointer (its own PR); both were split out of the loop PR so a plan gets a gameplay review and a rule gets a process review
- Review gate: [.claude/skills/independent-review/](../../.claude/skills/independent-review/SKILL.md), [effort](2026-11_independent-review.md)
- CI for fork PRs: RE-SS3D/SS3D#1542 (merged)
