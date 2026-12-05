<p align="center">
  <img src="docs/demo.gif" width="820"
       alt="A clownfish drawn in text characters swims up to a crab on the sand in front of its anemone; the crab raises its claws">
</p>

# ASCII Reef

[![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)](LICENSE)
![macOS 13+](https://img.shields.io/badge/macOS-13%2B-blue)

A macOS screen saver with two scenes, both drawn in text characters. On the
reef a clownfish lives in a sea anemone and a crab keeps to the sand around it.
In the aquarium the crab has a small sea-water tank to itself: sea grass, a
giant clam, a stone to climb on, air bubbling up. A slow underwater ambient
loop plays along.

```sh
brew install --cask a0s/ascii-reef/ascii-reef
```

Then turn it on. See [Turn it on](#turn-it-on) for the steps with pictures.

There is no video inside. The fish, the crab and the anemone are simulated on
every frame, drawn into a grid of character cells and put on screen with Metal,
so the fish never swims the same way twice. Sometimes it comes right up to the
glass, looks at you for a few seconds and goes back. The crab sits and picks at
the sand, runs sideways to another spot, and puts its claws up when the fish
comes too close. With several displays, each one gets its own fish and crab.

It was built with Claude Code. How that went:
[the post on r/ClaudeCode](https://www.reddit.com/r/ClaudeCode/comments/1yc1qs6/built_a_macos_screen_saver_in_ascii_with_claude/).

<p align="center">
  <img src="docs/screenshot.png" width="820" alt="The fish close to the screen, side on, over the crab, which has its claws up">
</p>

<p align="center">
  <img src="docs/crab.gif" width="820"
       alt="The crab close up: it picks at the sand, rears up with its claws raised and snapping, and settles again">
</p>

## Install

**Homebrew**

```sh
brew install --cask a0s/ascii-reef/ascii-reef
```

**Disk image.** Download `AsciiReef.dmg` from the
[latest release](https://github.com/a0s/ascii-reef/releases/latest) and open it.
Double-click **AsciiReef** in the window that appears: macOS installs it and
opens the Screen Saver settings with it selected. You can also drag it onto the
**Screen Savers** folder next to it, which installs it for every user on the Mac
and asks for your password.

The saver and the disk image are signed with a Developer ID and notarized by
Apple, so macOS opens them without warnings.

**From source.** You need the Xcode Command Line Tools
(`xcode-select --install`). Full Xcode is not required.

```sh
git clone https://github.com/a0s/ascii-reef.git
cd ascii-reef
make install
```

`make run` opens the saver in a window if you want a look before installing;
`make reef`, `make aquarium` and `make aquarium2` open one scene by name.

It needs macOS 13 or later and runs on Apple silicon and Intel.

To remove it: `brew uninstall --cask ascii-reef`, or delete
`~/Library/Screen Savers/AsciiReef.saver`.

## Turn it on

On macOS 14 and later the screen saver lives inside the wallpaper settings.

1. Open **System Settings → Wallpaper** and click **Screen Saver…** under the
   wallpaper preview.

   <img src="docs/settings-wallpaper.png" width="400"
        alt="Wallpaper settings with the Screen Saver button under the preview">

2. Next to **Use Screen Saver** choose **Custom**.
3. Scroll the list all the way down to **Other**. **ASCII Reef** is usually the
   last one there. Click it, then **Done**.

   <img src="docs/settings-screensaver.png" width="480"
        alt="Screen saver settings: Custom selected and ASCII Reef picked in the Other row">

On macOS 13 it is **System Settings → Screen Saver**, then **Other** at the
bottom of the list.

To see it right away without waiting: `open -a ScreenSaverEngine`.

## Options

The **Options…** button in System Settings has these controls:

- **Play ambient music.** On by default. The small preview in System Settings
  stays silent either way.
- **Volume.**
- **Show the status line.** That is the `tail 1.3 Hz  speed 0.46  chars 3995`
  readout in the top left corner.
- **Scene.** **Reef**, **Aquarium**, **Aquarium v2** (the same tank in
  characters alone on dark water, as the reef is drawn), or **Random**: one of
  the three, picked each time the screen saver starts and for each display on
  its own. The default is Random.
- **Reef: Fish** and **Crab.** Who lives on the reef. Both are on by default;
  turn either off and the other has the anemone to itself.
- **Reef: Fish's lowest level.** How far down the fish swims. At 0.0 it goes
  all the way down, in among the arms of the anemone and low over the sand. At
  1.0 it stays near the top of its range, about as in 1.0.3. The default is 0.0.
- **Aquarium: Crab** and **Fish.** Who lives in the tank. The crab is on by
  default, the fish is off: turn it on and a small clownfish shares the tank.
- **Reef** and **Aquarium: Crab's legs.** How the crab's legs are drawn in that
  scene: **Strokes**, as lines that run along them, or **Outlined**, with an
  outline and a filling like its claws. The default is Strokes.

## How it works

Everything is drawn into a small depth-buffered rasterizer whose pixels are text
cells. A 14-inch MacBook gets a grid of about 190 by 62 characters.

Characters are chosen the way you would choose them by hand. A filled surface
takes a glyph from a ramp that goes from light to heavy: `-=+#@&%8BQ$` on the
fish, `.:;io08` on the anemone. Anything thin, such as a fin ray or the outline
of an arm, takes the stroke that runs in its direction: `|`, `/`, `\` or `-`.

| File | What is in it |
| --- | --- |
| `Sources/AsciiReef/CellBuffer.swift` | The rasterizer: triangles, strokes, and the pass that finds the rim of each shape. |
| `Sources/AsciiReef/Seabed.swift` | The floor: low dunes and the rise the anemone sits on, as a height map that everything stands on. A claw leaves a hollow in it that slowly fills in again. |
| `Sources/AsciiReef/Fish.swift` | The clownfish: where it wants to go, how the tail beat pushes it, the bending body, the face, and fins made of single rays. |
| `Sources/AsciiReef/Crab.swift` | The crab, a Sally Lightfoot that keeps to the background: it runs sideways in short bursts behind and beside the anemone on eight legs that each find their own footing, stops dead, picks at the sand with its claws, wipes an eye, climbs in among the arms, and puts its claws up and darts away when the fish comes close. Its eyes look about on their own, on stalks that bend. |
| `Sources/AsciiReef/Anemone.swift` | The anemone: a low body and the arms that grow from it. Each arm is a chain of points that sways in the surge, springs back and moves out of the way of the fish and the crab. |
| `Sources/AsciiReef/Scene.swift` | Light shafts, the sand with its lit crests and ripple marks, the silt the crab stirs up, drifting specks, bubbles and sea fans, plus the step that turns shaded cells into characters. |
| `Sources/AsciiReef/Renderer.swift` | One full-screen Metal pass that looks each pixel up in a glyph atlas and adds a soft glow. |
| `Sources/AsciiReef/AsciiReefView.swift` | The `ScreenSaverView`. |

A frame costs about 2 ms of CPU on an M-series Mac. The saver runs at 30 frames
per second.

## The music

`Resources/ambient.m4a` is not a recording. `Tools/music/main.swift` generates
it: slow pads in D minor over a low drone, filtered noise for the water, a few
glassy notes, bubbles, and a distant call now and then, all in a large reverb.
The loop is 192 seconds long and periodic, so it repeats without a seam.

`make music` renders it again. Change the seed or the chords in the source to
get a different piece.

## Make targets

| Target | Result |
| --- | --- |
| `make` | `build/AsciiReef.saver`, universal (arm64 and x86_64) |
| `make install` | builds it, copies it to `~/Library/Screen Savers` and restarts the processes that host it |
| `make run` | opens the saver in a window, with sound |
| `make crab` | opens the crab alone, close up: `1` switches how its legs are drawn, `2` its restless fits |
| `make check` | loads the bundle and draws 30 frames without showing anything |
| `make frame` | renders one frame to `build/frame.png` |
| `make promo` | renders 16:9 and 9:16 preview clips with sound into `promo/` (needs ffmpeg) |
| `make music` | regenerates the ambient loop |
| `make thumbnail` | regenerates the thumbnail shown in System Settings |
| `make zip` | `build/AsciiReef.saver.zip` |
| `make notarize SIGN_ID=…` | signs with a Developer ID, notarizes and staples |
| `make dmg` | `build/AsciiReef.dmg`, signed and notarized as well when `SIGN_ID` is set |

`build/reef-render --text` prints a frame as plain text.

## From the command line

`Tools/reefctl` does what System Settings does, without the clicking:

| Command | Result |
| --- | --- |
| `reefctl status` | what is chosen, the idle time, the options, the host processes |
| `reefctl use [path.saver]` | makes ASCII Reef the screen saver on every display |
| `reefctl idle 60` | starts the saver after 60 idle seconds (`0`: never) |
| `reefctl get` | the options, as the saver reads them |
| `reefctl set music=off volume=0.4 hud=on lowest=0.5 outline=off` | changes them; a running saver picks them up on the next frame |
| `reefctl start` / `reefctl stop` | starts the saver now / dismisses it with a press of shift (the lock screen comes up if a password is required) |
| `reefctl hosts` | the `legacyScreenSaver` processes, how long they have run, their CPU, what they loaded |
| `reefctl reset` | ends the hosts and restarts WallpaperAgent: the next run loads the bundle fresh |
| `reefctl options` | the Options sheet in a window of its own |
| `reefctl log [minutes]` | what the saver logged (it notes each start, stop and dismissal) |

After a new copy is installed, the hosts and WallpaperAgent keep the old code
until they are restarted. `make install` and the Homebrew cask restart them.

## Credits

The look follows the ASCII aquarium clips posted by @ascii.lab. The code and the
music here are written from scratch.

## License

[MIT](LICENSE)
