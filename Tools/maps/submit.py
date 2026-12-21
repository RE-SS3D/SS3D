#!/usr/bin/env python3
"""A mapper's exported map, turned into a pull request: the pipeline behind the Map submission issue form.

    submit.py SOURCE [--map ID | --new NAME] [--take c1=yours|current ...] [--onto REV] [--out DIR]
              [--repo OWNER/REPO] [--remote NAME] [--publish]

SOURCE is an exported zip (the editor's Save & Export), a map .json, or a Map submission issue number: then the
newest zip the issue's author attached, and the map the form names. The steps:

1. read the map from the zip;
2. pick the official map it builds on: its lineage (a copy saved by a Phase 2 build names it), else --map or the
   form's choice, else its file name; "A new map" (--new) makes it a new `dev` map instead;
3. find the revision it started from (mapbase: by lineage, else inference) and merge the mapper's changes onto
   ONTO's version of the map (default: develop, from upstream, origin or local), keeping ONTO's side at each spot
   both changed (mapmerge, with the mapper as "theirs");
4. check it: a map that can't be read, is empty, has no changes or comes from a newer schema can't be processed;
   objects this checkout doesn't know are listed;
5. write everything to OUT (default: a new temporary folder): the reply for the issue (reply.md), the merge report
   for a maintainer (report.txt), and either the files and description of the PR (pr.md, files/), or, when spots
   conflict, the merged map as a zip the mapper loads: its `map-conflicts` chunk lists each spot, and the editor's
   Map Check shows them (SubmissionSpots.cs).

With --publish it also pushes the branch map-submission/<issue or name> to REMOTE (default: the remote whose URL
names REPO), opens or updates the PR, and, for an issue, posts the reply on it. A conflicted submission pushes the
merged zip to that branch instead and links it. Pick a side per spot with --take c1=yours or c1=current; a spot
left unpicked blocks the PR, and so does an overlap (fixed in the editor only).

Exit status: 0 a PR is ready, 1 spots to check, 2 the submission can't be processed. The reply never uses Git
words (Mapper's guide). Stdlib only; needs git, and gh for issues and --publish.
Design: Documents/architecture/2026-12_map-lifecycle.md (Submission pipeline, Mapper's guide).
"""

import argparse
import hashlib
import io
import json
import os
import pathlib
import re
import subprocess
import sys
import tempfile
import urllib.error
import urllib.parse
import urllib.request
import zipfile

sys.path.insert(0, str(pathlib.Path(__file__).resolve().parent))
import manifest as maplist  # noqa: E402
import mapbase  # noqa: E402
import mapdiff  # noqa: E402
import mapmerge  # noqa: E402
import mapmodel  # noqa: E402

REPO = mapbase.REPO
FOLDER = mapbase.OFFICIAL
MANIFEST_PATH = f"{FOLDER}/{maplist.MANIFEST}"
ENVELOPE_SOURCE = "Assets/Scripts/SS3D/Data/Persistence/PersistenceEnvelope.cs"
DEFAULT_REPO = "RE-SS3D/SS3D"
BRANCH_PREFIX = "map-submission/"
CONFLICTS = "map-conflicts"  # SubmissionSpots.ContributorId
DROPPED = (mapbase.LINEAGE, CONFLICTS)  # an official file carries neither
INFERENCE_REVISIONS = 50
MAX_MAP_BYTES = 200 * 1024 * 1024
LISTED = 15

# The issue form (.github/ISSUE_TEMPLATE/MapSubmission.yml); test_submit.py checks the labels and options match.
FORM = ".github/ISSUE_TEMPLATE/MapSubmission.yml"
FORM_MAP = "Which map did you build on?"
FORM_NAME = "Name of your new map"
FORM_CHANGES = "What did you change?"
FORM_FILE = "Your map"
NEW_MAP = "A new map"
NO_RESPONSE = "_No response_"
ATTACHMENT = re.compile(r"https://github\.com/(?:user-attachments/files/\d+|[\w.-]+/[\w.-]+/files/\d+)/[^\s)\]\"'<>]+?\.zip",
                        re.IGNORECASE)

