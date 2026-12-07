# Sound Bible

A page for listening to SS3D's sound effects next to /tg/station's, one row per action, and for picking the SFX each action should use. The picks in `sfx-choices.json` are the source of truth for sound work: read it before swapping a clip or adding a sound hook.

Run the page through its local server:

```
python3 Tools/sound-bible/serve.py
```

It opens the page at `http://127.0.0.1:8765/Tools/sound-bible/index.html`. The page plays SS3D clips from `Assets/Art/Sound/` in your checkout, and /tg/ clips from [`tgstation/sound/`](tgstation/README.md) beside it. The server needs only the Python standard library, listens on 127.0.0.1 only, and writes no file but `sfx-choices.json`.

You can also double-click `index.html` to listen. Opened that way, it shows the picks as of the last build, and changes don't save.

## Rows

Each row is an action or event SS3D has today. It shows:

- SS3D's clips on the left and /tg/'s on the right, each with a waveform and its length.
- A status:
  - **Same clip:** SS3D already plays the /tg/ clip.
  - **Swap:** SS3D plays a different clip.
  - **Add:** SS3D is silent where /tg/ plays a sound.
  - **Wire it:** the clip is registered but never played.
  - **Not in pack:** /tg/'s clip is newer than the set in `tgstation/`.
  - **Keep SS3D:** /tg/ has no equivalent.
- The /tg/ code the row comes from.

The last section lists every SS3D clip, music aside, that no row covers.

To listen:

- Click a clip to play it.
- **A ▸ B** plays SS3D's first clip, then /tg/'s.
- **▶ all** plays every variant on one side.
- <kbd>Esc</kbd> stops and <kbd>/</kbd> filters.

## Picking

1. Tick the clips an action should use, or tick **No sound**, and add a note for things like volume, pitch or which variant goes where.
2. Use a row's **use** link, or **Apply suggestions**, to fill undecided rows with the row's suggestion.

Every change is written straight to `sfx-choices.json` beside the page; the header shows when it's saved. The page keeps nothing in the browser: it reads the file each time it opens, and again when you switch back to the tab, so edits made elsewhere show up. **Export** downloads a copy of the file, and **Import** replaces the picks with one and saves it.

`sfx-choices.json` lists, for each decided row:

- the choice: `clips`, `silent`, or `undecided` with only a note;
- each picked clip's repo path, under `source`;
- whether that clip is already SS3D's, under `current`;
- the note, and the /tg/ code reference.

## Rebuilding

Edit the rows in `build_sound_bible.py`, then run:

```
python3 Tools/sound-bible/build_sound_bible.py [--pack PATH] [--ffmpeg PATH]
```

- **Clips:** a /tg/ clip a row names that isn't in `tgstation/sound/` yet is copied in from `--pack`, a /tg/ `sound/` folder (or env `SS3D_TG_SOUND_PACK`).
- **Waveforms:** ffmpeg (on `PATH`, `--ffmpeg`, or env `FFMPEG`) draws them; without it the page has none.
- **Choices:** the build rewrites `sfx-choices.json` in the form the page saves and bakes it into `index.html`. It drops, with a warning, any pick for a row or clip that no longer exists.

The build reads the clips in your checkout, so rebuild on `develop` before committing `index.html`. A clip missing from your checkout shows greyed out. The script needs only the Python standard library.
