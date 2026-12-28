#!/usr/bin/env python3
"""Builds src/DashX360.App/Assets from a clone of ZivvoZ/dashx360. Needs numpy, Pillow, fonttools and ffmpeg.

usage: tools/prepare_assets.py <path to the dashx360 clone>

Blade layers are full 1920x1080 images that are mostly empty: they are cropped here and their position goes to
blades.json, together with the outline of the moving blade for each transition (used to clip the old page).
"""
import json, pathlib, shutil, subprocess, sys
import numpy as np
from fontTools.ttLib import TTFont
from fontTools.varLib.instancer import instantiateVariableFont
from PIL import Image

source = pathlib.Path(sys.argv[1]) / "Assets"
target = pathlib.Path(__file__).resolve().parent.parent / "src/DashX360.App/Assets"
states = ["marketplace", "xbox live", "games", "media", "system"]
slug = lambda s: s.replace(" ", "-")
W, H = 1920, 1080

shutil.rmtree(target / "Blades", ignore_errors=True)
for folder in ("Blades", "Icons", "Sounds"):
    (target / folder).mkdir(parents=True, exist_ok=True)


def crop(path, name):
    image = Image.open(path).convert("RGBA")
    assert image.size == (W, H), path
    left, top, right, bottom = image.getchannel("A").getbbox()
    box = (max(0, left - 1), max(0, top - 1), min(W, right + 1), min(H, bottom + 1))
    image.crop(box).save(target / "Blades" / name)
    return {"file": name, "x": box[0], "y": box[1], "w": box[2] - box[0], "h": box[3] - box[1], "left": left}


def outline(path, forward):
    """x of the silver blade's middle every 4 rows; same rule as the original GetBoundaryGeometry."""
    pixels = np.asarray(Image.open(path).convert("RGBA")).astype(int)
    previous, points = (0 if forward else W), []
    for y in range(0, H + 1, 4):
        row = pixels[min(y, H - 1)]
        low, high = row[:, :3].min(1), row[:, :3].max(1)
        silver = np.flatnonzero((row[:, 3] > 240) & (low > 110) & (high - low < 12))
        solid = np.flatnonzero(row[:, 3] >= 96)
        if silver.size:
            previous = (silver[0] + silver[-1]) / 2
        elif solid.size:
            previous = solid[-1] if forward else solid[0]
        points.append(float(previous))
    return points


def layer_path(state, layer):
    folder = source / "Blades/Separated" / f"{state} focused"
    if layer.endswith("runner"):
        return folder / f"{state} focused {layer}.png"
    return folder / ("marketplace.png" if (state, layer) == ("media", "marketplace") else f"{layer} blade.png")


data = {"states": {}, "outlines": {}}
for state in states:
    layers = {layer: crop(layer_path(state, layer), f"{slug(state)}--{slug(layer)}.png")
              for layer in [*states, "left runner", "right runner"]}
    name = {"xbox live": "XboxLive"}.get(state, state.capitalize())
    for part in ("Top", "Bottom"):
        layers[part.lower()] = crop(source / f"Blades/FocusedOverlays/{name}Focused{part}.png", f"{slug(state)}--{part.lower()}.png")
    data["states"][state] = layers
for i, start in enumerate(states):
    for j, end in enumerate(states):
        if i != j:
            data["outlines"][f"{start}>{end}"] = outline(layer_path(end, end if j > i else start), j > i)
(target / "Blades/blades.json").write_text(json.dumps(data))

fit, provided = source / "Blades/ProvidedIconsFit", source / "Blades/ProvidedIcons"
icons = {
    "games": fit / "games/Games Library.png", "achievements": fit / "games/Achievements.png",
    "played": fit / "games/Played Games.png", "store": fit / "marketplace/game store.png",
    "arrivals": fit / "marketplace/new arrivals.png", "downloads": fit / "marketplace/active downloads.png",
    "account": fit / "marketplace/account management.png", "friends": fit / "xbox live/Friends.png",
    "music": fit / "media/music.png", "pictures": fit / "media/pictures.png", "videos": fit / "media/videos.png",
    "apps": fit / "media/media center.png", "settings": fit / "system/console settings.png",
    "sound": fit / "system/initial setup.png", "refresh": fit / "system/memory.png", "power": fit / "system/network settings.png",
    "live": provided / "livelogo.png", "a": provided / "A-Button.png", "x": provided / "X-Button.png",
    "gscore": provided / "profile/GScore.png", "gamerpic": source / "Profile/profilepicture.jpg",
    "logo": source / "Misc/xbox-360-1.png",
}
for name, path in icons.items():
    image = Image.open(path).convert("RGBA")
    image.thumbnail((1000, 600) if name == "logo" else (256, 256))
    image.save(target / "Icons" / f"{name}.png")

