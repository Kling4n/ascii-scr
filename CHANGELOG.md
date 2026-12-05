# Changelog

## Unreleased

- New option, "Character size", for both scenes: from characters 2 by 4
  pixels up to 200% of the default. Smaller characters draw the scene on a
  finer grid, with more columns and rows: at 50% a 14-inch MacBook gets about
  380 by 120 characters instead of 190 by 62. Larger ones draw it coarser.
  The slider stops at each whole number of pixels a character can be wide.
  The glow and the shafts of light are measured in characters, so they are
  scaled to match and look the same at every size. At 100% the picture is
  unchanged, and the status line keeps its size whatever the characters'.
  Thanks to Pavel Pravosud (@rwz), who wrote it.
- `reefctl set charsize=0.05..2`, and `reef-render --char-size`.
- The fish and the crab no longer begin at the same place every time: the
  crab is set down at one of the places it goes to, each fish anywhere in its
  water, facing any way. `reef-render` keeps the fixed start, for pictures
  that can be made again; `--scatter` gives it what the saver does.
- "Fish's lowest" is an option of the aquarium too: its fish keeps to the
  top of the tank the same way. `reefctl set tanklowest=0..1`.
- The status line ends with the frames drawn a second: 30 as long as the
  picture keeps up.

## 1.2.0

- "Options…" opens a window with a scene running in it and the options beside
  it, in place of the small sheet. What is changed shows in the scene at once
  and is saved as it is changed; the window can be resized and zoomed, and the
  music plays in it so the volume can be set by ear.
- New options, for each scene on its own: how many fish (one to five), the
  size of the fish and of the crab, and how far the fish of a school are from
  one size. `reefctl set` takes them as `fishcount=`, `fishsize=`,
  `fishspread=` and `crabsize=`, with `tank` in front for the aquarium.

- A second scene, the aquarium: a small sea-water tank seen through its front
  glass, drawn the way the reef is: characters on dark water and nothing
  behind them, with the crab large in it. Sand banked up to the
  back, smooth stones, sea grass that sways and gives way when the crab walks
  through it, a column of air bubbles that break the surface. The lamp's light
  comes down through the water in slanted lanes of dashes, and its net on the
  sand is made of grains. Outside the glass it is dark.
- The crab goes between the places it likes: the sand by the front glass, a
  flat stone it climbs onto, a corner at the back. With nobody else in the
  tank it still puts its claws up and snaps them now and then.
- A giant clam sits open with its mantle showing. It shuts when the crab or
  the fish comes close, lets out a few bubbles and opens again slowly.
- The fish can share the tank, at about half its size on the reef. It swims
  the length of it, rests by the grass, looks at the crab and at you.
- New options: "Scene" chooses Reef, Aquarium or Random (the
  default: one of the two each time the screen saver starts, for each
  display on its own).
  Who lives where is set per scene: "Fish" and "Crab" for the reef as before,
  "Crab" and "Fish" for the aquarium (the fish is off there by default).
- The eye sways a little in front of the tank, and what is behind the glass
  slides the way things do behind a window.
- `make reef` and `make aquarium` open a scene by name in a window;
  `reef-render` has `--scene`, `reef-host` has `--scene`, and `reefctl set`
  takes `scene=`, `tankfish=` and `tankcrab=`.

## 1.1.0

- A crab lives on the reef now, a Sally Lightfoot. It keeps to the
  background: it sits for a minute or so behind or beside the anemone and
  picks at the sand with its claws, then runs sideways to another spot in
  short bursts. Sometimes it comes out in front or climbs in among the arms
  of the anemone. When the fish swims up to look at it, it rears, puts its
  claws up and snaps them, and may dart away; the fish backs off.
- It moves like a crab under water. The legs on the side it is going to reach
  out and pull, those behind push; they do not keep to a fixed order, and no
  two steps are alike. At a run it shoves off the sand and glides. Its eyes
  look about on their own, on stalks that bend; it wipes an eye with a claw,
  tries a claw, stands up tall to look around, stretches a leg. It gets
  restless in fits: for a few seconds it shifts its weight and lifts a foot
  or two, then it is still again.
