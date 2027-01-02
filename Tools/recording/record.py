#!/usr/bin/env python3
"""Film a feature in the running game and cut the takes into labelled videos.

  record.py shoot StrikeRecording --out artifacts/recordings/strikes/after   play and film it, check the takes, add them to the folder
  record.py check <takes>                                                    sound, sync and dropped frames of filmed takes
  record.py moments <takes>                                                  what happened at each take's marked moment, as one image
  record.py cut <takes> [--full]                                             one labelled video of about a minute, and a contact sheet
  record.py compare <before> <after> [--full]                                the same, both side by side

A takes folder holds one <nnn>-<scenario>-<angle>.mkv/.wav/.json per take. How to write a recording and read the results:
.claude/skills/record-validation/SKILL.md. ffmpeg comes from SS3D_FFMPEG, else the PATH.
"""

import argparse
import array
import json
import os
import re
import shutil
import socket
import subprocess
import sys
import tempfile
import time
import wave
from concurrent.futures import ThreadPoolExecutor
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
FONT = "Assets/Art/Font/Fonts/ChakraPetch-SemiBold.ttf"
ENCODE = ["-c:v", "libx264", "-preset", "medium", "-crf", "18", "-pix_fmt", "yuv420p", "-r", "60",
          "-c:a", "aac", "-b:a", "192k", "-ar", "48000", "-ac", "2"]

# Past these a take is no evidence: the sound is late enough to see, lost, or the picture stutters.
MAX_SYNC_MS = 50
MAX_MISSING_AUDIO_S = 0.06
MIN_DRAWN_SHARE = 0.9
SILENT_DB = -60.0


def ffmpeg(*args):
    program = os.environ.get("SS3D_FFMPEG") or shutil.which("ffmpeg")
    if not program:
        sys.exit("error: no ffmpeg on the PATH; install it or set SS3D_FFMPEG")
    done = subprocess.run([program, "-hide_banner", "-nostdin", "-y", *map(str, args)], capture_output=True, text=True,
                          encoding="utf-8", errors="replace")
    if done.returncode:
        sys.exit(f"error: ffmpeg {' '.join(map(str, args))}\n{done.stderr[-3000:]}")
    return done.stderr


def takes_in(folder, clapper=False):
    takes = [json.loads(path.read_text(encoding="utf-8")) for path in sorted(Path(folder).glob("[0-9]*.json"))]
    if not takes:
        sys.exit(f"error: no takes in {folder}")
    return [take for take in takes if (take["scenario"] == "clapper") == clapper]


# --- shoot -----------------------------------------------------------------------------------------------------------

def shoot(args):
    project = Path(args.project).resolve()
    out = Path(args.out).resolve()
    if (project / "Temp/UnityLockfile").exists() and not unlocked(project / "Temp/UnityLockfile"):
        sys.exit(f"error: a Unity Editor has {project} open. Film from another checkout (--project), see the skill.")
    # Filmed aside and merged at the end: a run that fails leaves the takes already there alone.
    filmed = out / "filming"
    shutil.rmtree(filmed, ignore_errors=True)
    filmed.mkdir(parents=True)
    version = re.search(r"m_EditorVersion: (\S+)", (project / "ProjectSettings/ProjectVersion.txt").read_text()).group(1)
    editor = os.environ.get("UNITY_EDITOR_PATH") or (
        f"C:/Program Files/Unity/Hub/Editor/{version}/Editor/Unity.exe" if os.name == "nt"
        else str(Path.home() / f"Unity/Hub/Editor/{version}/Editor/Unity"))
    log = filmed / "editor.log"
    environment = dict(os.environ, SS3D_RECORDING=args.recording, SS3D_RECORDING_ONLY=args.only, SS3D_RECORDING_DIR=str(filmed),
                       SS3D_FFMPEG=os.environ.get("SS3D_FFMPEG") or shutil.which("ffmpeg") or "",
                       # A take calls no paid service unless the caller sets this to "on".
                       SS3D_STATION_AI=os.environ.get("SS3D_STATION_AI") or "off")
    print(f"filming {args.recording} from {project} into {out}", flush=True)
    # With its window: a batchmode editor draws no Game view to film.
    unity = subprocess.Popen([editor, "-projectPath", str(project), "-buildTarget", "Win64" if os.name == "nt" else "Linux64",
                              "-standaloneBuildSubtarget", "Player", "-ignorecompilererrors", "-releaseCodeOptimization", f"-map={args.map}", f"-port={free_port()}",
                              "-executeMethod", "SS3D.Tests.Recording.RecordingRun.Start", "-logFile", str(log)], env=environment)
    good = watch(unity, log, args.timeout * 60)
    good &= check(filmed)
    if not good:
        sys.exit(f"error: not every take is good, so {out} is unchanged; what was filmed is in {filmed}")
    merge(filmed, out)
    shutil.rmtree(filmed)


