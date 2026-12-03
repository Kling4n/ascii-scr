# Changelog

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