READ_AGAIN = "In the editor's Save menu, click Save & Export, and attach the zip it makes."


class Rejected(Exception):
    """The submission can't be processed. The message is for the mapper, in plain words."""


class Submission:
    """What a run produced. status: "clean", "conflicts" or "rejected"."""

    def __init__(self, status, reply, report="", title="", pr_body="", files=None, download=None, spots=0):
        self.status = status
        self.reply = reply  # Markdown, with {link} where the PR or the download goes
        self.report = report
        self.title = title
        self.pr_body = pr_body
        self.files = files or {}  # repo path -> bytes, the PR's content
        self.download = download  # (file name, zip bytes) for the mapper, when spots conflict
        self.spots = spots


def git(*args, stdin=None, env=None):
    return subprocess.run(["git", *args], input=stdin, capture_output=True, check=True, cwd=REPO,
                          env=env).stdout


def git_text(*args):
    return git(*args).decode("utf8").strip()


def show(rev, path):
    try:
        return git("show", f"{rev}:{path}")
    except subprocess.CalledProcessError:
        return None


def default_onto():
    for ref in ("upstream/develop", "origin/develop", "develop"):
        try:
            git("rev-parse", "--verify", "-q", f"{ref}^{{commit}}")
            return ref
        except subprocess.CalledProcessError:
            continue
    return "HEAD"


def schema_of(rev):
    source = show(rev, ENVELOPE_SOURCE)
    match = re.search(rb"\bconst int CurrentSchemaVersion\s*=\s*(\d+)\s*;", source or b"")
    return int(match.group(1)) if match else None


# Reading the submission.

def read_export(data, file_name):
    """(map name, map text) from an exported zip's bytes, or a .json file's."""
    if file_name.lower().endswith(".json"):
        return pathlib.PurePath(file_name).stem, _text(data)
    try:
        archive = zipfile.ZipFile(io.BytesIO(data))
    except zipfile.BadZipFile:
        raise Rejected(f"The attached file isn't a zip the game made. {READ_AGAIN}") from None
    with archive:
        maps = [info for info in archive.infolist() if not info.is_dir() and info.filename.lower().endswith(".json")]
        if not maps:
            raise Rejected(f"This zip has no map in it. {READ_AGAIN}")
        if len(maps) > 1:
            raise Rejected(f"This zip holds {len(maps)} maps. Attach the zip of one map at a time.")
        if maps[0].file_size > MAX_MAP_BYTES:
            raise Rejected("This map is too large to process. Ask on Discord for help.")
        return pathlib.PurePosixPath(maps[0].filename).stem, _text(archive.read(maps[0]))


def _text(data):
    try:
        return data.decode("utf-8-sig")
    except UnicodeDecodeError:
        raise Rejected(f"The map in this zip can't be read. It may be damaged. {READ_AGAIN}") from None


def decode(text):
    try:
        return mapmodel.decode_text(text)
    except (mapmodel.MapError, KeyError, TypeError, ValueError):
        raise Rejected(f"The map in this zip can't be read. It may be damaged, or come from a very old version of the "
                       f"game. {READ_AGAIN}") from None


def parse_form(body):
    """{label: answer} of an issue form's rendered body ("### Label" then the answer)."""
    fields, label, lines = {}, None, []
    for line in (body or "").splitlines():
        if line.startswith("### "):
            if label is not None:
                fields[label] = "\n".join(lines).strip()
            label, lines = line[4:].strip(), []
        elif label is not None:
            lines.append(line)
    if label is not None:
        fields[label] = "\n".join(lines).strip()
    return {key: ("" if value == NO_RESPONSE else value) for key, value in fields.items()}


def attachments(text):
    return ATTACHMENT.findall(text or "")