def merge(filmed, takes):
    """Moves every take in filmed into takes, over the one of the same scenario and angle; a new one goes to the end."""
    numbers = [0]
    kept = {}
    for path in sorted(takes.glob("[0-9]*.json")):
        old = json.loads(path.read_text(encoding="utf-8"))
        numbers.append(int(old["file"][:3]))
        kept[old["scenario"], old["angle"]] = old["file"]
    for path in sorted(filmed.glob("[0-9]*.json")):
        take = json.loads(path.read_text(encoding="utf-8"))
        source, name = take["file"], kept.get((take["scenario"], take["angle"]))
        if name is None:
            fresh = int(source[:3])
            fresh = max(numbers) + 1 if kept and fresh in numbers else fresh
            numbers.append(fresh)
            name = f"{fresh:03}{source[3:]}"
        for part in filmed.glob(source + ".*"):
            if part.suffix != ".json":
                os.replace(part, takes / (name + part.suffix))
        (takes / f"{name}.json").write_text(json.dumps({**take, "file": name}, indent=4), encoding="utf-8")
        path.unlink()


def watch(unity, log, timeout):
    """Echoes the run's own log lines until the editor quits. An editor with nothing to film never quits by itself."""
    start, seen, good = time.monotonic(), 0, False
    while True:
        ended = unity.poll() is not None
        text = log.read_text(encoding="utf-8", errors="replace") if log.exists() else ""
        lines = re.findall(r"^\[Recording\] .*$", text, re.M)
        for line in lines[seen:]:
            print(line, flush=True)
            good = line == "[Recording] finished: done"
        seen = len(lines)
        errors = sorted(set(re.findall(r"^.*error CS\d+.*$", text, re.M)))
        problem = ("it does not compile\n" + "\n".join(errors[:20]) if errors
                   else f"the server did not start; read {log}" if "Server failed to start" in text
                   else f"not finished after {timeout / 60:.0f} minutes; read {log}" if time.monotonic() - start > timeout
                   else f"Unity quit (exit {unity.returncode}) before it finished; read {log}" if ended and not any("finished:" in line for line in lines)
                   else None)
        if problem:
            if not ended:
                unity.terminate()
            sys.exit(f"error: {problem}")
        if ended:
            return good
        time.sleep(2)


def free_port():
    """Any other running game keeps the usual one."""
    with socket.socket(socket.AF_INET, socket.SOCK_DGRAM) as probe:
        probe.bind(("", 0))
        return probe.getsockname()[1]


def unlocked(lockfile):
    """An editor that is gone leaves the file behind, but not the lock on it."""
    try:
        with open(lockfile, "r+b"):
            return True
    except OSError:
        return False


# --- check -----------------------------------------------------------------------------------------------------------

def sound_of(path):
    with wave.open(str(path)) as wav:
        rate, channels = wav.getframerate(), wav.getnchannels()
        samples = array.array("h", wav.readframes(wav.getnframes()))
    return rate, samples[::channels]


def decibels(path):
    text = ffmpeg("-i", path, "-af", "volumedetect", "-f", "null", "-")
    peak = float(re.search(r"max_volume: (\S+) dB", text).group(1))
    mean = float(re.search(r"mean_volume: (\S+) dB", text).group(1))
    return peak, mean


def onsets(levels, step, threshold, gap):
    """Times (s) the level first passes the threshold, each at least `gap` after the last."""
    times, quiet_since = [], -gap
    for index, level in enumerate(levels):
        at = index * step
        if level > threshold:
            if at - quiet_since >= gap:
                times.append(at)
            quiet_since = at
    return times


