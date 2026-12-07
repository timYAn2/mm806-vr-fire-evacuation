"""Turn a recorded demo (docs/demo/frames + timeline.csv + audio.wav) into an MP4 with ffmpeg.

    python tools/encode_demo.py docs/demo --out docs/demo/MM806_demo.mp4

Frames carry their capture timestamps, so the video keeps real-time pacing even when capture
dropped frames; output is 30 fps constant frame rate, H.264 + AAC.
"""
import argparse
import subprocess
from pathlib import Path

ap = argparse.ArgumentParser()
ap.add_argument("demo_dir", type=Path)
ap.add_argument("--out", type=Path, required=True)
a = ap.parse_args()
d = a.demo_dir
lines = (d / "timeline.csv").read_text().splitlines()
flip = "uv_starts_at_top=True" in lines[0]
rows = [l.split(",") for l in lines[1:] if l.strip()]
rows = [(int(i), float(t)) for i, t in rows]
concat = d / "frames.ffconcat"
with open(concat, "w") as f:
    f.write("ffconcat version 1.0\n")
    for k, (i, t) in enumerate(rows):
        nxt = rows[k + 1][1] if k + 1 < len(rows) else t + 1 / 30
        f.write(f"file 'frames/f_{i:05d}.jpg'\nduration {max(nxt - t, 0.001):.4f}\n")
    f.write(f"file 'frames/f_{rows[-1][0]:05d}.jpg'\n")
vf = ("vflip," if flip else "") + "fps=30,format=yuv420p"
cmd = ["ffmpeg", "-y", "-loglevel", "error", "-f", "concat", "-safe", "0", "-i", str(concat)]
if (d / "audio.wav").exists():
    cmd += ["-i", str(d / "audio.wav"), "-c:a", "aac", "-b:a", "160k", "-shortest"]
cmd += ["-vf", vf, "-c:v", "libx264", "-preset", "veryfast", "-crf", "22", "-movflags", "+faststart", str(a.out)]
subprocess.run(cmd, check=True)
print("wrote", a.out, f"({len(rows)} frames, {rows[-1][1]:.1f} s, flipped={flip})")
