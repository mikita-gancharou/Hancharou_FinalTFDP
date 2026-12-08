#!/usr/bin/env python3
"""Join a transcribed playtest recording with the game's telemetry.

For every spoken comment and every mark (F8 / right stick click) it writes what the game was
doing at that moment: the screen, the player's car (lap, position, place on the track,
speed, surface, inputs, slide) and the events around it (hits, respawns, items, alerts).
With --frames it also cuts a still from the video for each one.

    python3 Tools/Playtest/timeline.py ~/Videos/"2026-12-03 18-40-12.transcript.json" --frames

Writes <recording>.timeline.md (and <recording>.frames/) next to the recording. Telemetry
sessions are found in Builds/Playtest/Telemetry by time; --telemetry picks one folder.
Standard library only, plus ffmpeg for the stills.
"""

import argparse
import bisect
import csv
import datetime as dt
import glob
import json
import os
import subprocess

HERE = os.path.dirname(os.path.abspath(__file__))
DEFAULT_TELEMETRY = os.path.normpath(os.path.join(HERE, "..", "..", "Builds", "Playtest", "Telemetry"))

BEFORE = 8.0  # seconds of events shown before a comment
AFTER = 2.0
QUIET = {"perf"}

# Junction, distance along the lap in metres (approximate) -> where that is.
SECTORS = [
    (0, "start straight"),
    (90, "T1"),
    (150, "arena exit, gravel"),
    (230, "descent to the quarry"),
    (300, "under the bridge"),
    (400, "quarry berms"),
    (590, "ford"),
    (680, "right-hander after the ford"),
    (770, "climb out of the quarry"),
    (850, "bridge"),
    (950, "concrete chicane"),
    (1060, "level crossing"),
    (1130, "joker split, back straight"),
    (1230, "tabletop jump"),
    (1300, "back straight end"),
    (1340, "last berm, joker merge"),
    (1430, "run to the line"),
]


def sector(distance):
    name = SECTORS[0][1]
    for start, label in SECTORS:
        if distance >= start:
            name = label
    return name


def parse_clock(date, text, previous):
    t = dt.datetime.combine(date, dt.datetime.strptime(text[:12].ljust(12, "0"), "%H:%M:%S.%f").time())
    if previous is not None and t < previous - dt.timedelta(hours=12):
        t += dt.timedelta(days=1)  # past midnight
    return t


def load_session(folder):
    events, samples = [], []
    date, previous = dt.date.today(), None
    with open(os.path.join(folder, "events.jsonl"), encoding="utf-8") as f:
        for line in f:
            line = line.strip()
            if not line:
                continue
            e = json.loads(line)
            if e.get("type") == "session" and "date" in e:
                date = dt.date.fromisoformat(e["date"])
            e["_at"] = previous = parse_clock(date, e["wall"], previous)
            events.append(e)
    path = os.path.join(folder, "samples.csv")
    if os.path.exists(path):
        previous = None
        with open(path, encoding="utf-8") as f:
            for row in csv.DictReader(f):
                row["_at"] = previous = parse_clock(date, row["wall"], previous)
                samples.append(row)
    return events, samples


def find_sessions(root, start, end):
    chosen = []
    for folder in sorted(glob.glob(os.path.join(root, "*"))):
        if not os.path.exists(os.path.join(folder, "events.jsonl")):
            continue
        events, samples = load_session(folder)
        if events and events[0]["_at"] <= end and events[-1]["_at"] >= start:
            chosen.append((folder, events, samples))
    return chosen


def nearest(rows, at, window=1.5):
    if not rows:
        return None
    keys = [r["_at"] for r in rows]
    i = bisect.bisect_left(keys, at)
    best = None
    for j in (i - 1, i):
        if 0 <= j < len(rows):
            gap = abs((rows[j]["_at"] - at).total_seconds())
            if gap <= window and (best is None or gap < best[0]):
                best = (gap, rows[j])
    return best[1] if best else None


def describe_sample(s):
    def f(key, digits=0):
        try:
            return f"{float(s[key]):.{digits}f}"
        except (KeyError, ValueError):
            return "?"

    try:
        place = sector(float(s["distance"]))
    except (KeyError, ValueError):
        place = "?"
    joker = ", in the joker" if s.get("on_joker") == "1" else ""
    return (
        f"{s['player']} lap {s['lap']}, P{s['position']}, {f('distance')} m ({place}{joker}), lateral {f('lateral', 1)} m, "
        f"{f('kmh')} km/h, gear {s['gear']}, {s['surface'] or 'air'}, wheels {s['wheels']}/4; "
        f"throttle {f('throttle', 2)}, brake {f('brake', 2)}, steer {f('steer', 2)}, handbrake {s['handbrake']}, nitro {s['nitro_btn']}; "
        f"slip {f('slip_deg')} deg, lat g {f('lat_g', 2)}, health {f('health')}"
    )