def sync_of(folder, take):
    """Milliseconds each beep comes after its flash in the clapper take."""
    folder = Path(folder)
    rate, samples = sound_of(folder / f"{take['file']}.wav")
    window = rate // 1000
    loud = [max(map(abs, samples[i:i + window])) for i in range(0, len(samples) - window, window)]
    beeps = onsets(loud, 0.001, max(loud) * 0.7, 0.3)
    with tempfile.TemporaryDirectory() as scratch:
        # Forward slashes and no drive colon: the filter reads ':' as its own separator.
        report = Path(scratch) / "luma.txt"
        program = os.environ.get("SS3D_FFMPEG") or shutil.which("ffmpeg")
        subprocess.run([program, "-loglevel", "error", "-i", str((folder / f"{take['file']}.mkv").resolve()), "-vf",
                        "signalstats,metadata=print:key=lavfi.signalstats.YAVG:file=luma.txt", "-f", "null", "-"], cwd=scratch, check=True)
        luma = [float(value) for value in re.findall(r"YAVG=(\S+)", report.read_text())]
    flashes = onsets(luma, 1 / take["film"]["fps"], 200, 0.3)
    if len(flashes) != 3 or len(beeps) != 3:
        return None, f"{len(flashes)} flashes and {len(beeps)} beeps instead of 3 and 3"
    return [round((beep - flash) * 1000) for flash, beep in zip(flashes, beeps)], None


def check(folder):
    good = True
    claps = takes_in(folder, clapper=True)
    if claps:
        offsets, problem = sync_of(folder, claps[0])
        in_sync = offsets is not None and max(map(abs, offsets)) <= MAX_SYNC_MS
        good &= in_sync
        print(f"{'ok  ' if in_sync else 'FAIL'} sound after picture: {problem or ', '.join(f'{o} ms' for o in offsets)}")
    else:
        good = False
        print("FAIL no clapper take: sync is unproven")

    takes = takes_in(folder)
    with ThreadPoolExecutor(8) as pool:
        levels = list(pool.map(lambda take: decibels(Path(folder) / f"{take['file']}.wav"), takes))
    print(f"{'':5}{'take':52}{'s':>6}{'drawn':>8}{'fps':>6}{'peak dB':>9}{'mean dB':>9}")
    for take, (peak, mean) in zip(takes, levels):
        film = take["film"]
        drawn = film["drawnFrames"] / film["frames"]
        problems = [text for bad, text in (
            (peak < SILENT_DB, "silent"),
            (peak > -0.1, "clipping"),
            (drawn < MIN_DRAWN_SHARE, "stutters"),
            (film["missingAudioSeconds"] > MAX_MISSING_AUDIO_S, f"lost {film['missingAudioSeconds']:.2f} s of sound")) if bad]
        good &= not problems
        print(f"{'FAIL' if problems else 'ok  '} {take['file'][:51]:52}{film['seconds']:6.1f}{drawn:8.0%}{film['gameFps']:6.0f}{peak:9.1f}{mean:9.1f}  {', '.join(problems)}")
    return good


# --- moments ---------------------------------------------------------------------------------------------------------

def moments(args):
    """One row per take: the frames right after its first marked moment, to see that what the caption says is what happened."""
    folder, takes = Path(args.takes).resolve(), takes_in(args.takes)
    offsets = (0.1, 0.2, 0.3, 0.45, 0.7)
    sheet = Path(args.takes) / "moments.jpg"
    with tempfile.TemporaryDirectory() as scratch:
        labels = Labels(scratch)

        def row(numbered):
            number, take = numbered
            start = next((beat["at"] for beat in take["beats"] if beat["replay"]), take["beats"][0]["at"] if take["beats"] else 0.0)
            pictures = "+".join(f"eq(n,{min(int((start + offset) * take['film']['fps']), take['film']['frames'] - 1)})" for offset in offsets)
            run_in(scratch, "-i", folder / f"{take['file']}.mkv", "-vf", f"select='{pictures}',scale=480:-1,tile={len(offsets)}x1,"
                   + labels.text(f"{take['scenario']} - {take['angle']}", 22, 8, 8), "-frames:v", "1", f"row{number:03}.png")

        with ThreadPoolExecutor(6) as pool:
            list(pool.map(row, enumerate(takes)))
        run_in(scratch, "-i", "row%03d.png", "-vf", f"tile=1x{len(takes)}", "-frames:v", "1", "-q:v", "3", sheet.resolve())
    print(sheet)


