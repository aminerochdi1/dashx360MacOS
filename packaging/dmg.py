# Settings for dmgbuild: the window that opens with the disk image.
files = [defines["app"]]
symlinks = {"Applications": "/Applications"}
hide_extensions = ["DashX360.app"]
format = "UDZO"
icon = "packaging/AppIcon.icns"
background = "packaging/dmg-background.png"  # the @2x version is found by itself
window_rect = ((200, 160), (660, 448))
icon_size = 128
text_size = 13
icon_locations = {"DashX360.app": (165, 190), "Applications": (495, 190)}
# Only visible when Finder shows hidden files. Then they are far below the window.
for number, name in enumerate([".background.tiff", ".VolumeIcon.icns", ".DS_Store", ".fseventsd", ".Trashes"]):
    icon_locations[name] = (165 + number * 165, 1300)
