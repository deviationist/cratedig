# dmgbuild settings for the Mac app's .dmg, used by bin/dmg-macos, which passes the paths with -D: app (the .app),
# background (its picture, from macos/Tools/DmgBackground.swift; a @2x beside it is found on its own), icon (the
# volume's icon) and layout (macos/dmg/layout.json, which the picture is drawn from too).
#
# dmgbuild runs this file with `defines` set.

import json
import os.path

app = defines["app"]  # noqa: F821
name = os.path.basename(app)

with open(defines["layout"]) as f:  # noqa: F821
    layout = json.load(f)

# LZMA: the smallest download; the app needs macOS 14 anyway, and LZMA images open from 10.15 on
format = "ULMO"

files = [app]
symlinks = {"Applications": "/Applications"}
# no hide_extensions: it hides ".app" by writing Finder information onto the bundle itself, which is outside its
# signature, and a strict check of the app then fails ("Finder information, or similar detritus not allowed"). Finder
# hides an app's extension anyway

icon = defines["icon"]  # noqa: F821
background = defines["background"]  # noqa: F821

window_rect = ((200, 140), (layout["window"]["width"], layout["window"]["height"]))
default_view = "icon-view"
show_status_bar = False
show_tab_view = False
show_toolbar = False
show_pathbar = False
show_sidebar = False

icon_size = layout["icon_size"]
text_size = layout["text_size"]
# the volume's hidden files, its picture and icon, go past the window's right edge: Finder shows them where it is set to
# show hidden files, and they would sit over the picture's text there
hidden_x = layout["window"]["width"] + 200
icon_locations = {
    name: (layout["app"]["x"], layout["app"]["y"]),
    "Applications": (layout["applications"]["x"], layout["applications"]["y"]),
    ".background.tiff": (hidden_x, layout["app"]["y"]),
    ".VolumeIcon.icns": (hidden_x, layout["applications"]["y"] + 150),
}