- The sea floor is no longer flat: low dunes, and a rise the anemone sits on.
  A claw digging into the sand leaves a hollow that slowly fills in, and
  raises a small cloud of silt; so do its feet at a run.
- New options: "Fish" and "Crab" choose who lives on the reef; "Legs"
  chooses how the crab's legs are drawn, with an outline and a filling or as
  strokes that run along them.
- `make crab` opens the crab alone, close up. `reef-render` has
  `--crab-only`, `--no-fish`, `--no-crab`, `--strokes`, `--still`, and
  `--cues` to list when a claw snapped, a foot came down or the sand was dug,
  for putting sound to a recording.

## 1.0.6

- "Options…" works every time. On macOS 26 it worked only the first time
  the Screen Saver sheet of System Settings was opened: after closing that
  sheet and opening it again, the button did nothing until System Settings
  was restarted. The options sheet was made, but System Settings never put
  it on screen, and while it was pending the button stayed dead. The saver
  now notices that its sheet has not been shown, takes it back and shows the
  same options in a panel over the Screen Saver sheet.

## 1.0.5

- A saver that has been dismissed no longer goes on drawing out of sight.
  macOS can keep the host process after the screen saver ends, and sometimes
  nothing ever stops it: one was seen at 17% CPU twenty hours later. A minute
  after the user is back, the saver stops drawing and the host quits. Behind
  the lock screen and in System Settings it keeps going.
- The saver logs its starts, stops and dismissals (subsystem
  `com.a0s.AsciiReef`).
- `Tools/reefctl` picks the saver, sets its options, starts it and cleans up
  after it from a terminal.
- `make install` restarts WallpaperAgent as well, so the new copy is the one
  that runs.

## 1.0.4

- The fish swims up and down now. On a landscape display it used to keep to
  one height: every place it picked to swim to started about as high as the
  view has room for, so nearly all of them were cut down to that same top
  level. That level is now the top of a range, and the fish goes down among
  the arms of the anemone and over the sand and comes back up.
- New option, "Fish's lowest level": how far down the fish goes, from 0.0
  (all the way down, its belly all but on the sand) to 1.0 (it stays near
  the top, about as before). The default is 0.0: the fish uses every height.
- The arms of the anemone no longer spring back like wire once the fish has
  pushed through them. They stay bent aside for a moment and then ease back
  over a few seconds, the way soft arms do in water, without swinging past.
- No crash when the window of `make run` is resized to a width that is not a
  multiple of four pixels: each row of the frame now starts where Metal
  wants it to.
- The sea fans lean after the fish when it passes low over them, the way
  the arms of the anemone already did.

## 1.0.3

- Turning off "Play ambient music" works now. The setting was ignored, so the
  music always played: the sandboxed process that runs screen savers on
  macOS 26 never got back what the Options sheet had saved, and the saver
  fell back to the default. The same went for the volume and the status
  line. The options are now kept in a file of the saver's own, which both
  the Options sheet and the screen saver can read.

## 1.0.2

- No more blank displays. macOS 26 can hand the saver a window that belongs
  to no screen (seen with a DisplayLink monitor placed above the main one),
  and nothing a Metal layer draws in such a window ever shows. The frame is
  now drawn off screen and given to an ordinary layer, which does.
- The music plays again when the screen saver comes up on its own. Since
  macOS 26 that happens without ScreenSaverEngine running, which 1.0.1 was
  waiting for; the System Settings preview still stays silent.

## 1.0.1

- The music no longer plays from the preview in System Settings. It starts
  only when the screen saver itself is running.
- README: how to turn the screen saver on in macOS 14 and later, with pictures.

## 1.0.0

First release.

- A clownfish and a sea anemone, simulated every frame and drawn in text
  characters with Metal.
- The fish cruises around the anemone, rests among the arms, and now and then
  swims up to the screen to look out.
- Layouts for landscape and portrait displays; each display has its own fish.
- A generated ambient loop, 192 seconds, seamless.
- Options: music on or off, volume, status line.
- Signed with a Developer ID and notarized. Ships as a Homebrew cask, a disk
  image and a zip.
