<p align="center">
  <img src="windows/docs/clips/revet.webp" width="960"
       alt="En clownfisk ritad i tecken simmar vid sin anemon medan en krabba går på sanden, genom ett bildrör som glöder">
</p>

<h1 align="center">ASCII-skärmsläckare</h1>

<p align="center">
  En skärmsläckare för Windows med animationer ritade i tecken, visade genom ett simulerat bildrör.<br>
  Korallrevet från <a href="https://github.com/a0s/ascii-reef">ASCII Reef</a>, shaders från
  <a href="https://www.shadertoy.com">Shadertoy</a> och bildrörets inställningar från
  <a href="https://github.com/Swordfish90/cool-retro-term">cool-retro-term</a>.
</p>

<p align="center">
  <a href="https://github.com/em0g/ascii-reef/releases/latest"><b>Ladda ner AsciiSS.scr</b></a>
  &nbsp;·&nbsp; <a href="#installera">Installera</a>
  &nbsp;·&nbsp; <a href="windows/README.md">Hela beskrivningen</a>
</p>

<p align="center">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D6" alt="Windows 10 och 11">
  <img src="https://img.shields.io/badge/.NET%20Framework-4.8-512BD4" alt=".NET Framework 4.8">
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT-yellow.svg" alt="MIT-licens"></a>
</p>

## Animationer

### Revet

Korallrevet från ASCII Reef av a0s. En clownfisk bor i en anemon, en krabba håller
till på sanden runt den, och en lugn undervattensmusik spelar. Du kan slå av och på
fisken, krabban, statusraden och musiken, välja hur krabbans ben ritas och hur lågt
fisken simmar.

### Shadertoy

En shader körs på grafikkortet och bilden ritas i tecken. Där bilden har en kant
eller en linje blir det tecknet vars form liknar den mest, som `/`, `_`, `(` eller `|`.
Där ljuset är jämnt blir det ett tecken som är lika tätt som ljuset är starkt, från
`.` till `@`. Sju shaders följer med:

<table>
  <tr>
    <td width="50%"><img src="windows/docs/clips/former.webp" alt="Ett föremål som skiftar mellan klot, kub och ring över ett schackrutigt golv, ritat i tecken"><br>
      <b>Former</b>: ett föremål som skiftar mellan klot, kub och ring över ett schackrutigt golv.</td>
    <td width="50%"><img src="windows/docs/clips/tunnel.webp" alt="En rutig tunnel som slingrar sig, ritad i tecken"><br>
      <b>Tunnel</b>: en oändlig rutig tunnel som slingrar sig.</td>
  </tr>
  <tr>
    <td><img src="windows/docs/clips/plasma.webp" alt="Färgade vågor som går genom varandra, ritade i tecken"><br>
      <b>Plasma</b>: demoscenens klassiska plasma, vågor som går genom varandra i alla färger.</td>
    <td><img src="windows/docs/clips/hav.webp" alt="Vågor som rullar mot en nedgående sol, ritade i tecken"><br>
      <b>Hav i solnedgång</b>: vågor som rullar mot en sol som går ner.</td>
  </tr>
  <tr>
    <td><img src="windows/docs/clips/universe-within.webp" alt="Ett glittrande nät av punkter och linjer, ritat i tecken"><br>
      <b><a href="https://www.shadertoy.com/view/lscczl">The Universe Within</a></b> av Martijn Steinrucken (BigWings):
      ett nät av punkter och linjer i lager som glittrar och driver mot en.</td>
    <td><img src="windows/docs/clips/star-nest.webp" alt="En färd genom stjärnor och nebulosor, ritad i tecken"><br>
      <b><a href="https://www.shadertoy.com/view/XlfGRj">Star Nest</a></b> av Pablo Roman Andrioli (Kali):
      en långsam färd genom ett fält av stjärnor och nebulosor.</td>
  </tr>
  <tr>
    <td><img src="windows/docs/clips/big-bang.webp" alt="En virvlande galax, ritad i tecken"><br>
      <b><a href="https://www.shadertoy.com/view/MdXSzS">The Big Bang</a></b>: en galax som virvlar.</td>
    <td>
      <b>Och fler</b>: i panelen kan du hämta shaders från shadertoy.com med en länk
      och en egen API-nyckel, klistra in koden eller importera en fil. Image, Common, Buffer A–D och
      texturer fungerar. Du kan också låta alla shaders turas om, och ställa in
      hastighet, kontrast, färgstyrka och hur tecknen väljs.
    </td>
  </tr>
</table>

Under **Allmänt** i panelen väljer du en animation, en slumpad per skärm, eller att
de ska turas om efter ett antal minuter med en övertoning emellan.

## Bildröret

