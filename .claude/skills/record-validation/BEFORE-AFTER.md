# Before and after, side by side

The same recording, shot on the code without the feature and then with it. Every take uses the same random seed, mark and script, so the two halves line up. Use a separate checkout (step 2 of [SKILL.md](SKILL.md)), since its code gets swapped.

1. **Pick the "before" commit:** the feature's merge base with `develop`, or the commit under it when the work is uncommitted. The recording may only use code that exists there, or it won't compile on that side.
2. **Shoot "before".** Put the checkout on that commit and add `Tools/recording/`, `Assets/Scripts/Tests/PlayMode/Framework/Recording/` and `Assets/Scripts/Tests/PlayMode/Recordings/` with their `.meta` files if it lacks them. Shoot into `artifacts/recordings/<feature>/before`.
3. **Shoot "after".** Bring in the feature's files and settings assets, and nothing else that changed, then shoot into `.../after`. `git status` in the checkout is the list of what differs. Done when both folders pass `check` with the same takes in them.
   **"Before" is shot once.** Its code never changes, so keep the folder and reuse it for every later comparison. Film one of its scenarios again only when that scenario's own staging changed (its camera, mark, hand or script), with `--only`, into the same folder.
4. **Compare.** `record.py compare <before> <after> --out artifacts/recordings/<feature>-before-after.mp4`, cut short as `cut` does it. Sound is "after" unless `--sound` says otherwise; `both` puts before in the left ear and after in the right.
5. **Look for the difference.** Read the contact sheet, then pull a full-size frame from a slow replay (`ffmpeg -ss <seconds> -i <video> -frames:v 1 <png>`). Tell the owner in which scenes the change shows, and in which it doesn't. If you can hardly tell the halves apart, neither can the owner: work out why the effect is so small before handing over.