def gh(*args, stdin=None):
    return subprocess.run(["gh", *args], input=stdin, capture_output=True, check=True, cwd=REPO).stdout.decode("utf8")


def read_issue(number, repo):
    """(form fields, author login, zip URL or None): the newest zip the issue's author attached, in the issue or a
    comment."""
    issue = json.loads(gh("issue", "view", str(number), "--repo", repo, "--json", "author,body,comments"))
    author = issue["author"]["login"]
    found = attachments(issue["body"])
    for comment in issue.get("comments") or []:
        if (comment.get("author") or {}).get("login") == author:
            found += attachments(comment.get("body"))
    return parse_form(issue["body"]), author, (found[-1] if found else None)


def download(url):
    request = urllib.request.Request(url, headers={"User-Agent": "ss3d-map-submission"})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            return response.read(MAX_MAP_BYTES + 1)
    except urllib.error.HTTPError as error:
        if error.code not in (401, 403, 404):
            raise
    token = gh("auth", "token").strip()  # a private repo's attachments need the reader's token
    request.add_header("Authorization", f"token {token}")
    with urllib.request.urlopen(request, timeout=120) as response:
        return response.read(MAX_MAP_BYTES + 1)


# Choosing the official map.

def slug(name):
    return re.sub(r"[^a-z0-9]+", "-", name.lower()).strip("-")


def choose_map(copy, manifest, choice="", file_name=""):
    """(manifest entry, note): the official map the copy builds on, or (None, "") for a new map. note tells the
    mapper when their choice on the form was overruled."""
    entries = manifest.get("maps", [])
    by_id = {entry["id"]: entry for entry in entries}
    recorded = (mapbase.lineage(copy) or {}).get("baseId") or ""
    if choice == NEW_MAP:
        return None, ""
    chosen = _match(entries, choice) if choice else None
    if choice and chosen is None:
        raise Rejected(f'The map "{choice}" isn\'t one of the official maps. Pick one from the list, or "{NEW_MAP}".')
    if recorded in by_id:
        entry = by_id[recorded]
        if entry.get("class") not in maplist.SHIPPED:
            raise Rejected(f'Your map is a copy of "{entry.get("name") or recorded}", which the game no longer ships. '
                           f'Submit it again as "{NEW_MAP}".')
        note = "" if chosen in (None, entry) else (
            f'You picked "{chosen.get("name")}", but your map was made from "{entry.get("name")}", so it was added '
            f'to that one.')
        return entry, note
    if chosen is not None:
        return chosen, ""
    by_file = _match(entries, file_name)
    if by_file is not None:
        return by_file, ""
    raise Rejected(f'We couldn\'t tell which official map yours is built on. Say which one on the form, or pick '
                   f'"{NEW_MAP}".')


def _match(entries, text):
    wanted = (text or "").strip().lower()
    if not wanted:
        return None
    for entry in entries:
        if entry.get("class") not in maplist.SHIPPED:
            continue
        names = {entry["id"], (entry.get("name") or "").lower(), pathlib.PurePath(entry.get("file") or "").stem.lower()}
        if wanted in names:
            return entry
    return None


# Building the result.

def with_chunks(text, drop=(), add=None):
    """The map text without the chunks in drop, then the chunks in add ({contributor: payload}) appended."""
    document = json.loads(text)
    chunks = [chunk for chunk in document["chunks"] if chunk["contributorId"] not in drop and chunk["contributorId"]
              not in (add or {})]
    for contributor, payload in (add or {}).items():
        chunks.append({"contributorId": contributor, "payloadJson": json.dumps(payload, separators=(",", ":"),
                                                                                ensure_ascii=False)})
    document["chunks"] = chunks
    return json.dumps(document, separators=(",", ":"), ensure_ascii=False)