Allt visas genom ett simulerat bildrör med inställningarna från
[cool-retro-term](https://github.com/Swordfish90/cool-retro-term) av Filippo
Scognamiglio: glöd, efterglöd, brus, darrning, ljuslinje, flimmer, horisontell synk,
färgförskjutning, omgivningsljus, rastrering (scanlinjer, pixlar eller subpixlar),
ram, rundade hörn, färger och typsnitt. Den böjda skärmen är utelämnad, liksom det
som bara hör till ett terminalfönster. Bildröret ritas av grafikkortet med OpenGL.

Det finns färdiga profiler: *Standard*, *Grön fosfor*, *Bärnsten*, *Vit fosfor*,
*Gammal färg-tv*, *Pixlig* och *Ren bild*. Egna profiler kan sparas, exporteras och
importeras som JSON.

<table>
  <tr>
    <td width="50%"><img src="windows/docs/clips/gron-fosfor.webp" alt="Revet i grönt, som på en gammal grön skärm"><br>
      Revet med profilen <b>Grön fosfor</b>.</td>
    <td width="50%"><img src="windows/docs/clips/barnsten.webp" alt="Former i bärnstensgult, som på en gammal bärnstensskärm"><br>
      Former med profilen <b>Bärnsten</b>.</td>
  </tr>
</table>

## Inställningspanelen

![Inställningspanelen med sidorna till vänster, inställningarna i mitten och en förhandsvisning till höger](windows/docs/panel.png)

Till vänster finns sidorna: Allmänt, Bildrör med fem undersidor och en sida per
animation. Till höger syns varje ändring direkt i en förhandsvisning, redan innan du
sparar. **Provkör i helskärm** startar skärmsläckaren med inställningarna som de står.

## Installera

1. Ladda ner `AsciiSS.scr` från [Releases](https://github.com/em0g/ascii-reef/releases/latest).
2. Högerklicka på filen och välj **Installera**. Du kan också kopiera den till
   `C:\Windows\System32` och välja *ASCII-skärmsläckare* under
   **Inställningar → Anpassning → Låsskärm → Skärmsläckare**.
3. **Inställningar …** i samma dialog öppnar inställningspanelen.

Filen är inte signerad, så Windows kan varna för den första gången. Välj då
**Mer information → Kör ändå**.

Det behövs .NET Framework 4.8, som finns i Windows 10 och 11, och OpenGL 2.1 för
bildröret. Shadertoy kräver OpenGL 3.3. Utan OpenGL ritas animationerna på
processorn, men då utan bildrörets effekter.

## Bygga

```powershell
cd windows
dotnet build -c Release
```

Resultatet hamnar i `windows\bin\Release\net48\AsciiSS.exe` och kopieras till
`windows\dist\AsciiSS.scr`.

I [windows/README.md](windows/README.md) finns resten: alla bildrörets inställningar
och vad de motsvarar i cool-retro-term, kommandoraden för att prova och felsöka, hur
shaders hämtas och vad som fungerar i dem, och hur du lägger till en egen animation.
Panelen, registret och kommandoraden fungerar då för den utan någon mer kod.

Klippen på den här sidan är inspelade med skärmsläckarens egen `/record`. Tecknen är
i storlek 1,3, och brus, flimmer och ljuslinje är avslagna för att filerna ska bli
mindre.

## Bygger på

- **[ASCII Reef](https://github.com/a0s/ascii-reef)** av a0s (MIT): revet, fisken,
  krabban, anemonen och musiken. Det här repot är en fork av ASCII Reef. Originalet
  för macOS ligger kvar i `Sources/`, och dess README finns i
  [README.macos.md](README.macos.md).
- **[cool-retro-term](https://github.com/Swordfish90/cool-retro-term)** av Filippo
  Scognamiglio (Swordfish90): bildröret. Inställningarna och teknikerna kommer därifrån,
  men koden är skriven på nytt för det här programmet, eftersom cool-retro-term är GPL.
- **[Shadertoy](https://www.shadertoy.com)**: *The Universe Within* av Martijn
  Steinrucken (CC BY-NC-SA 3.0), *Star Nest* av Pablo Roman Andrioli (MIT) och
  *The Big Bang* (CC BY-NC-SA 3.0, Shadertoys standard). De ligger som de var, med
  upphovspersonens egen text överst, i `windows/src/Animations/Shadertoy/Shaders`.
  Former, Tunnel, Plasma och Hav i solnedgång är gjorda för skärmsläckaren.

## Licens

MIT, se [LICENSE](LICENSE). Tre av shaderna har sina egna licenser, se ovan. Två av
dem är CC BY-NC-SA 3.0, som inte tillåter att de används kommersiellt.