sounds = {
    "open": "blade-open", "select": "blades-select", "menu": "blades-menu-open", "back": "blades-back", "hover": "blades-hover",
    "blade0": "blades-switch-marketplace-to-live", "blade1": "blades-switch-live-to-games",
    "blade2": "blades-switch-games-to-media", "blade3": "blades-switch-media-to-system",
}
for name, file in sounds.items():
    shutil.copy(source / f"Audio/Sounds/{file}.wav", target / "Sounds" / f"{name}.wav")

# Metro dashboard: tile art, white icons, themes and its own sounds.
metro = target / "Metro"
shutil.rmtree(metro, ignore_errors=True)
metro.mkdir()
tiles = {
    "halo": "halo4home.jpg", "dexter": "dexterhome.jpg", "maroon5": "maroon5home.jpg", "kinect": "dancecentralhome.jpg",
    "sports": "espn.jpg", "youtube": "youtubehome.jpg", "darkknight": "thedarkkightvideo.jpg",
    "cloudy": "cloudywithachanceofmeatballsvideo.jpg", "kungfu": "kungfupanda2video.jpg", "hbovideo": "hbogovideo.jpg",
    "forza": "forzahorizongames.jpg", "minecraft": "minecraftgames.jpg", "blackops": "blackops2games.jpg",
    "overexposed": "overexposedmusic.jpg", "evanescence": "evanescencerecent.png", "panchiko": "panchikomusic.jpg",
    "hbo": "hbogoapps.jpg", "netflix": "netflixapps.png", "youtubeapps": "youtubeapps.jpg",
}
for name, file in tiles.items():
    image = Image.open(source / "Tiles" / file).convert("RGB")
    image.thumbnail((1100, 1100))
    image.save(metro / f"{name}.jpg", quality=88)
white = {
    "tray": "Misc/disc-tray.png", "pin": "Misc/pin.png", "myapps": "Misc/myapps.png", "music": "Misc/music.png",
    "mygames": "Tiles/Marketplace/mygames.png", "videoapps": "Tiles/Marketplace/my_video_apps_custom.png",
    "videomarket": "Tiles/Marketplace/video_marketplace.png", "gamemarket": "Tiles/Marketplace/game_marketplace.png",
    "musicmarket": "Tiles/Marketplace/music_marketplace.png", "appmarket": "Tiles/Marketplace/apps_marketplace.png",
    "friends": "Tiles/Social/friends.png", "signin": "Tiles/Social/sign_in_or_out.png", "fun": "Tiles/Social/join_the_fun_text.png",
    "avatars": "Tiles/Social/transparent_avatars.png",
    **{name: f"Misc/SettingsIcons/{name}.png" for name in ("system", "preferences", "account", "kinect", "privacy", "family", "turnoff")},
}
for name, file in white.items():
    image = Image.open(source / file).convert("RGBA")
    image = image.crop(image.getchannel("A").point(lambda a: 255 if a > 8 else 0).getbbox())
    image.thumbnail((640, 640) if name in ("fun", "avatars") else (256, 256))
    image.save(metro / f"{name}.png")
Image.open(source / "References/penguin_bing_background.png").convert("RGB").resize((1920, 1080), Image.LANCZOS).save(metro / "bing.jpg", quality=88)
for folder in sorted((source / "Custom Files/Themes").iterdir()):
    if folder.is_dir():
        for page in ("home", "games", "apps", "settings"):
            image = Image.open(folder / f"{page}.png").convert("RGB")
            image.thumbnail((1920, 1080))
            image.save(metro / f"theme-{folder.name.lower().replace('_', '-')}-{page}.jpg", quality=88)
metro_sounds = {"tab": "09. Page Right.mp3", "select": "10. Select A.mp3", "menu": "select-into-menu.wav", "back": "14. Back.mp3", "hover": "tile-hover.wav"}
for name, file in metro_sounds.items():
    subprocess.run(["ffmpeg", "-v", "error", "-y", "-i", source / "Audio/Sounds" / file, "-ar", "48000", "-c:a", "pcm_s16le",
                    "-map_metadata", "-1", target / "Sounds" / f"metro-{name}.wav"], check=True)

# Avalonia uses one weight of a variable font, so the light one gets its own file.
light = instantiateVariableFont(TTFont(target / "Fonts/OpenSans.ttf"), {"wght": 300, "wdth": 100}, updateFontNames=True)
light["name"].removeNames(nameID=16)
light["name"].removeNames(nameID=17)
(target / "LightFont").mkdir(exist_ok=True)
light.save(target / "LightFont/OpenSans-Light.ttf")