def unknown_objects(station, table):
    """Sorted names of the tile objects no asset in this checkout has (asset_layers.json lists tile assets only)."""
    names = set()
    for key, value in station.elements.items():
        if key[0] == "tile" and isinstance(value, dict) and table.asset_of(value) not in table.assets:
            names.add(mapmodel.item_name(value) or value.get("id") or "?")
    return sorted(names)


def check(copy, schema):
    if not any(key[0] == "tile" for key in copy.elements):
        raise Rejected("This map is empty: it has no floor, walls or objects.")
    if schema is not None and copy.schema > schema:
        raise Rejected("Your map was saved by a newer version of the game than the one we're adding maps to. Wait "
                       "for the next release, or ask on Discord.")


def spot_where(key, record, station):
    """Where a spot is, in the mapper's words: "Medbay, at 12, -40", or "the room "Medbay"."""
    if key[0] == "area":
        return f'the room "{mapdiff.label(key, record)}"' if isinstance(record, dict) else "a room"
    cell = mapmodel.world_cell(key, record)
    if cell is None or key[0] == "chunk":
        return "the map's settings"
    room = mapdiff.area_at(station, cell)
    return (f"{room}, " if room else "") + f"at {cell[0]}, {cell[1]}"


FACING = {"0": "north", "2": "east", "4": "south", "6": "west"}


def _what(conflict, record):
    text = mapmerge.side_text(conflict, record)
    if text == "nothing":
        return "nothing there"
    return re.sub(r"\bdir: (\d)", lambda match: "facing " + FACING.get(match.group(1), match.group(1)), text)


class Spot:
    """A place the mapper has to look at: a conflict (number = its id's, so "Spot 3" is --take c3) or an overlap."""

    def __init__(self, number, where, facts, picture, cell):
        self.title = f"Spot {number}: {where}"
        self.facts = facts  # sentences
        self.picture = picture  # layout rows, or []
        self.cell = cell


def spots(result, current, copy, picked=()):
    """The conflicts not in picked, then the overlaps, in the mapper's words."""
    found = []
    for conflict in result.conflicts:
        if conflict.id in picked:
            continue
        record = next((r for r in (conflict.theirs, conflict.ours, conflict.base) if r is not None), None)
        cell = None if conflict.key[0] in ("area", "tag", "field", "chunk-raw", "chunk") else conflict.cell()
        picture = []
        if cell is not None:
            columns = [mapdiff.layout(side.elements, cell, radius=3, highlight={cell}) for side in (copy, current)]
            picture = mapdiff.side_by_side(columns, ["Yours", "Now"])
        found.append(Spot(conflict.id[1:], spot_where(conflict.key, record, current.elements),
                          [f"Before you started: {_what(conflict, conflict.base)}",
                           f"Yours: {_what(conflict, conflict.theirs)}",
                           f"Now: {_what(conflict, conflict.ours)}"], picture, cell))
    for number, (first, second) in enumerate(result.overlaps, len(result.conflicts) + 1):
        names = [mapdiff.label(key, result.elements.get(key)) for key in (first, second)]
        found.append(Spot(number, spot_where(first, result.elements.get(first), result.elements),
                          [f"{names[0]} and {names[1]} now overlap, and the game loads only one of them. Move or "
                           f"remove one"], [], (first[1], first[2])))
    return found


def markers(found):
    """The map-conflicts chunk's payload: one Map Check entry per spot (SubmissionSpots.cs)."""
    records = []
    for spot in found:
        record = {"title": spot.title, "body": ". ".join(spot.facts) + ". The map has the version marked Now; change "
                                                                       "it if yours should stay, then export again.",
                  "hasCell": spot.cell is not None}
        if spot.cell is not None:
            record.update({"x": spot.cell[0], "z": spot.cell[1]})
        records.append(record)
    return {"spots": records}


def changelog(found, station):
    """(summary for the mapper, the full list): chunks are bookkeeping, so the summary leaves them out."""
    lines = mapdiff.report(found, station, LISTED)
    return mapdiff.summary([change for change in found if change[0][0] != "chunk"]), lines[1:]