# --- cut and compare -------------------------------------------------------------------------------------------------

class Labels:
    """drawtext filters. Each text goes through a file, so any character in it is safe, and paths are relative to the scratch folder."""

    def __init__(self, scratch):
        self.scratch = Path(scratch)
        self.count = 0
        shutil.copy(ROOT / FONT, self.scratch / "font.ttf")

    def text(self, text, size, x, y, colour="white", when=None):
        self.count += 1
        name = f"text{self.count}.txt"
        (self.scratch / name).write_text(text, encoding="utf-8")
        enable = f":enable='between(t,{when[0]:.3f},{when[1]:.3f})'" if when else ""
        return (f"drawtext=fontfile=font.ttf:textfile={name}:expansion=none:fontsize={size}:fontcolor={colour}:x={x}:y={y}"
                f":box=1:boxcolor=black@0.62:boxborderw={size // 3}{enable}")

    def beats(self, clip, size=40, y="h-text_h-150"):
        """The captions of a clip at full speed: each stands until the next one or the clip's end."""
        take, start, end, _ = clip
        times = [beat["at"] for beat in take["beats"]] + [take["film"]["seconds"]]
        return [self.text(beat["text"], size, "(w-text_w)/2", y, when=(max(times[i], start) - start, min(times[i + 1], end) - start - 0.001))
                for i, beat in enumerate(take["beats"]) if times[i] < end and times[i + 1] > start]


def run_in(scratch, *args):
    program = os.environ.get("SS3D_FFMPEG") or shutil.which("ffmpeg")
    done = subprocess.run([program, "-hide_banner", "-nostdin", "-y", *map(str, args)], cwd=scratch, capture_output=True,
                          text=True, encoding="utf-8", errors="replace")
    if done.returncode:
        raise RuntimeError(done.stderr[-3000:])


def spans(take, before=0.05, longest=None):
    """The moments (start, end) the recording marked for a replay, or else its whole action."""
    times = [beat["at"] for beat in take["beats"]] + [take["film"]["seconds"]]
    marked = [i for i, beat in enumerate(take["beats"]) if beat["replay"]]
    found = [(times[i], times[i + 1]) for i in marked] or [(times[0], times[-1])]
    return [(max(0.0, start - before), min(end, start + longest) if longest else end) for start, end in found]


def chosen(takes, scenes):
    """The takes of the scenarios asked for, in the order asked; all of them without any."""
    if not scenes:
        return takes
    picked = []
    for name in scenes:
        picked += [take for take in takes if name.lower() in take["scenario"].lower() and take not in picked]
    if not picked:
        sys.exit("error: no scenario is called any of: " + ", ".join(scenes))
    return picked


def plan(takes, full, slow):
    """
    The clips of a video, in order, as (take, start, end, speed). Short: each scenario's first marked moment, at full speed from its
    first angle, slowed down from its second, and as a player sees it. Full: every take whole, its marked moments slowed after it.
    """
    clips = []
    if full:
        for take in takes:
            clips.append((take, 0.0, take["film"]["seconds"], 1.0))
            # The game view is there for what a player sees.
            clips += [(take, *span, slow) for span in spans(take) if slow and take["angle"] != "Game view"]
        return clips
    for scenario in dict.fromkeys(take["scenario"] for take in takes):
        angles = [take for take in takes if take["scenario"] == scenario]
        close = [take for take in angles if take["angle"] != "Game view"] or angles
        clips.append((close[0], *spans(close[0], 0.35, 1.3)[0], 1.0))
        if slow:
            clips.append((close[min(1, len(close) - 1)], *spans(close[min(1, len(close) - 1)], 0.0, 0.9)[0], slow))
        clips += [(take, *spans(take, 0.35, 1.3)[0], 1.0) for take in angles if take["angle"] == "Game view"]
    return clips


def join(parts, out, scratch):
    listing = Path(scratch) / "parts.txt"
    listing.write_text("".join(f"file '{part.name}'\n" for part in parts), encoding="utf-8")
    run_in(scratch, "-f", "concat", "-safe", "0", "-i", listing.name, "-c", "copy", "-movflags", "+faststart", Path(out).resolve())


def inputs(folder, take):
    base = Path(folder).resolve() / take["file"]
    return ["-i", f"{base}.mkv", "-i", f"{base}.wav"]