def describe_event(e, at):
    rest = ", ".join(f"{k}={v}" for k, v in e.items() if not k.startswith("_") and k not in ("wall", "t", "type"))
    offset = (e["_at"] - at).total_seconds()
    return f"{offset:+5.1f}s {e['type']}{': ' + rest if rest else ''}"


def screen_at(events, at):
    scene = menu = None
    for e in events:
        if e["_at"] > at:
            break
        if e["type"] == "scene":
            scene, menu = e.get("name"), None
        elif e["type"] == "menu":
            menu = e.get("screen")
    return f"{scene or '?'}" + (f" / {menu}" if menu and scene == "MainMenu" else "")


def still(video, offset, path):
    subprocess.run(
        ["ffmpeg", "-loglevel", "error", "-y", "-ss", f"{max(0.0, offset):.2f}", "-i", video, "-frames:v", "1", "-vf", "scale=1280:-2", "-q:v", "4", path],
        check=False,
    )
    return os.path.exists(path)


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("transcript", help="<recording>.transcript.json from transcribe.py")
    p.add_argument("--telemetry", default=None, help="one session folder; default: sessions in Builds/Playtest/Telemetry that overlap")
    p.add_argument("--frames", action="store_true", help="cut a still from the video for each comment and mark")
    args = p.parse_args()

    with open(args.transcript, encoding="utf-8") as f:
        tr = json.load(f)
    started = dt.datetime.fromisoformat(tr["started"])
    ended = started + dt.timedelta(seconds=tr["length_s"])
    video = tr["recording"]

    if args.telemetry:
        sessions = [(args.telemetry, *load_session(args.telemetry))]
    else:
        sessions = find_sessions(DEFAULT_TELEMETRY, started, ended)
    events = sorted((e for _, ev, _ in sessions for e in ev), key=lambda e: e["_at"])
    samples = sorted((s for _, _, sm in sessions for s in sm), key=lambda s: s["_at"])
    by_player = {}
    for s in samples:
        by_player.setdefault(s["player"], []).append(s)

    # Comments and marks, in time order.
    moments = [("comment", started + dt.timedelta(seconds=s["start"]), s) for s in tr["segments"]]
    moments += [("mark", e["_at"], e) for e in events if e["type"] == "mark" and started <= e["_at"] <= ended]
    moments.sort(key=lambda m: m[1])

    base = os.path.splitext(args.transcript)[0]
    if base.endswith(".transcript"):
        base = base[: -len(".transcript")]
    frames = base + ".frames"
    if args.frames:
        os.makedirs(frames, exist_ok=True)

    out = [
        f"# Playtest timeline: {os.path.basename(video)}",
        "",
        f"Recording {started:%Y-%m-%d %H:%M:%S} to {ended:%H:%M:%S} ({tr['start_source']}), {len(tr['segments'])} comments, "
        f"{sum(1 for m in moments if m[0] == 'mark')} marks.",
        "Telemetry: " + (", ".join(os.path.basename(s[0]) for s in sessions) or "none found for this time"),
        "",
    ]
    for n, (kind, at, item) in enumerate(moments, 1):
        offset = (at - started).total_seconds()
        stamp = f"{at:%H:%M:%S} | {int(offset) // 60:02d}:{int(offset) % 60:02d}"
        if kind == "comment":
            out.append(f"## {n}. [{stamp}] {item['text']}")
        else:
            out.append(f"## {n}. [{stamp}] MARK {item.get('n')}")
        out.append(f"- Screen: {screen_at(events, at)}")
        for player in sorted(by_player):
            s = nearest(by_player[player], at)
            if s:
                out.append(f"- Car: {describe_sample(s)}")
        until = AFTER + (item["end"] - item["start"] if kind == "comment" else 0.0)
        window = [e for e in events if -BEFORE <= (e["_at"] - at).total_seconds() <= until and e["type"] not in QUIET and e is not item]
        for e in window:
            out.append(f"  - {describe_event(e, at)}")
        if args.frames and os.path.exists(video):
            name = f"{n:03d}_{kind}.jpg"
            if still(video, offset + (0.5 if kind == "comment" else 0.0), os.path.join(frames, name)):
                out.append(f"- Frame: {os.path.basename(frames)}/{name}")
        out.append("")

    with open(base + ".timeline.md", "w", encoding="utf-8") as f:
        f.write("\n".join(out))
    print(f"{len(moments)} moments -> {base}.timeline.md")


if __name__ == "__main__":
    main()