def zip_map(name, text):
    buffer = io.BytesIO()
    with zipfile.ZipFile(buffer, "w", zipfile.ZIP_DEFLATED) as archive:
        archive.writestr(f"{name}.json", text)
    return buffer.getvalue()


def submit_existing(recorded, copy, name, entry, onto, takes, note, credit):
    """recorded is the mapper's map as submitted; copy is the same without its lineage and spot list."""
    path = f"{FOLDER}/{entry['file']}"
    current_bytes = show(onto, path)
    if current_bytes is None:
        raise SystemExit(f"{onto} has no {path}")
    found = mapbase.infer(recorded, path, onto, INFERENCE_REVISIONS)
    if found is None:
        raise SystemExit(f"git has no revision of {path} in {onto}")
    commit, blob, how, _ = found
    base = mapmodel.decode_text(mapbase.blobs([blob])[blob].decode("utf8"))
    current = mapmodel.decode_text(current_bytes.decode("utf8"))
    mapper_changes = mapdiff.diff(base, copy)
    if not mapper_changes:
        raise Rejected(f'Your map has no changes from "{entry["name"]}", so there is nothing to add.')

    sides = {"yours": "theirs", "current": "ours"}
    result = mapmerge.merge(base, current, copy, takes={k: sides[v] for k, v in takes.items()}, keep="ours")
    report = "\n".join([f"Started from {commit[:10]} ({how}); merged onto {onto}.", ""]
                       + mapmerge.report(result, base, current, copy, names=("current", "mapper")))
    summary, details = changelog(mapper_changes, copy.elements)
    display = entry["name"]

    unpicked = [c for c in result.conflicts if c.id not in takes]
    if unpicked or result.overlaps:
        found_spots = spots(result, current, copy, takes)
        lineage = {"baseId": entry["id"], "baseSha256": hashlib.sha256(current_bytes).hexdigest(),
                   "baseGameVersion": f"develop {git_text('rev-parse', '--short', onto)}"}
        merged_name = f"{name} merged"
        text = with_chunks(result.text, drop=DROPPED, add={mapbase.LINEAGE: lineage, CONFLICTS: markers(found_spots)})
        reply = [f"**{len(found_spots)} spot{'s' if len(found_spots) != 1 else ''} to check.** Since you started, "
                 f"someone else changed some of the same spots of {display} that you did. Everything else is merged: "
                 f"your changes ({summary}) and everyone else's.", ""]
        if note:
            reply += [note, ""]
        reply += ["1. Download your merged map: {link}",
                  "2. In the game, open the **Load** menu, click **Open Maps Folder** and drop the zip in.",
                  f'3. Load "{merged_name}". **Map Check** lists the spots below. At each one the map has the version '
                  "marked *Now*; change it where yours should stay.",
                  "4. Press **Export** again and attach the new zip to this issue.", ""]
        for spot in found_spots:
            reply += [f"**{spot.title}**", ""] + [f"- {fact}" for fact in spot.facts]
            reply += (["", "```"] + spot.picture + ["```"] if spot.picture else []) + [""]
        if any(spot.picture for spot in found_spots):
            reply += [f"<sub>{mapdiff.LEGEND}</sub>"]
        return Submission("conflicts", "\n".join(reply), report,
                          download=(f"{merged_name}.zip", zip_map(merged_name, text)), spots=len(found_spots))

    text = with_chunks(result.text, drop=DROPPED)
    upstream = len(result.changed_ours)
    reply = [f"**Merged cleanly.** Your map, together with everything changed in {display} since you started, is "
             f"now a pull request a maintainer will review: {{link}}. Nothing more to do.", "",
             f"Your changes: {summary}."]
    if note:
        reply += ["", note]
    unknown = unknown_objects(copy, mapmodel.tables())
    body = [f"Map submission{credit}: changes to **{display}** (`{path}`).", "",
            f"**Changes:** {summary}", "",
            f"Started from `{commit[:10]}` ({'recorded in the map' if how == 'lineage' else 'inferred'}) and merged "
            f"onto `{onto}`, which has {upstream} change{'s' if upstream != 1 else ''} since"
            + (f"; {len(takes)} spot{'s' if len(takes) != 1 else ''} picked by hand ({', '.join(f'{k}={v}' for k, v in sorted(takes.items()))})." if takes else ".")]
    if unknown:
        body += ["", f"**Objects this checkout doesn't know** (the game skips them): {', '.join(unknown)}"]
    body += ["", "<details><summary>Every change</summary>", "", "```"] + details + ["```", "</details>", "",
             "Made by `Tools/maps/submit.py`."]
    return Submission("clean", "\n".join(reply), report, title=f"Map submission: {display}",
                      pr_body="\n".join(body), files={path: text.encode("utf8")})