def render(jobs, scratch):
    """Each job is (part name, ffmpeg arguments); a few at once, as x264 already uses several cores each."""
    with ThreadPoolExecutor(3) as pool:
        list(pool.map(lambda job: run_in(scratch, *job[1], *ENCODE, job[0]), jobs))
    return [Path(scratch) / name for name, _ in jobs]


def trimmed(source, clip, out):
    _, start, end, speed = clip
    return f"{source}trim={start:.3f}:{end:.3f},setpts=(PTS-STARTPTS)/{speed},fps=60{out}"


def length(clip):
    return (clip[2] - clip[1]) / clip[3]


SILENCE = ["-f", "lavfi", "-i", "anullsrc=r=48000:cl=stereo"]


def cut(args):
    out = Path(args.out or Path(args.takes) / "recording.mp4")
    with tempfile.TemporaryDirectory() as scratch:
        labels, jobs = Labels(scratch), []
        for number, clip in enumerate(plan(chosen(takes_in(args.takes), args.scenes), args.full, args.slow)):
            take, start, end, speed = clip
            titles = [labels.text(take["scenario"], 46, 40, 40), labels.text(take["angle"], 32, 40, 118, "0xffd479")]
            texts = labels.beats(clip) if speed == 1 else [labels.text(f"{speed:g}x speed, no sound", 32, 40, 180, "0x9ad0ff")]
            graph = trimmed("[0:v]", clip, ",") + ",".join(titles + texts) + "[v];" + sound_part(1 if speed == 1 else 2, clip, "[a]")
            jobs.append((f"{number:03}.mp4", [*inputs(args.takes, take), *SILENCE, "-filter_complex", graph,
                                             "-map", "[v]", "-map", "[a]", "-t", f"{length(clip):.3f}"]))
        join(render(jobs, scratch), out, scratch)
    finish(out)


def compare(args):
    """Both pictures, trimmed at the sides, between a bar of titles above and one of captions below."""
    old_takes, new_takes = (chosen(takes_in(folder), args.scenes) for folder in (args.before, args.after))
    old_keys, new_keys = ([(take["scenario"], take["angle"]) for take in takes] for takes in (old_takes, new_takes))
    if set(old_keys) == set(new_keys):
        # Filmed bit by bit, the two sets may hold them in another order.
        new_takes = [new_takes[new_keys.index(key)] for key in old_keys]
    else:
        sys.exit("error: not the same takes in both: " + "; ".join(" / ".join(key) for key in set(old_keys) ^ set(new_keys)))
    out = Path(args.out or Path(args.after) / "before-after.mp4")
    with tempfile.TemporaryDirectory() as scratch:
        labels, jobs = Labels(scratch), []
        pairs = zip(plan(old_takes, args.full, args.slow), plan(new_takes, args.full, args.slow))
        for number, (old, new) in enumerate(pairs):
            speed, graph = new[3], []
            for clip, source, name, colour, held in ((old, "[0:v]", "BEFORE", "0xff9a8a", "[l]"), (new, "[2:v]", "AFTER", "0x9be89b", "[r]")):
                graph.append(",".join([
                    trimmed(source, clip, ",") + "tpad=stop_mode=clone:stop_duration=60,crop=1200:1080,scale=960:864,pad=960:1080:0:130:0x14141a",
                    labels.text(name, 48, "(w-text_w)/2", 62, colour), *(labels.beats(clip, 34, "h-62") if speed == 1 else [])]) + held)
            shared = ["drawbox=x=958:y=130:w=4:h=864:color=white@0.8:t=fill",
                      labels.text(f"{new[0]['scenario']}  ·  {new[0]['angle']}", 36, "(w-text_w)/2", 10)]
            if speed != 1:
                shared.append(labels.text(f"{speed:g}x speed, no sound", 34, "(w-text_w)/2", "h-62", "0x9ad0ff"))
            graph.append("[l][r]hstack," + ",".join(shared) + "[v]")
            graph.append(sound_part(4, new, "[a]") if speed != 1 else both_sounds(old, new) if args.sound == "both"
                         else sound_part(1, old, "[a]") if args.sound == "before" else sound_part(3, new, "[a]"))
            jobs.append((f"{number:03}.mp4", [*inputs(args.before, old[0]), *inputs(args.after, new[0]), *SILENCE, "-filter_complex",
                                             ";".join(graph), "-map", "[v]", "-map", "[a]", "-t", f"{max(length(old), length(new)):.3f}"]))
        join(render(jobs, scratch), out, scratch)
    finish(out)


