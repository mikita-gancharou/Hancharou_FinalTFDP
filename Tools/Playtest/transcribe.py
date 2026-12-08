#!/usr/bin/env python3
"""Transcribe a playtest recording (OBS video or audio) with GigaAM, with wall-clock times.

Writes <recording>.transcript.json and <recording>.transcript.txt next to the recording.
Speech is cut into utterances at pauses; each one gets its offset in the recording and
the wall-clock time, so it lines up with the game's telemetry
(Builds/Playtest/Telemetry/<session>/events.jsonl). timeline.py does that join.

The recording's start time comes from --start, else from an OBS-style file name
("2026-12-03 18-40-12.mkv"), else from the file's modification time minus its length.

Run with the GigaAM venv (GigaAM-v4 RNNT, Russian and English, on the CPU):
    ~/.venvs/gigaam/bin/python Tools/Playtest/transcribe.py ~/Videos/"2026-12-03 18-40-12.mkv"
"""

import argparse
import datetime as dt
import json
import os
import re
import subprocess
import sys
import tempfile
import time

RATE = 16000
PAUSE = 1.0  # a silence this long always ends an utterance
SENTENCE_PAUSE = 0.35  # after . ! ? a shorter one does
LONGEST = 15.0  # seconds; longer stretches are cut at the next word


def peak_db(path, track):
    cmd = ["ffmpeg", "-hide_banner", "-i", path]
    if track is not None:
        cmd += ["-map", f"0:a:{track}"]
    cmd += ["-af", "volumedetect", "-f", "null", "-"]
    out = subprocess.run(cmd, capture_output=True, text=True).stderr
    m = re.search(r"max_volume: (-?[\d.]+) dB", out)
    return float(m.group(1)) if m else 0.0


def extract_audio(path, track, wav):
    # A quiet mic track (OBS records it at whatever level the mic gives) is raised to a -3 dB peak:
    # GigaAM's voice detection hears nothing in speech that peaks at -35 dB.
    gain = max(0.0, -3.0 - peak_db(path, track))
    cmd = ["ffmpeg", "-loglevel", "error", "-y", "-i", path]
    if track is not None:
        cmd += ["-map", f"0:a:{track}"]
    cmd += ["-ac", "1", "-ar", str(RATE), "-af", f"volume={gain:.1f}dB", "-c:a", "pcm_s16le", wav]
    subprocess.run(cmd, check=True)
    return os.path.getsize(wav) / (2 * RATE), gain


def recording_start(path, length, given):
    if given:
        clock_time = dt.datetime.strptime(given, "%H:%M:%S").time()
        return dt.datetime.combine(dt.date.today(), clock_time), "given"
    m = re.search(r"(\d{4})-(\d{2})-(\d{2})[ _](\d{2})-(\d{2})-(\d{2})", os.path.basename(path))
    if m:
        return dt.datetime(*map(int, m.groups())), "file name"
    end = dt.datetime.fromtimestamp(os.path.getmtime(path))
    return end - dt.timedelta(seconds=length), "file time minus length"


def clock(seconds):
    seconds = int(seconds)
    return f"{seconds // 3600:02d}:{seconds % 3600 // 60:02d}:{seconds % 60:02d}"


def utterances(segments):
    """Words regrouped into utterances: split at pauses, after sentence ends, and when long."""
    out, words = [], []

    def flush():
        if words:
            out.append((words[0].start, words[-1].end, " ".join(w.text for w in words)))
            words.clear()

    for segment in segments:
        for word in segment.words or []:
            if words:
                gap = word.start - words[-1].end
                ends_sentence = words[-1].text.rstrip().endswith((".", "!", "?", "…"))
                if gap > PAUSE or (ends_sentence and gap > SENTENCE_PAUSE) or word.start - words[0].start > LONGEST:
                    flush()
            words.append(word)
        if not segment.words and segment.text.strip():
            flush()
            out.append((segment.start, segment.end, segment.text.strip()))
    flush()
    return out


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("recording")
    p.add_argument("--model", default="v4_rnnt", help="GigaAM model, default v4_rnnt")
    p.add_argument("--track", type=int, default=None, help="audio track index if the mic is on its own track (the laptop's OBS profile: 2)")
    p.add_argument("--start", default=None, help="recording start, HH:MM:SS (today)")
    args = p.parse_args()

    import gigaam

    with tempfile.TemporaryDirectory() as tmp:
        wav = os.path.join(tmp, "audio.wav")
        length, gain = extract_audio(args.recording, args.track, wav)
        start, source = recording_start(args.recording, length, args.start)
        print(f"{clock(length)} of audio, +{gain:.0f} dB, recording started {start:%Y-%m-%d %H:%M:%S} ({source})", file=sys.stderr)

        model = gigaam.load_model(args.model)
        began = time.time()
        result = model.transcribe_longform(wav, word_timestamps=True)
        took = time.time() - began

    head = result["e2e"] if isinstance(result, dict) else result
    items = []
    base = os.path.splitext(args.recording)[0]
    with open(base + ".transcript.txt", "w", encoding="utf-8") as txt:
        for s, e, text in utterances(head.segments):
            wall = start + dt.timedelta(seconds=s)
            item = {"start": round(s, 2), "end": round(e, 2), "wall": wall.strftime("%H:%M:%S.%f")[:-3], "text": text}
            items.append(item)
            line = f"[{item['wall'][:8]} | {clock(s)}] {text}"
            txt.write(line + "\n")
            print(line)

    with open(base + ".transcript.json", "w", encoding="utf-8") as f:
        json.dump(
            {
                "recording": os.path.abspath(args.recording),
                "started": start.isoformat(timespec="seconds"),
                "start_source": source,
                "length_s": round(length, 1),
                "model": "GigaAM " + args.model,
                "segments": items,
            },
            f,
            ensure_ascii=False,
            indent=1,
        )
    print(f"{len(items)} utterances in {took:.0f} s ({took / max(1.0, length):.2f}x real time) -> {base}.transcript.txt", file=sys.stderr)


if __name__ == "__main__":
    main()