def manifest_with(manifest_text, entry):
    """maps.json's text with entry added after the last shipped map, one entry per line as the file keeps them."""
    lines = manifest_text.splitlines(keepends=True)
    shipped_lines = [i for i, line in enumerate(lines) if '"class"' in line and any(
        f'"class": "{cls}"' in line for cls in maplist.SHIPPED)]
    if not shipped_lines:
        raise SystemExit(f"{MANIFEST_PATH} lists no shipped map")
    last = shipped_lines[-1]
    indent = re.match(r"\s*", lines[last]).group(0)
    fields = ", ".join(f"{json.dumps(k)}: {json.dumps(v, ensure_ascii=False)}" for k, v in entry.items())
    if not lines[last].rstrip("\r\n").endswith(","):
        lines[last] = lines[last].rstrip("\r\n") + ",\n"
        new_line = f"{indent}{{ {fields} }}\n"
    else:
        new_line = f"{indent}{{ {fields} }},\n"
    lines.insert(last + 1, new_line)
    text = "".join(lines)
    expected = json.loads(manifest_text)
    position = [e.get("class") in maplist.SHIPPED for e in expected["maps"]]
    expected["maps"].insert(len(position) - position[::-1].index(True), entry)
    if json.loads(text) != expected:
        raise SystemExit(f"couldn't add the entry to {MANIFEST_PATH} by its layout")
    return text


def submit_new(copy, text, name, onto, credit):
    manifest_text = show(onto, MANIFEST_PATH).decode("utf8")
    manifest = json.loads(manifest_text)
    map_id = slug(name)
    if not map_id:
        raise Rejected("Your map needs a name with letters or numbers in it. Give it one on the form.")
    taken = {entry["id"] for entry in manifest.get("maps", [])}
    taken |= {slug(entry.get("name") or "") for entry in manifest.get("maps", [])}
    file_name = f"{map_id}.json"
    if map_id in taken or show(onto, f"{FOLDER}/{file_name}") is not None:
        raise Rejected(f'There is already a map called "{name}". Pick another name for yours and submit it again.')
    entry = {"id": map_id, "file": file_name, "name": name, "class": "dev"}
    added = [(key, None, value) for key, value in copy.elements.items()]
    summary, _ = changelog(added, copy.elements)
    reply = [f'**Merged cleanly.** "{name}" is now a pull request a maintainer will review: {{link}}. Once it is in, '
             f"it ships as a test map: tick **Show dev maps** to find it. Nothing more to do.", "",
             f"Your map: {summary}."]
    body = [f"Map submission{credit}: a new map, **{name}**, as a `dev` map (shipped, listed under Show dev maps).",
            "Promoting it to `station` later is a one-line change in `maps.json`.", "",
            f"**Contents:** {summary}", "", "Made by `Tools/maps/submit.py`."]
    unknown = unknown_objects(copy, mapmodel.tables())
    if unknown:
        body[-1:-1] = [f"**Objects this checkout doesn't know** (the game skips them): {', '.join(unknown)}", ""]
    files = {f"{FOLDER}/{file_name}": with_chunks(text, drop=DROPPED).encode("utf8"),
             MANIFEST_PATH: manifest_with(manifest_text, entry).encode("utf8")}
    return Submission("clean", "\n".join(reply), f"New map {map_id} ({summary}) onto {onto}.",
                      title=f"Map submission: new map {name}", pr_body="\n".join(body), files=files)


