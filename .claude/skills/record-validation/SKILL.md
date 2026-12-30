---
name: record-validation
description: Film a finished feature in the running game, every scenario from several angles with captions and game sound, and hand over one labelled video. Use when the user asks to record, film or show a feature on video, wants video proof that it works, or wants a before/after comparison.
---

# Record a feature

A **recording** is a C# class that lists a feature's scenarios. `Tools/recording/record.py` opens a Unity Editor of its own, hosts a round through Quickplay, plays each scenario for real (scripted mouse and keyboard on the host's body), and films it once per angle from the game's own frames and audio. `--help` on each command lists its flags. It needs `ffmpeg` on the PATH.

The owner watches the video to judge how the feature looks, feels and sounds. Passing tests is a separate job.

## Steps

1. **List the scenarios.** One for each thing the feature changes that a player can see or hear, including the case where nothing should happen (a swing that misses) and each variant that plays differently (fists, weapon). Take them from the diff and the feature's plan or system map. Done when every visible or audible change in the diff has a scenario, or a stated reason it can't be filmed.

2. **Get a checkout to film.** Unity opens a checkout once, so `shoot` refuses one that is already open. When the owner has theirs open, film a second one with `--project`:
   - `git worktree list` first; reuse a recording worktree if there is one. Otherwise `git worktree add --detach ../SS3D-record <commit>` and copy the whole `Library/` folder into it, which saves a full reimport. It takes several GB, so check the free disk space.
   - Uncommitted work isn't in a new worktree. Copy the feature's changed files over, with their `.meta` files.

   Done when the checkout holds the feature, the recording, and no Editor.

3. **Write the recording.** Add `Assets/Scripts/Tests/PlayMode/Recordings/<Feature>Recording.cs`, a subclass of `Recording`. Start from [BodyInertiaRecording.cs](../../../Assets/Scripts/Tests/PlayMode/Recordings/BodyInertiaRecording.cs); the helpers are documented in [Recording.cs](../../../Assets/Scripts/Tests/PlayMode/Framework/Recording/Recording.cs) and the angles in [Shot.cs](../../../Assets/Scripts/Tests/PlayMode/Framework/Recording/Shot.cs).
   - **Angles:** at least three per scenario, in this order: the close one that shows the change best, a second close one (it plays in slow motion), and `Shot.GameView`, which is what a player sees.
   - **Captions:** call `Say` right before each thing happens, in words a player would use ("Crowbar lands on the wall (1 of 3)"). Pass `replay: true` on the moment each scenario is about: the finished video is made of those.
   - **Place:** RuntimeStation is the default map. Its Crew Quarters has open floor and a bare wall; the coordinates are in `BodyInertiaRecording`.
   - **Light:** override `StudioLight` to `false` when the feature is about light.

   Done when every scenario from step 1 has a `Scene`.

4. **Shoot scenario by scenario, into one set.** The feature has one folder of takes, `artifacts/recordings/<feature>/after`, and each shoot adds to it: `record.py shoot <Feature>Recording --only "<scenario>" --out <set>` films that scenario's angles and replaces only its own takes in the set (`"a|b"` films several; no `--only` films all). The video is stitched from the set at the end, so a scenario that is good is never filmed again. Start with one. Run `record.py moments <set>` and Read the image it writes: the frames right after each marked moment. Check that the *right* animation plays, contact included: a caption that says "punch" over a different swing went to the owner once. Fix the staging until the thing happens in frame from every angle; when the staging is right and the game is wrong, that is a bug to report or fix. Then film the rest in one go (27 takes take about five minutes, so in the background). An Editor window opens and closes by itself; the desktop stays usable. Done when every scenario is in the set, `check` reports every take ok (picture and sound in sync, no sound lost, no silent, clipping or stuttering take) and you have seen each moment happen.

5. **After a change, film only what it reaches.** List the scenarios the change can alter and shoot those into the same set; the owner should not wait for footage that would come out the same. A tweak to the punch leaves the crowbar and running takes good. Film everything again only when the change reaches everything (the camera, the light, the map, the recording framework), and say why. While tuning, film one scenario, into a folder of its own.

6. **Check the sound means something.** `check` proves that sound was captured, not that it is the right sound. Compare the levels it prints: a take with an impact should peak clearly above one without. You can't hear the result, so tell the owner that levels and sync were measured and that nobody has listened to it.

7. **Cut it to about a minute.** The owner wants a showcase, not the footage: `record.py cut <takes> --out artifacts/recordings/<feature>.mp4` shows each scenario's marked moment from its three angles, about 6 s a scenario. With more than ten scenarios, pick with `--scenes`. `--full` is for when the owner asks for everything. Read the contact sheet it writes. Done when the video is near a minute and each scenario on the sheet is labelled and readable.

8. **Hand over** the video's path, its length, the list of scenarios, what `check` measured, and anything you left out. Videos stay in `artifacts/`, which git ignores.

For a **before/after side by side**, only when the owner asks for one or the change is hard to see alone, follow [BEFORE-AFTER.md](BEFORE-AFTER.md) from step 4.

## When a take goes wrong

| What you see | Cause and fix |
|---|---|
| A swing passes the target, with no chips and a quiet peak | The cursor hits something nearer to the camera than the target. Aim at a point on its surface, or move the camera with a `new Shot(...)`. |
| A blow at a person is a miss from the side view | The cursor lies on their arm, which the blow grazes. Film from about 62°, so it lies on the chest. |
| Only the first of several hits lands | The struck body stepped back out of reach. Walk up to it again between hits. |
| The body walks off at an angle | Movement keys go eight ways from the camera. Use a yaw that is a multiple of 45 in scenes that walk. |
| A scene filmed alone differs from the full run (the other hand punches) | It relied on what the scene before left behind. Set it in the scene: `UseRightHand`, `SetIntent`, `Give`. |
| `check` reports stutter | Something else is loading the machine. Close it and shoot again; don't cut a stuttering take. |
| "The server did not start" | Read `editor.log` in the set's `filming` folder, which a failed shoot leaves behind. It holds Unity Hub access tokens, so quote only the lines you need and never share the file. |
| Settings assets and prefabs show as modified afterwards | Unity re-saves them in every run. Leave them out of any commit. |
