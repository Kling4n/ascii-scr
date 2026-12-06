# ASCII-skärmsläckare

En skärmsläckare för Windows med animationer ritade i tecken, visade genom ett
simulerat bildrör i stil med [cool-retro-term](https://github.com/Swordfish90/cool-retro-term),
med glöd, efterglöd, scanlinjer och brus. Den har en inställningspanel och är byggd
så att det är lätt att lägga till fler animationer, var och en med egna inställningar.

## Bygger på

- **[ASCII Reef](https://github.com/a0s/ascii-reef)** av a0s (MIT): revet med fisken,
  krabban och anemonen, och musiken. Det här repot är en fork av ASCII Reef.
- **[cool-retro-term](https://github.com/Swordfish90/cool-retro-term)** av Filippo
  Scognamiglio (Swordfish90): bildröret. Glöd, efterglöd, brus, darrning, ljuslinje,
  flimmer, synk, färgförskjutning, rastrering, ram, färger och profiler är
  cool-retro-terms inställningar, gjorda efter dess tekniker. Koden är skriven på
  nytt för det här programmet, eftersom cool-retro-term är GPL. Se
  [Bildröret](#bildröret).
- **[Shadertoy](https://www.shadertoy.com)**: tre av shaderna som följer med är
  gjorda av andra, se [Shadertoy](#shadertoy).

Den ersätter de två separata skärmsläckarna i `..\Norrsken.Windows` och
`..\AsciiReef.Windows`. Vid första starten tar den över revets inställningar och
bildrörets från Norrsken, om det finns några. Norrsken som animation finns inte
längre med.

## Installera

1. Ladda ner `AsciiSS.scr` från
   [Releases](https://github.com/em0g/ascii-reef/releases), eller bygg den själv
   (se nedan) och ta `dist\AsciiSS.scr`. Filen är inte signerad, så Windows kan
   varna för den första gången; välj då **Mer information → Kör ändå**.
2. Högerklicka på `AsciiSS.scr` och välj **Installera**. Du kan också kopiera filen
   till `C:\Windows\System32` och välja *ASCII-skärmsläckare* under
   **Inställningar → Anpassning → Låsskärm → Skärmsläckare**.
3. **Inställningar …** i samma dialog öppnar inställningspanelen. Du kan också
   dubbelklicka på `AsciiSS.scr` eller köra `AsciiSS.scr /c`.

Det behövs .NET Framework 4.8, som finns i Windows 10 och 11. Bildröret ritas av
grafikkortet med OpenGL 2.1. Saknas det ritas animationerna på processorn, men då
utan bildrörets effekter.

## Animationer

| Animation | Inställningar |
|---|---|
| **Revet**: korallrevet från [ASCII Reef](https://github.com/a0s/ascii-reef) av a0s, med fisk, krabba, anemon och musik | fisk, krabba, krabbans ben, fiskens lägsta nivå, statusrad, musik och volym |
| **Shadertoy**: valfri shader från [shadertoy.com](https://www.shadertoy.com), eller en av sju som följer med, ritad i tecken (se nedan) | vilken shader, alla i tur och ordning, hastighet, hur tecknen väljs, kontrast, färgstyrka, bakgrund |

Under **Allmänt** väljer du en animation, en slumpad per skärm, eller att de
ska turas om efter ett antal minuter med en övertoning emellan.

## Shadertoy

![En shader i tecken](docs/shadertoy.png)

Animationen **Shadertoy** kör en shader på grafikkortet och ritar bilden i tecken,
genom bildröret som allt annat. Varje ruta i rutnätet täcker ungefär 4 × 8
bildpunkter av shaderns bild:

- Där bilden har en kant eller en linje blir det tecknet vars form liknar den mest,
  som `/`, `_`, `(` eller `|`. Tecknet får färgen från den ljusa delen, och den mörka
  delen lyser bakom.
- Där ljuset är jämnt blir det ett tecken som är lika tätt som ljuset är starkt,
  från `.` till `@`.
- Ett tecken byts bara när ett annat är klart bättre, så att bilden inte flimrar.

Sju shaders följer med. Fyra är gjorda för skärmsläckaren: *Former* (ett klot, en
kub och en ring över ett schackrutigt golv), *Tunnel*, *Plasma* och *Hav i
solnedgång*. Tre är gjorda av andra på
Shadertoy och ligger som de var, med upphovspersonens egen text överst, i
`src/Animations/Shadertoy/Shaders`:

| Shader | Av | Licens |
|---|---|---|
| [The Universe Within](https://www.shadertoy.com/view/lscczl) | Martijn Steinrucken (BigWings) | CC BY-NC-SA 3.0 |
| [Star Nest](https://www.shadertoy.com/view/XlfGRj) | Pablo Roman Andrioli (Kali) | MIT |
| [The Big Bang](https://www.shadertoy.com/view/MdXSzS) | se Shadertoy | CC BY-NC-SA 3.0, Shadertoys standard |

För att lägga till en till på samma sätt: lägg koden i en `.glsl`-fil i den mappen
och en rad `Borrowed(...)` i `Builtin.cs`.

### Lägga till shaders

På sidan **Shadertoy** i panelen finns tre sätt:

- **Hämta från Shadertoy …**: klistra in länken, till exempel
  `https://www.shadertoy.com/view/XsXXDn`. Det behövs en egen API-nyckel, som du
  skaffar på [shadertoy.com/myapps](https://www.shadertoy.com/myapps). Nyckeln
  sparas krypterad för din Windows-användare. API:t lämnar bara ut shaders som
  skaparen har satt till *Public + API*. Texturer som shadern läser hämtas med.
  Shadertoy kan också neka program som det här; då svarar dialogen med 403.
- **Klistra in kod …**: kopiera koden från shaderns flikar på Shadertoy (Image och
  vid behov Common och Buffer A–D). Buffrarna kopplas till `iChannel0`–`3` i
  ordningen A till D, i alla steg. Kanaler utan buffer läser brus. Shadern provkörs
  innan den läggs till, så fel visas direkt med radnummer.
- **Importera fil …**: Shadertoys JSON (som API:t ger den) eller en fil med koden
  till Image (`.glsl`, `.frag`, `.txt`).

Shaders sparas som JSON i `%LOCALAPPDATA%\AsciiSS\Shadertoy`, och texturer i
`media` därunder. **Öppna mappen** öppnar den. En textur som saknas ersätts med brus;
lägg filen i `media` under samma namn som på Shadertoy så används den.

### Vad som fungerar

Det fungerar med Image, Common och Buffer A–D, texturer, alla vanliga uniforms
(`iTime`, `iResolution`, `iFrame`, `iDate`, `iChannelResolution` och så vidare;
`iMouse` står still på 0) och buffrar som läser sig själva. Tangentbord, ljud, mikrofon, webbkamera,
video, cubemaps och volymtexturer finns inte; de kanalerna är svarta. En shader som
inte går att köra visar felet på skärmen och under listan i panelen.

Shadertoy kräver OpenGL 3.3. Utan det visar animationen ett meddelande i stället.

## Inställningspanelen

![Panelen](docs/panel.png)

- **Till vänster** finns sidorna: Allmänt, Bildrör med fem undersidor och en sida
  per animation.
- **I mitten** finns inställningarna. Håll muspekaren över en inställning så
  förklaras den längst ner. Inställningar som inte gör något med de övriga som de
  står är gråa, till exempel *Ramens glans* utan ram.
- **Till höger** finns en förhandsvisning som visar varje ändring direkt, redan
  innan du sparar. *Visa* väljer vilken animation den visar.
- **Provkör i helskärm** startar skärmsläckaren med inställningarna i panelen,
  sparade eller inte.
- **Standardvärden** återställer sidan du står på. **Verkställ** sparar utan att
  stänga panelen.

Panelen bygger sig själv från listan över inställningar. En ny animation eller
en ny inställning får alltså sin sida, sina reglage och sin plats i registret
utan någon kod i panelen.

## Bildröret

Bildröret har inställningarna från
[cool-retro-term](https://github.com/Swordfish90/cool-retro-term), med de undantag
som står under listan. De gäller alla animationer.

| Sida | Inställning | I cool-retro-term | Vad den gör |
|---|---|---|---|
| Effekter | Glöd | Bloom | mjukt sken runt allt som lyser |
| | Efterglöd | Burn-in | ljuset dröjer kvar i fosforn när det flyttat sig |
| | Brus | Static noise | snö i bilden, mest mitt på |
| | Darrning | Jitter | bilden darrar punkt för punkt |
| | Ljuslinje | Glow line | ett ljust band som sveper nerför skärmen |
| | Flimmer | Flickering | ljusstyrkan fladdrar |
| | Horisontell synk | Horizontal sync | bilden rycker i sidled ibland |
| | Färgförskjutning | RGB shift | rött, grönt och blått glider isär |
| | Omgivningsljus | Ambient light | rummets ljus speglas i glaset |
| | Ramens glans | Frame shininess | skärmens ljus speglas i ramen |
| Skärm | Ljusstyrka | Brightness | |
| | Kontrast | Contrast | lägre gör det svarta ljusare och tecknen svagare |
| | Rastrering | Rasterization | ingen, scanlinjer, pixlar eller subpixlar |
| | Ram | Frame size | ram runt skärmen |
| | Marginal | Frame margin | mörk kant mellan ram och bild |
| | Hörnradie | Screen radius | rundade hörn |
| Färger | Färg | Chroma color | från en färg (grön/bärnsten-skärm) till animationens egna |
| | Blekning | Saturation color | drar teckenfärgen mot vitt |
| | Teckenfärg, Bakgrund, Ramfärg | Font, Background, Frame color | |
| Tecken | Typsnitt | Font | alla installerade typsnitt med lika breda tecken |
| | Pixliga tecken | (de lågupplösta typsnitten) | skarpa tecken i 8 × 16 punkter |
| | Storlek, Bredd, Radavstånd | Font scaling, Font width, Line spacing | |
| Prestanda | Bilder per sekund | Effects FPS | 20, 30 eller 60 |
| | Texturkvalitet | Texture quality | upplösningen bilden ritas i |
| | Glödens kvalitet | Bloom quality | |
| | Efterglödens kvalitet | Burn-in quality | |

**Utelämnat:**

- **Böjd skärm** (Screen curvature), enligt önskemål.
- **Opacitet** (Opacity): genomskinlig skärmsläckare skulle visa skrivbordet och det
  som ligger öppet på det.
- **Det som bara hör till ett terminalfönster**: eget kommando, blinkande markör,
  menyrad, rullning.

cool-retro-term har egna lågupplösta typsnitt som Apple ][ och IBM VGA. De följer
inte med här. *Pixliga tecken* ritar i stället det valda typsnittet skarpt i
8 × 16 punkter.

### Profiler

En profil är en uppsättning bildrörsinställningar med ett namn. De färdiga
profilerna är:

- Standard
- Grön fosfor
- Bärnsten
- Vit fosfor
- Gammal färg-tv
- Pixlig
- Ren bild

På sidan **Bildrör** väljer du en profil och finjusterar den sedan på sidorna
under. **Spara som …** sparar en egen profil. **Exportera …** och **Importera …**
flyttar en profil som en JSON-fil, till exempel:

```json
{"format":"asciiss-profile","version":1,"name":"Min profil",
 "settings":{"bloom":"0.75","fontColor":"#33FF66","chroma":"0","rasterization":"scanlines"}}
```

Inställningar som saknas i filen får sina standardvärden. Det som står under
*Prestanda* ingår inte i profilerna.

## Bygga

```powershell
dotnet build -c Release
```

Resultatet hamnar i `bin\Release\net48\AsciiSS.exe` och kopieras till
`dist\AsciiSS.scr`.

## Kommandoraden

Skärmsläckarens egna lägen är `/s` (helskärm), `/p <hwnd>` (den lilla bilden i
Windows dialog) och `/c` (panelen). `/c /page Effekter` öppnar panelen på en viss
sida. För att prova och felsöka finns också:

```text
AsciiSS.exe /window [1280x800] [/snap ut.png sekunder] [/silent]   i ett vanligt fönster
AsciiSS.exe /window [1280x800] /record mapp från sekunder          varje bildruta som PNG
AsciiSS.exe /frame ut.png [1920x1080] [sekunder]                   en bild ritad på CPU:n
AsciiSS.exe /text [sekunder]                                       en bild som text
AsciiSS.exe /list                                                  alla inställningar och deras värden
```

De fyra tar också emot följande, som läggs ovanpå de sparade inställningarna
(`/s` tar emot dem också):

```text
/anim shadertoy           animationen (reef, shadertoy), eller random eller cycle
/profile "Grön fosfor"    en bildrörsprofil
/flat                     bildröret utan effekter
/set tube.bloom=0.8       vilken inställning som helst, som /list visar dem; upprepa för fler
/seed 42                  samma scen varje gång
```

`/record` sparar bildrutorna från en tidpunkt och ett antal sekunder framåt, med så
många bilder per sekund som bildröret är inställt på. Klockan går då en bildruta i
taget, hur lång tid det än tar att rita och spara, så att filmen går jämnt. Med till
exempel `ffmpeg -framerate 30 -i mapp\frame-%05d.png film.mp4` blir rutorna en film.
Klippen i [README:n överst i repot](../README.md) är gjorda så.

Med miljövariabeln `ASCIISS_CPU=1` ritas allt på CPU:n, för att prova reservläget.

Inställningarna sparas som text i `HKEY_CURRENT_USER\Software\AsciiSS\<sektion>`.
Fel skrivs till `%LOCALAPPDATA%\AsciiSS\AsciiSS.log`.

## Lägga till en animation

1. Skapa en mapp under `src\Animations` med scenen i en egen namnrymd. Scenen ritar
   ett rutnät av tecken och ljus. Den implementerar `IScene`:
   - `Cells` och `Light`: fyra byte per ruta. `Cells` har rgb och tecknet (ASCII − 32),
     `Light` har ljuset bakom tecknen.
   - `Apply`: tar in inställningar som kan ändras medan scenen kör.
   - `Advance`: flyttar scenen framåt i tiden.
   - `Render`: fyller `Cells` och `Light`.
2. Skapa en klass som ärver `Animation` och fyller i:
   - `Id`, `Name` och `Description`.
   - `Options`: inställningarna, som `Slider`, `Toggle`, `Choice`, `ColorOption`
     eller `FontOption`, med `Label`, `Help` och vid behov `Group` och `EnabledWhen`.
     En `CustomOption` har en egen kontroll i panelen, som listan med shaders.
   - `Backdrop`: bakgrunden bakom tecknen.
   - `Create`: gör en scen.
   - `Outdated`: svarar om scenen måste göras om för nya inställningar.
   - `Started` och `Stopped`: för till exempel ljud.
3. Lägg till en rad i `Animation.All` i `src\Animations\Animation.cs`.

Animationen får då en egen sida i panelen och syns i förhandsvisningen. Den
sparas i registret, kan väljas med `/anim` och `/set`, och visas genom bildröret.
`src\Animations\Reef\ReefAnimation.cs` är ett exempel att utgå från.

Ljud som räknas fram medan det spelas kan ärva `SoundStream` i `src\Host`. Den
sköter uppspelningen med in- och uttoning. Klassen behöver bara fylla en buffert
med stereoljud i `Render`. Ingen av animationerna använder den just nu.

## Licens

MIT. Revet och musiken kommer från ASCII Reef av a0s (MIT), se `LICENSE`. Bildröret
är gjort efter teknikerna och inställningarna i cool-retro-term av Filippo
Scognamiglio. cool-retro-term är GPL, så ingen kod är kopierad därifrån. Tre av
shaderna under Shadertoy har sina egna licenser, se tabellen där. Två av dem är
CC BY-NC-SA 3.0, som inte tillåter att de säljs.