def submit(data, file_name, onto, choice="", new_name="", map_id="", takes=None, credit=""):
    """Everything but publishing. Raises Rejected for a submission the mapper must fix."""
    name, text = read_export(data, file_name)
    recorded = decode(text)  # with its lineage, which only finds the base
    check(recorded, schema_of(onto))
    copy = decode(with_chunks(text, drop=DROPPED))
    manifest = json.loads(show(onto, MANIFEST_PATH).decode("utf8"))
    if new_name:
        choice = NEW_MAP
    entry, note = choose_map(recorded, manifest, map_id or choice, name)
    if entry is None:
        return submit_new(copy, text, (new_name or name).strip(), onto, credit)
    return submit_existing(recorded, copy, name, entry, onto, takes or {}, note, credit)


def rejected(message):
    reply = f"**We couldn't process this map.** {message}\n\nWhen it's fixed, attach the new zip to this issue."
    return Submission("rejected", reply, message)


# Publishing.

def remote_for(repo):
    for remote in git_text("remote").split():
        url = git_text("remote", "get-url", remote)
        if re.search(rf"[:/]{re.escape(repo)}(\.git)?/?$", url, re.IGNORECASE):
            return remote
    raise SystemExit(f"no remote points at {repo}; pass --remote")


def push_files(onto, files, message, branch, remote):
    """Commit files on top of onto without a checkout (a temporary index) and force-push it as branch."""
    with tempfile.TemporaryDirectory() as folder:
        env = {**os.environ, "GIT_INDEX_FILE": os.path.join(folder, "index")}
        git("read-tree", onto, env=env)
        for path, data in files.items():
            blob = git("hash-object", "-w", "--stdin", stdin=data).decode().strip()
            git("update-index", "--add", "--cacheinfo", f"100644,{blob},{path}", env=env)
        tree = git("write-tree", env=env).decode().strip()
    commit = git("commit-tree", tree, "-p", git_text("rev-parse", onto), "-F", "-",
                 stdin=message.encode("utf8")).decode().strip()
    git("push", "--force", remote, f"{commit}:refs/heads/{branch}")
    return commit


def co_author(login):
    try:
        user_id = gh("api", f"users/{login}", "--jq", ".id").strip()
    except (OSError, subprocess.CalledProcessError):
        return ""
    return f"\n\nCo-authored-by: {login} <{user_id}+{login}@users.noreply.github.com>"


def publish(result, branch, repo, remote, onto, issue=None, author=None):
    link = ""
    if result.status == "clean":
        message = result.title + (f" (#{issue})" if issue else "") + (co_author(author) if author else "")
        push_files(onto, result.files, message, branch, remote)
        base = onto.split("/", 1)[-1] if "/" in onto else onto
        existing = json.loads(gh("pr", "list", "--repo", repo, "--head", branch, "--state", "open", "--json", "url"))
        if existing:
            link = existing[0]["url"]
        else:
            link = gh("pr", "create", "--repo", repo, "--base", base, "--head", branch, "--title", result.title,
                      "--body-file", "-", stdin=result.pr_body.encode("utf8")).strip().splitlines()[-1]
    elif result.status == "conflicts":
        file_name, data = result.download
        path = f"map-submission/{file_name}"
        push_files(onto, {path: data}, f"Merged map for {file_name} (not for merging)", branch, remote)
        link = f"https://github.com/{repo}/raw/{urllib.parse.quote(branch)}/{urllib.parse.quote(path)}"
    reply = result.reply.replace("{link}", link)
    if issue:
        gh("issue", "comment", str(issue), "--repo", repo, "--body-file", "-", stdin=reply.encode("utf8"))
    return link, reply


