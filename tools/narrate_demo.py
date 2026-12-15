"""Voice-over for the recorded demo (docs/demo), using the open Kokoro-82M TTS model (Apache-2.0).

Step 1, before recording (needs kokoro-onnx + the model files, see --model-dir):
    python tools/narrate_demo.py tts
  reads docs/demo/narration/lines.tsv, writes narration/wav/<id>.wav and narration/durations.csv.
  DemoWalkthrough reads durations.csv so each line has room to finish before the next one starts.

Step 2, after recording (MM806 > 8. Record Demo Video) and tools/encode_demo.py:
    python tools/narrate_demo.py mix
  places every clip at the time in narration/narration_times.csv, lowers the game audio under the voice
  and writes docs/demo/MM806_demo_narrated.mp4 (video stream copied from MM806_demo.mp4).
"""
import argparse
import csv
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parent.parent
DEMO = ROOT / "docs" / "demo"
NARR = DEMO / "narration"


def read_lines():
    with open(NARR / "lines.tsv", newline="", encoding="utf-8") as f:
        return [r for r in csv.DictReader(f, delimiter="\t")]


def tts(args):
    import soundfile as sf
    from kokoro_onnx import Kokoro

    model_dir = Path(args.model_dir)
    kokoro = Kokoro(str(model_dir / "kokoro-v1.0.onnx"), str(model_dir / "voices-v1.0.bin"))
    out = NARR / "wav"
    out.mkdir(parents=True, exist_ok=True)
    rows = []
    for r in read_lines():
        if args.only and r["id"] not in args.only:
            continue
        samples, rate = kokoro.create(r["spoken"], voice=args.voice, speed=args.speed, lang="en-us")
        sf.write(out / f"{r['id']}.wav", samples, rate)
        rows.append((r["id"], len(samples) / rate))
        print(f"{r['id']:10s} {len(samples) / rate:5.2f} s")
    if not args.only:
        with open(NARR / "durations.csv", "w") as f:
            f.write("id,seconds\n")
            for i, s in rows:
                f.write(f"{i},{s:.3f}\n")
        print(f"{len(rows)} lines, {sum(s for _, s in rows):.1f} s of speech -> {NARR / 'durations.csv'}")


def mix(args):
    times = {}
    with open(NARR / "narration_times.csv") as f:
        for r in csv.DictReader(f):
            times[r["id"]] = float(r["t_seconds"])
    video = DEMO / "MM806_demo.mp4"
    if not video.exists():
        sys.exit("encode the video first: python tools/encode_demo.py docs/demo --out docs/demo/MM806_demo.mp4")
    cmd = ["ffmpeg", "-y", "-loglevel", "error", "-i", str(video), "-i", str(DEMO / "audio.wav")]
    filters = [f"[1:a]volume={args.game_volume}[g]"]
    labels = ["[g]"]
    n = 0
    for i, t in times.items():
        clip = NARR / "wav" / f"{i}.wav"
        if not clip.exists():
            print("missing clip:", clip)
            continue
        cmd += ["-i", str(clip)]
        idx = 2 + n
        ms = int(round(t * 1000))
        filters.append(f"[{idx}:a]aresample=48000,volume={args.voice_volume},adelay={ms}|{ms}[v{n}]")
        labels.append(f"[v{n}]")
        n += 1
    filters.append("".join(labels) + f"amix=inputs={len(labels)}:normalize=0:duration=first,alimiter=limit=0.95[a]")
    out = DEMO / "MM806_demo_narrated.mp4"
    cmd += ["-filter_complex", ";".join(filters), "-map", "0:v", "-map", "[a]",
            "-c:v", "copy", "-c:a", "aac", "-b:a", "192k", "-shortest", str(out)]
    subprocess.run(cmd, check=True)
    print(f"{n} narration clips mixed -> {out}")


def main():
    p = argparse.ArgumentParser()
    sub = p.add_subparsers(dest="cmd", required=True)
    t = sub.add_parser("tts")
    t.add_argument("--model-dir", default=str(ROOT / "_downloads" / "tts"))
    t.add_argument("--voice", default="af_heart")
    t.add_argument("--speed", type=float, default=1.0)
    t.add_argument("--only", nargs="*", help="regenerate just these ids (durations.csv untouched)")
    m = sub.add_parser("mix")
    m.add_argument("--game-volume", type=float, default=0.35)
    m.add_argument("--voice-volume", type=float, default=1.6)
    a = p.parse_args()
    tts(a) if a.cmd == "tts" else mix(a)


if __name__ == "__main__":
    main()
