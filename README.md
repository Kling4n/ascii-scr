<p align="center">
  <img src="windows/docs/clips/revet.webp" width="960"
       alt="A clownfish drawn in text characters swims by its anemone while a crab walks the sand, on a glowing picture tube">
</p>

<h1 align="center">ASCII screen saver</h1>

<p align="center">
  A screen saver for Windows with animations drawn in text characters, shown on a simulated picture tube.<br>
  The coral reef from <a href="https://github.com/a0s/ascii-reef">ASCII Reef</a>, shaders from
  <a href="https://www.shadertoy.com">Shadertoy</a>, and the picture tube's settings from
  <a href="https://github.com/Swordfish90/cool-retro-term">cool-retro-term</a>.
</p>

<p align="center">
  <a href="https://github.com/em0g/ascii-scr/releases/latest"><b>Download AsciiSS.scr</b></a>
  &nbsp;·&nbsp; <a href="#install">Install</a>
  &nbsp;·&nbsp; <a href="windows/README.md">Full documentation</a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6" alt="Windows 10 and 11">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4" alt=".NET Framework 4.8">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-yellow.svg" alt="MIT license"></a>
</p>

The screen saver and its settings panel are in Swedish. Where this page names something
in the program, the Swedish name comes first, with the English in brackets.

## Animations

### The reef (*Revet*)

The coral reef from ASCII Reef by a0s. A clownfish lives in a sea anemone, a crab keeps to
the sand around it, and a slow underwater soundtrack plays. You can turn the fish, the
crab, the status line and the music on and off, choose how the crab's legs are drawn, and
set how low the fish swims.

### Shadertoy

A shader runs on the graphics card, and its picture is drawn in characters. Where the
picture has an edge or a line, the character whose shape matches it best is used, such as
`/`, `_`, `(` or `|`. Where the light is even, the character is as dense as the light is
bright, from `.` to `@`. Eight shaders come with it:

<table>
  <tr>
    <td width="50%"><img src="windows/docs/clips/former.webp" alt="A shape that changes between a ball, a box and a ring over a chequered floor, drawn in characters"><br>
      <b>Shapes</b> (<i>Former</i>): a shape that changes between a ball, a box and a ring over a chequered floor.</td>
    <td width="50%"><img src="windows/docs/clips/tunnel.webp" alt="A winding chequered tunnel, drawn in characters"><br>
      <b>Tunnel</b>: an endless chequered tunnel that winds.</td>
  </tr>
  <tr>
    <td><img src="windows/docs/clips/plasma.webp" alt="Colored waves running through each other, drawn in characters"><br>
      <b>Plasma</b>: the demoscene's classic plasma, waves running through each other in every color.</td>
    <td><img src="windows/docs/clips/hav.webp" alt="Waves rolling toward a setting sun, drawn in characters"><br>
      <b>Sea at sunset</b> (<i>Hav i solnedgång</i>): waves rolling toward a setting sun.</td>
  </tr>
  <tr>
    <td><img src="windows/docs/clips/universe-within.webp" alt="A glittering web of points and lines, drawn in characters"><br>
      <b><a href="https://www.shadertoy.com/view/lscczl">The Universe Within</a></b> by Martijn Steinrucken (BigWings):
      layers of points and lines that glitter and drift toward you.</td>
    <td><img src="windows/docs/clips/star-nest.webp" alt="A journey through stars and nebulae, drawn in characters"><br>
      <b><a href="https://www.shadertoy.com/view/XlfGRj">Star Nest</a></b> by Pablo Roman Andrioli (Kali):
      a slow journey through a field of stars and nebulae.</td>
  </tr>
  <tr>
    <td><img src="windows/docs/clips/big-bang.webp" alt="A swirling galaxy, drawn in characters"><br>
      <b><a href="https://www.shadertoy.com/view/MdXSzS">The Big Bang</a></b>: a swirling galaxy.</td>
    <td><img src="windows/docs/clips/romanesco.webp" alt="A romanesco that zooms into itself, lit by a flickering lamp, drawn in characters"><br>
      <b><a href="https://www.shadertoy.com/view/sf2cRK">1202 B1 (Romanesco)</a></b> by metaglsl:
      a romanesco that zooms into itself without end, lit by a flickering lamp.</td>
  </tr>
</table>

**And more:** on the panel's Shadertoy page you can fetch shaders from shadertoy.com with a
link and an API key of your own, paste the code, or import a file. Image, Common,
Buffer A–D and textures work. All the shaders can also take turns, and you can set the
speed, the contrast, the strength of the colors and how the characters are chosen.