def sound_part(source, clip, out):
    """A clip's own sound, faded over its ends so the cuts don't click; padded, as the clip's length is set by its picture."""
    _, start, end, _ = clip
    return (f"[{source}:a]atrim={start:.3f}:{end:.3f},asetpts=PTS-STARTPTS,afade=t=in:d=0.02,"
            f"afade=t=out:st={max(0.0, end - start - 0.04):.3f}:d=0.04,apad{out}")


def both_sounds(old, new):
    """Before in the left ear, after in the right, as they stand on screen."""
    mono = ";[{0}]pan=mono|c0=0.5*c0+0.5*c1[{0}m]"
    return (sound_part(1, old, "[bl]") + mono.format("bl") + ";" + sound_part(3, new, "[ar]") + mono.format("ar")
            + ";[blm][arm]join=inputs=2:channel_layout=stereo[a]")


def finish(out):
    """A contact sheet beside the video, and the finished file's own sound level."""
    seconds = duration(out)
    sheet = out.with_name(out.stem + "-sheet.jpg")
    ffmpeg("-i", out, "-vf", f"fps={30 / seconds:.6f},scale=640:-1,tile=5x6", "-frames:v", "1", "-q:v", "3", sheet)
    peak, mean = decibels(out)
    print(f"{out}  {seconds:.0f} s, {out.stat().st_size / 1e6:.0f} MB, sound peak {peak:.1f} dB, mean {mean:.1f} dB\n{sheet}")
    if peak < SILENT_DB:
        sys.exit("error: the finished video is silent")


def duration(path):
    text = subprocess.run([os.environ.get("SS3D_FFMPEG") or shutil.which("ffmpeg"), "-i", str(path)], capture_output=True, text=True,
                          encoding="utf-8", errors="replace").stderr
    hours, minutes, seconds = re.search(r"Duration: (\d+):(\d+):([\d.]+)", text).groups()
    return int(hours) * 3600 + int(minutes) * 60 + float(seconds)


def main():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    commands = parser.add_subparsers(required=True)

    command = commands.add_parser("shoot", help="play a recording in its own Unity Editor and film it")
    command.add_argument("recording", help="the Recording class")
    command.add_argument("--only", default="", help="film only the scenarios whose name contains this, or one of these: 'a|b'")
    command.add_argument("--out", required=True, help="the feature's folder of takes: those filmed now replace the same ones in it, the rest stay")
    command.add_argument("--project", default=ROOT, help="the checkout to film (default: this one)")
    command.add_argument("--map", default="RuntimeStation", help="the station it plays on")
    command.add_argument("--timeout", type=float, default=30, help="minutes")
    command.set_defaults(run=shoot)

    command = commands.add_parser("check", help="sound, sync and dropped frames")
    command.add_argument("takes")
    command.set_defaults(run=lambda args: sys.exit(0 if check(args.takes) else 1))

    command = commands.add_parser("moments", help="a sheet of the frames right after each take's marked moment")
    command.add_argument("takes")
    command.set_defaults(run=moments)

    command = commands.add_parser("cut", help="one labelled video, about 6 s a scenario")
    command.add_argument("takes")
    command.add_argument("--slow", type=float, default=0.35, help="speed of the slow replays; 0 for none")
    command.add_argument("--full", action="store_true", help="every take whole, not each scenario's marked moment")
    command.add_argument("--out")
    command.add_argument("--scenes", nargs="+", help="only the scenarios whose names contain one of these, in this order")
    command.set_defaults(run=cut)

    command = commands.add_parser("compare", help="before and after side by side")
    command.add_argument("before")
    command.add_argument("after")
    command.add_argument("--slow", type=float, default=0.35, help="speed of the slow replays; 0 for none")
    command.add_argument("--full", action="store_true", help="every take whole, not each scenario's marked moment")
    command.add_argument("--sound", choices=("after", "before", "both"), default="after", help="both: before left, after right")
    command.add_argument("--out")
    command.add_argument("--scenes", nargs="+", help="only the scenarios whose names contain one of these, in this order")
    command.set_defaults(run=compare)

    args = parser.parse_args()
    args.run(args)


if __name__ == "__main__":
    main()
