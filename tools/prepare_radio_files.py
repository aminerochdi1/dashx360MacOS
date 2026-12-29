#!/usr/bin/env python3
"""Makes the optional pictures of GTA V Radio from your own files. Needs ffmpeg and Pillow.

usage: tools/prepare_radio_files.py <output folder> [--logo logo.png] [--stations sheet.png] [--video background.mp4]

--logo      the picture on the tile and the page
--stations  a sheet of 128x128 station logos, white on black, in the order below
--video     a background that loops; 60 frames a second give the smoothest slow motion

Put the result in ~/Library/Application Support/DashX360/GTA V Radio, or in Local/GTA V Radio next to build-mac.sh, which
copies it there. Local/ is not part of the repository: the game's artwork belongs to Rockstar Games.
"""
import argparse, pathlib, subprocess

SHEET = """rebel-radio east-los-fm channel-x los-santos-rock-radio ifruit-radio los-santos-underground-radio
non-stop-pop-fm soulwax-fm blaine-county-radio radio-mirror-park blonded-los-santos the-lab
west-coast-classics vinewood-boulevard-radio radio-los-santos the-blue-ark space-103-2 west-coast-talk-radio
worldwide-fm flylo-fm the-lowdown off""".split()

parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
parser.add_argument("output", type=pathlib.Path)
parser.add_argument("--logo"); parser.add_argument("--stations"); parser.add_argument("--video")
args = parser.parse_args()
args.output.mkdir(parents=True, exist_ok=True)

if args.logo:
    from PIL import Image
    logo = Image.open(args.logo).convert("RGBA")
    logo.crop(logo.getbbox()).save(args.output / "logo.png")

if args.stations:
    from PIL import Image
    sheet = Image.open(args.stations).convert("L")
    (args.output / "stations").mkdir(exist_ok=True)
    for index, name in enumerate(SHEET):
        x, y = index % 6 * 128, index // 6 * 128
        light = sheet.crop((x, y, x + 128, y + 128))
        icon = Image.new("RGBA", light.size, "white")
        icon.putalpha(light)  # black becomes transparent
        icon.save(args.output / "stations" / f"{name}.png")

if args.video:
    length = float(subprocess.run(["ffprobe", "-v", "error", "-show_entries", "format=duration", "-of", "csv=p=0", args.video],
                                  check=True, capture_output=True, text=True).stdout)
    # The last second is faded into the first one, so the loop has no jump.
    loop = (f"[0:v]fps=60,scale=1600:900,split[a][b];[a]trim=1:{length - 1:.3f},setpts=PTS-STARTPTS[body];"
            f"[b]split[c][d];[c]trim={length - 1:.3f}:{length:.3f},setpts=PTS-STARTPTS[end];[d]trim=0:1,setpts=PTS-STARTPTS[start];"
            "[end][start]xfade=duration=0.95:offset=0[seam];[body][seam]concat=n=2:v=1,split[sharp][soft];"
            "[soft]scale=480:270,gblur=sigma=9[blur]")
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", args.video, "-filter_complex", loop,
                    "-map", "[sharp]", "-q:v", "5", "-f", "mjpeg", args.output / "background.mjpg",
                    "-map", "[blur]", "-q:v", "4", "-f", "mjpeg", args.output / "background-blur.mjpg"], check=True)

for file in sorted(args.output.rglob("*.*")):
    print(f"{file.relative_to(args.output)}  {file.stat().st_size / 1e6:.2f} MB")