def write_out(result, out):
    out.mkdir(parents=True, exist_ok=True)
    (out / "reply.md").write_text(result.reply, encoding="utf8")
    if result.report:
        (out / "report.txt").write_text(result.report + "\n", encoding="utf8")
    if result.pr_body:
        (out / "pr.md").write_text(f"# {result.title}\n\n{result.pr_body}\n", encoding="utf8")
    for path, data in result.files.items():
        target = out / "files" / path
        target.parent.mkdir(parents=True, exist_ok=True)
        target.write_bytes(data)
    if result.download:
        (out / result.download[0]).write_bytes(result.download[1])


def _parse_takes(values):
    takes = {}
    for value in values or []:
        spot, _, side = value.partition("=")
        if side not in ("yours", "current"):
            raise SystemExit(f"--take {value}: use ID=yours or ID=current")
        takes[spot] = side
    return takes


def main(argv=None):
    parser = argparse.ArgumentParser(description=__doc__.split("\n\n")[0])
    parser.add_argument("source", help="an exported .zip, a map .json, or an issue number")
    which = parser.add_mutually_exclusive_group()
    which.add_argument("--map", help="the official map's id it builds on, when it records none")
    which.add_argument("--new", metavar="NAME", help="submit it as a new dev map with this name")
    parser.add_argument("--take", action="append", metavar="ID=SIDE", help="c1=yours or c1=current")
    parser.add_argument("--onto", help="the revision to merge onto (default develop)")
    parser.add_argument("--out", help="where to write the results (default: a new temporary folder)")
    parser.add_argument("--repo", default=DEFAULT_REPO)
    parser.add_argument("--remote", help="the remote to push to (default: the one pointing at --repo)")
    parser.add_argument("--publish", action="store_true", help="push the branch, open the PR and reply on the issue")
    args = parser.parse_args(argv)
    takes = _parse_takes(args.take)
    onto = args.onto or default_onto()
    issue = int(args.source) if args.source.isdigit() else None
    out = pathlib.Path(args.out or tempfile.mkdtemp(prefix="ss3d-map-submission-"))

    author, form = None, {}
    try:
        if issue:
            form, author, url = read_issue(issue, args.repo)
            if url is None:
                raise Rejected(f"There's no map zip attached to this issue. {READ_AGAIN}")
            data, file_name = download(url), urllib.parse.unquote(url.rsplit("/", 1)[-1])
            if len(data) > MAX_MAP_BYTES:
                raise Rejected("This map is too large to process. Ask on Discord for help.")
        else:
            data, file_name = pathlib.Path(args.source).read_bytes(), pathlib.Path(args.source).name
        new_name = args.new or (form.get(FORM_NAME, "") if form.get(FORM_MAP) == NEW_MAP else "")
        credit = f" from @{author} in #{issue}" if issue else ""
        result = submit(data, file_name, onto, form.get(FORM_MAP, ""), new_name, args.map or "", takes, credit)
    except Rejected as error:
        result = rejected(str(error))

    write_out(result, out)
    tag = str(issue) if issue else slug(pathlib.Path(args.source).stem) or "map"
    branch = BRANCH_PREFIX + tag
    if args.publish:
        link, reply = publish(result, branch, args.repo, args.remote or remote_for(args.repo), onto, issue, author)
        (out / "reply.md").write_text(reply, encoding="utf8")
        print(link or "replied")
    print(result.reply if not args.publish else "")
    print(f"\n{result.status}: written to {out}", file=sys.stderr)
    return {"clean": 0, "conflicts": 1}.get(result.status, 2)


if __name__ == "__main__":
    sys.exit(main())