On the **Allmänt** (General) page you choose an animation, a random one on each screen, or
that they take turns every few minutes with a fade between them.

## The picture tube

Everything is shown on a simulated picture tube with the settings of
[cool-retro-term](https://github.com/Swordfish90/cool-retro-term) by Filippo Scognamiglio:
bloom, burn-in, static noise, jitter, glow line, flickering, horizontal sync, RGB shift,
ambient light, rasterization (scanlines, pixels or subpixels), frame, rounded corners,
colors and fonts. The curved screen is left out, and so is what only belongs to a terminal
window. The picture tube is drawn by the graphics card with OpenGL.

There are ready-made profiles: *Standard*, *Grön fosfor* (green phosphor), *Bärnsten*
(amber), *Vit fosfor* (white phosphor), *Gammal färg-tv* (old color TV), *Pixlig*
(pixelated) and *Ren bild* (clean picture). Your own profiles can be saved, exported and
imported as JSON.

<table>
  <tr>
    <td width="50%"><img src="windows/docs/clips/gron-fosfor.webp" alt="The reef in green, as on an old green monitor"><br>
      The reef with the <b>Grön fosfor</b> (green phosphor) profile.</td>
    <td width="50%"><img src="windows/docs/clips/barnsten.webp" alt="Shapes in amber, as on an old amber monitor"><br>
      Shapes with the <b>Bärnsten</b> (amber) profile.</td>
  </tr>
</table>

## The settings panel

![The settings panel, with its pages on the left, the settings in the middle and a preview on the right](windows/docs/panel.png)

The pages are on the left: General, the picture tube with five pages under it, and a page
for each animation. On the right, every change shows at once in a preview, even before
you save it. **Provkör i helskärm** (try in full screen) starts the screen saver with the
settings as they stand.

## Install

1. Download `AsciiSS.scr` from [Releases](https://github.com/em0g/ascii-scr/releases/latest).
2. Right-click the file and choose **Install**. You can also copy it to
   `C:\Windows\System32` and choose *ASCII-skärmsläckare* under
   **Settings → Personalization → Lock screen → Screen saver**.
3. **Settings…** in the same dialog opens the settings panel.

The file is not signed, so Windows may warn about it the first time. Choose
**More info → Run anyway**.

It needs .NET Framework 4.8, which comes with Windows 10 and 11, and OpenGL 2.1 for the
picture tube. Shadertoy needs OpenGL 3.3. Without OpenGL the animations are drawn on the
processor, but without the picture tube's effects.

## Build

```powershell
cd windows
dotnet build -c Release
```

The result is `windows\bin\Release\net48\AsciiSS.exe`, which is copied to
`windows\dist\AsciiSS.scr`.

[windows/README.md](windows/README.md) has the rest: every setting of the picture tube and
what it is called in cool-retro-term, the command line for trying things out, how
shaders are fetched and what works in them, and how to add an animation of your own. The
panel, the registry and the command line then work for it without any more code.

The clips on this page were recorded with the screen saver's own `/record`. The characters
are at size 1.3, and the static noise, flickering and glow line are off to keep the files
smaller.

## Built on

- **[ASCII Reef](https://github.com/a0s/ascii-reef)** by a0s (MIT): the reef, the fish,
  the crab, the anemone and the music. This repository is a fork of ASCII Reef. The
  original for macOS is still in `Sources/`, and its README is in
  [README.macos.md](README.macos.md).
- **[cool-retro-term](https://github.com/Swordfish90/cool-retro-term)** by Filippo
  Scognamiglio (Swordfish90): the picture tube. Its settings and techniques come from
  there, but the code is written anew for this program, because cool-retro-term is GPL.
- **[Shadertoy](https://www.shadertoy.com)**: *The Universe Within* by Martijn Steinrucken
  (CC BY-NC-SA 3.0), *Star Nest* by Pablo Roman Andrioli (MIT), *The Big Bang*
  (CC BY-NC-SA 3.0, Shadertoy's default) and *1202 B1 (Romanesco)* by metaglsl
  (CC BY-NC-SA 4.0). They are kept in `windows/src/Animations/Shadertoy/Shaders`, with
  their authors' own words at the top, or who made them and under what license. Shapes,
  Tunnel, Plasma and Sea at sunset were written for the screen saver.

## License

MIT, see [LICENSE](LICENSE). Four of the shaders have licenses of their own, see above.
Three of them are CC BY-NC-SA, which does not allow commercial use.
