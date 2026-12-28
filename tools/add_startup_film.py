#!/usr/bin/env python3
"""Adds a start-up film to the dashboard, or replaces one. Needs ffmpeg.

usage: tools/add_startup_film.py <id> <title> <video> [--start S] [--end S]
example: tools/add_startup_film.py xbox-360-2005 "Xbox 360 (2005)" startup.mp4 --end 10.7

The picture is stored as JPEG frames (at most 1080p, 30 or 60 a second) and the sound as WAV, so the app needs no
video player. Films are listed in the order they were first added.
"""
import argparse, json, pathlib, re, subprocess

parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
parser.add_argument("id"); parser.add_argument("title"); parser.add_argument("video")
parser.add_argument("--start", type=float, default=0); parser.add_argument("--end", type=float)
args = parser.parse_args()
if not re.fullmatch(r"[a-z0-9-]+", args.id):
    parser.error("the id may only contain a-z, 0-9 and -")

folder = pathlib.Path(__file__).resolve().parent.parent / "src/DashX360.App/Assets/Startup"
folder.mkdir(parents=True, exist_ok=True)
rate = subprocess.run(["ffprobe", "-v", "error", "-select_streams", "v:0", "-show_entries", "stream=r_frame_rate", "-of", "csv=p=0", args.video],
                      check=True, capture_output=True, text=True).stdout.strip().strip(",")
top, bottom = rate.split("/")
fps = 60 if int(top) / int(bottom) > 45 else 30
cut = ["-ss", str(args.start)] + (["-t", str(args.end - args.start)] if args.end else [])
base = ["ffmpeg", "-v", "error", "-y", "-i", args.video, *cut]  # -ss after -i cuts exactly
subprocess.run([*base, "-an", "-r", str(fps), "-vf", "scale='min(1920,iw)':-2", "-q:v", "4", "-f", "mjpeg", folder / f"{args.id}.mjpg"], check=True)
subprocess.run([*base, "-vn", "-ac", "2", "-ar", "48000", "-c:a", "pcm_s16le", folder / f"{args.id}.wav"], check=True)

# Same loudness for every film: louder ones are turned down to -22 LUFS when played.
report = subprocess.run(["ffmpeg", "-hide_banner", "-i", folder / f"{args.id}.wav", "-af", "ebur128", "-f", "null", "-"], capture_output=True, text=True).stderr
loudness = float(re.findall(r"I:\s+(-?[\d.]+) LUFS", report)[-1])
gain = round(min(1, 10 ** ((-22 - loudness) / 20)), 2)

index = folder / "films.json"
films = json.loads(index.read_text()) if index.exists() else []
film = {"id": args.id, "title": args.title, "fps": fps, "gain": gain}
position = next((i for i, f in enumerate(films) if f["id"] == args.id), None)
if position is None: films.append(film)
else: films[position] = film
index.write_text(json.dumps(films, indent=2, ensure_ascii=False) + "\n")
