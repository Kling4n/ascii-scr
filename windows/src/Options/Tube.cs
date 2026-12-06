// The picture tube's settings: the ones cool-retro-term has, save the curved screen,
// and those that only make sense in a terminal window (see the README). They are
// the same for every animation. Crt.cs draws them.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AsciiSS
{
    public enum Raster { None, Scanlines, Pixels, Subpixels }

    public static class Tube
    {
        public const string Effects = "Effekter", Screen = "Skärm", Colours = "Färger", Letters = "Tecken", Speed = "Prestanda";

        static bool Framed(Values v) => v.Float("frameSize") > 0;

        public static readonly Section Section = new Section("tube", "Bildrör", new Option[]
        {
            // effects
            new Slider { Page = Effects, Key = "bloom", Label = "Glöd", Value = 0.6f,
                Help = "Ett mjukt sken runt allt som lyser, som när ljuset sprids i glaset." },
            new Slider { Page = Effects, Key = "burnIn", Label = "Efterglöd", Value = 0.4f,
                Help = "Ljuset dröjer kvar en stund efter att det flyttat sig, som i fosforn på ett bildrör." },
            new Slider { Page = Effects, Key = "staticNoise", Label = "Brus", Value = 0.1f,
                Help = "Snö i bilden, mest mitt på skärmen." },
            new Slider { Page = Effects, Key = "jitter", Label = "Darrning", Value = 0,
                Help = "Bilden darrar en aning, punkt för punkt." },
            new Slider { Page = Effects, Key = "glowLine", Label = "Ljuslinje", Value = 0.2f,
                Help = "Ett ljust band som sveper nerför skärmen gång på gång." },
            new Slider { Page = Effects, Key = "flickering", Label = "Flimmer", Value = 0.1f,
                Help = "Ljusstyrkan fladdrar från bild till bild." },
            new Slider { Page = Effects, Key = "horizontalSync", Label = "Horisontell synk", Value = 0,
                Help = "Bilden rycker ibland i sidled, som när synken på en gammal tv inte riktigt håller." },
            new Slider { Page = Effects, Key = "rgbShift", Label = "Färgförskjutning", Value = 0.15f,
                Help = "Rött, grönt och blått hamnar en aning isär i sidled." },
            new Slider { Page = Effects, Key = "ambientLight", Label = "Omgivningsljus", Value = 0.15f,
                Help = "Ljus från rummet som speglas i glaset och lyser upp ramen." },
            new Slider { Page = Effects, Key = "frameShininess", Label = "Ramens glans", Value = 0.3f, EnabledWhen = Framed,
                Help = "Hur mycket av skärmens ljus som speglas i ramen. Syns bara med en ram." },

            // the screen
            new Slider { Page = Screen, Key = "brightness", Label = "Ljusstyrka", Value = 0.5f,
                Help = "Hela bildens ljusstyrka. Mitt på skalan är bilden som animationen ritar den." },
            new Slider { Page = Screen, Key = "contrast", Label = "Kontrast", Value = 1,
                Help = "Med lägre kontrast blir det svarta ljusare och tecknen svagare, som på ett gammalt bildrör." },
            new Choice { Page = Screen, Key = "rasterization", Label = "Rastrering", Value = "scanlines",
                Items = new[] { ("none", "Ingen"), ("scanlines", "Scanlinjer"), ("pixels", "Pixlar"), ("subpixels", "Subpixlar") },
                Help = "Mönstret som skärmen ritas i: inget, linjer som elektronstrålen drar, synliga bildpunkter, "
                    + "eller bildpunkter delade i rött, grönt och blått." },
            new Slider { Page = Screen, Key = "frameSize", Label = "Ram", Value = 0,
                Help = "En ram runt skärmen, som på en gammal tv eller bildskärm." },
            new Slider { Page = Screen, Key = "margin", Label = "Marginal", Value = 0,
                Help = "En mörk kant mellan ramen och bilden." },
            new Slider { Page = Screen, Key = "radius", Label = "Hörnradie", Value = 0,
                Help = "Hur runda skärmens hörn är." },

            // colours
            new Slider { Page = Colours, Key = "chroma", Label = "Färg", Value = 1, Low = "en färg", High = "alla färger",
                Help = "Längst till vänster lyser allt i teckenfärgen, som på en grön eller bärnstensfärgad skärm. "
                    + "Längst till höger har bilden animationens egna färger." },
            new Slider { Page = Colours, Key = "saturation", Label = "Blekning", Value = 0,
                Help = "Drar teckenfärgen mot vitt." },
            new ColorOption { Page = Colours, Key = "fontColor", Label = "Teckenfärg", Value = Color.White,
                Help = "Färgen på det som lyser. Med alla färger påslagna färgar den bilden, så vitt ger animationens egna färger." },
            new ColorOption { Page = Colours, Key = "backgroundColor", Label = "Bakgrund", Value = Color.Black,
                Help = "Färgen på det som är släckt." },
            new ColorOption { Page = Colours, Key = "frameColor", Label = "Ramfärg", Value = Color.FromArgb(52, 52, 56), EnabledWhen = Framed },

            // letters
            new FontOption { Page = Letters, Key = "font", Label = "Typsnitt", Value = GlyphAtlas.DefaultFont,
                Help = "Typsnittet som tecknen ritas med. Bara typsnitt där alla tecken är lika breda finns med." },
            new Toggle { Page = Letters, Key = "pixelFont", Label = "Pixliga tecken", Value = false,
                Help = "Skarpa tecken utan kantutjämning, i ett rutnät av 8 × 16 punkter som på en gammal dator." },
            new Slider { Page = Letters, Key = "fontScaling", Label = "Storlek", Min = 0.6f, Max = 1.6f, Value = 1, Step = 0.05f,
                Show = v => Percent(v), Help = "Större tecken ger färre tecken på skärmen." },
            new Slider { Page = Letters, Key = "fontWidth", Label = "Bredd", Min = 0.7f, Max = 1.4f, Value = 1, Step = 0.05f,
                Show = v => Percent(v), Help = "Hur breda tecknen är." },
            new Slider { Page = Letters, Key = "lineSpacing", Label = "Radavstånd", Min = 0, Max = 0.5f, Value = 0, Step = 0.05f,
                Show = v => "+" + Percent(v), Help = "Luft mellan raderna." },

            // how much work it is
            new Choice { Page = Speed, Key = "fps", Label = "Bilder per sekund", Value = "30", InProfile = false,
                Items = new[] { ("20", "20"), ("30", "30"), ("60", "60") },
                Help = "Hur ofta bilden ritas om. Färre bilder sparar ström." },
            new Slider { Page = Speed, Key = "textureQuality", Label = "Texturkvalitet", Min = 0.25f, Max = 1, Value = 1, InProfile = false,
                Show = v => Percent(v), Help = "Bilden ritas i den här upplösningen och skalas sedan upp till skärmen." },
            new Slider { Page = Speed, Key = "bloomQuality", Label = "Glödens kvalitet", Min = 0.1f, Max = 1, Value = 1, InProfile = false,
                Show = v => Percent(v), Help = "Lägre kvalitet räknar ut glöden i lägre upplösning." },
            new Slider { Page = Speed, Key = "burnInQuality", Label = "Efterglödens kvalitet", Min = 0.1f, Max = 1, Value = 0.5f, InProfile = false,
                Show = v => Percent(v), Help = "Lägre kvalitet sparar efterglöden i lägre upplösning, så att den blir suddigare." },
        });

        static string Percent(float v) => Math.Round(v * 100).ToString(CultureInfo.InvariantCulture) + " %";
    }

    /// <summary>The picture tube's settings as numbers, for drawing. Made once per set of settings.</summary>
    public sealed class TubeLook
    {
        public float Bloom, BurnIn, StaticNoise, Jitter, GlowLine, Flickering, HorizontalSync, RgbShift, AmbientLight, FrameShininess;
        public float Brightness, Contrast, FrameSize, Margin, Radius;
        public Raster Raster;
        public float Chroma, Saturation;
        public Rgb FontColor, BackgroundColor, FrameColor;
        public string Font;
        public bool PixelFont;
        public float FontScaling, FontWidth, LineSpacing;
        public int Fps;
        public float TextureQuality, BloomQuality, BurnInQuality;

        /// <summary>What lit and dark become: the font colour drawn toward white by the bleaching,
        /// and the two drawn toward each other by a low contrast.</summary>
        public Rgb Lit, Dark;
        /// <summary>Whether the colours come out as the animation made them.</summary>
        public bool TrueColour;

        public static TubeLook From(Values v)
        {
            var t = new TubeLook
            {
                Bloom = v.Float("bloom"), BurnIn = v.Float("burnIn"), StaticNoise = v.Float("staticNoise"),
                Jitter = v.Float("jitter"), GlowLine = v.Float("glowLine"), Flickering = v.Float("flickering"),
                HorizontalSync = v.Float("horizontalSync"), RgbShift = v.Float("rgbShift"),
                AmbientLight = v.Float("ambientLight"), FrameShininess = v.Float("frameShininess"),
                Brightness = v.Float("brightness"), Contrast = v.Float("contrast"),
                FrameSize = v.Float("frameSize"), Margin = v.Float("margin"), Radius = v.Float("radius"),
                Chroma = v.Float("chroma"), Saturation = v.Float("saturation"),
                FontColor = Of(v.Color("fontColor")), BackgroundColor = Of(v.Color("backgroundColor")), FrameColor = Of(v.Color("frameColor")),
                Font = v.Text("font"), PixelFont = v.Bool("pixelFont"),
                FontScaling = v.Float("fontScaling"), FontWidth = v.Float("fontWidth"), LineSpacing = v.Float("lineSpacing"),
                Fps = int.Parse(v.Text("fps"), CultureInfo.InvariantCulture),
                TextureQuality = v.Float("textureQuality"), BloomQuality = v.Float("bloomQuality"), BurnInQuality = v.Float("burnInQuality"),
            };
            switch (v.Text("rasterization"))
            {
                case "scanlines": t.Raster = Raster.Scanlines; break;
                case "pixels": t.Raster = Raster.Pixels; break;
                case "subpixels": t.Raster = Raster.Subpixels; break;
                default: t.Raster = Raster.None; break;
            }
            Rgb s = Mix(t.FontColor, new Rgb(1, 1, 1), t.Saturation * 0.5f);
            float k = 0.7f + 0.3f * t.Contrast;
            t.Lit = Mix(t.BackgroundColor, s, k);
            t.Dark = Mix(s, t.BackgroundColor, k);
            t.TrueColour = t.Chroma >= 0.999f && Near(t.Lit, 1) && Near(t.Dark, 0);
            return t;
        }

        static bool Near(Rgb c, float v) => Math.Abs(c.R - v) < 0.002f && Math.Abs(c.G - v) < 0.002f && Math.Abs(c.B - v) < 0.002f;
        static Rgb Of(Color c) => new Rgb(c.R / 255f, c.G / 255f, c.B / 255f);
        public static Rgb Mix(Rgb a, Rgb b, float t) => new Rgb(a.R + (b.R - a.R) * t, a.G + (b.G - a.G) * t, a.B + (b.B - a.B) * t);

        /// <summary>Gain at the middle of the brightness slider is 1, from 0.5 to 1.5.</summary>
        public float Gain => 0.5f + Brightness;

        /// <summary>The frame round the screen, in pixels, for a window <paramref name="h"/> pixels high.</summary>
        public int FramePixels(int h) => (int)Math.Round(FrameSize * 0.07f * h);
        public float RadiusPixels(int h) => Radius * 120 * h / 1080f;

        /// <summary>Where the picture goes in a window of this size: inside the frame and the margin.</summary>
        public Rectangle Picture(int w, int h)
        {
            float r = RadiusPixels(h);
            // a margin as wide as the corner sticks out, so that the picture's own corners do not get cut
            int inset = FramePixels(h) + (int)Math.Round(Margin * 40 * h / 1080f + (1 - 0.7071f) * r);
            inset = Math.Min(inset, Math.Min(w, h) / 2 - 16);
            return Rectangle.FromLTRB(inset, inset, w - inset, h - inset);
        }
    }

    /// <summary>A set of picture-tube settings with a name: the ones that come with the program,
    /// and the user's own, kept under HKEY_CURRENT_USER\Software\AsciiSS\profiles.</summary>
    public sealed class Profile
    {
        public string Name;
        public bool BuiltIn;
        /// <summary>Settings as text, by key; the ones left out are as they are to begin with.</summary>
        public Dictionary<string, string> Settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public override string ToString() => BuiltIn ? Name : Name + " (egen)";

        /// <summary>Every setting of the profile into <paramref name="tube"/>; the ones not part of a profile stay.</summary>
        public void ApplyTo(Values tube)
        {
            foreach (var o in tube.Section.Options.Where(o => o.InProfile)) tube.Set(o.Key, o.Default);
            foreach (var kv in Settings)
            {
                var o = tube.Section.Find(kv.Key);
                if (o != null && o.InProfile) tube.TrySet(kv.Key, kv.Value);
            }
        }

        public static Profile Of(string name, Values tube)
        {
            var p = new Profile { Name = name };
            foreach (var o in tube.Section.Options.Where(o => o.InProfile)) p.Settings[o.Key] = o.Write(tube.Get(o.Key));
            return p;
        }

        static Profile Make(string name, params (string, string)[] settings)
        {
            var p = new Profile { Name = name, BuiltIn = true };
            foreach (var (k, v) in settings) p.Settings[k] = v;
            return p;
        }

        public static readonly IReadOnlyList<Profile> BuiltIns = new[]
        {
            Make("Standard"),
            Make("Grön fosfor",
                ("chroma", "0"), ("fontColor", "#33FF66"), ("backgroundColor", "#010A04"), ("saturation", "0.15"),
                ("contrast", "0.9"), ("bloom", "0.75"), ("burnIn", "0.5"), ("staticNoise", "0.12"), ("glowLine", "0.25"),
                ("rgbShift", "0")),
            Make("Bärnsten",
                ("chroma", "0"), ("fontColor", "#FFA817"), ("backgroundColor", "#0A0500"), ("saturation", "0.1"),
                ("contrast", "0.9"), ("bloom", "0.7"), ("burnIn", "0.55"), ("staticNoise", "0.12"), ("glowLine", "0.25"),
                ("rgbShift", "0")),
            Make("Vit fosfor",
                ("chroma", "0"), ("fontColor", "#DCE8FF"), ("backgroundColor", "#04060A"), ("saturation", "0.1"),
                ("contrast", "0.92"), ("bloom", "0.6"), ("burnIn", "0.45"), ("staticNoise", "0.15"), ("rgbShift", "0")),
            Make("Gammal färg-tv",
                ("chroma", "0.85"), ("contrast", "0.85"), ("rgbShift", "0.45"), ("jitter", "0.15"), ("horizontalSync", "0.15"),
                ("staticNoise", "0.25"), ("glowLine", "0.35"), ("flickering", "0.2"), ("bloom", "0.7"), ("burnIn", "0.45"),
                ("frameSize", "0.35"), ("margin", "0.3"), ("radius", "0.35"), ("ambientLight", "0.3"), ("frameShininess", "0.4"),
                ("rasterization", "subpixels")),
            Make("Pixlig",
                ("pixelFont", "1"), ("rasterization", "pixels"), ("fontScaling", "1.3"), ("bloom", "0.5"), ("rgbShift", "0"),
                ("staticNoise", "0.06")),
            Make("Ren bild",
                ("bloom", "0"), ("burnIn", "0"), ("staticNoise", "0"), ("glowLine", "0"), ("flickering", "0"), ("rgbShift", "0"),
                ("ambientLight", "0"), ("rasterization", "none")),
        };

        const string UserKey = @"Software\AsciiSS\profiles";

        public static List<Profile> Users()
        {
            var list = new List<Profile>();
            try
            {
                using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UserKey))
                {
                    if (key == null) return list;
                    foreach (string name in key.GetSubKeyNames().OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
                    {
                        using (var sub = key.OpenSubKey(name))
                        {
                            var p = new Profile { Name = name };
                            foreach (string k in sub.GetValueNames())
                            {
                                if (sub.GetValue(k) is string s) p.Settings[k] = s;
                            }
                            list.Add(p);
                        }
                    }
                }
            }
            catch (Exception e)
            {
                Log.Write("profiles: " + e.Message);
            }
            return list;
        }

        public void SaveAsUser()
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(UserKey + "\\" + Name))
            {
                foreach (string k in key.GetValueNames()) key.DeleteValue(k);
                foreach (var kv in Settings) key.SetValue(kv.Key, kv.Value, Microsoft.Win32.RegistryValueKind.String);
            }
        }

        public static void RemoveUser(string name)
        {
            using (var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(UserKey, true))
            {
                key?.DeleteSubKeyTree(name, false);
            }
        }

        // a file of its own, to give to someone else: JSON, with the settings as text

        const string Format = "asciiss-profile";

        public string ToJson()
        {
            var o = new Dictionary<string, object>
            {
                ["format"] = Format,
                ["version"] = 1,
                ["name"] = Name,
                ["settings"] = Settings.ToDictionary(kv => kv.Key, kv => (object)kv.Value),
            };
            return new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(o);
        }

        /// <summary>A profile from a file written by <see cref="ToJson"/>; throws with a message for the user if it is not one.</summary>
        public static Profile FromJson(string json)
        {
            Dictionary<string, object> o;
            try
            {
                o = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(json);
            }
            catch (Exception)
            {
                throw new FormatException("Filen är inte en profil.");
            }
            if (o == null || !(o.TryGetValue("format", out object f) && (f as string) == Format)
                || !(o.TryGetValue("settings", out object s) && s is Dictionary<string, object> settings))
            {
                throw new FormatException("Filen är inte en profil.");
            }
            var p = new Profile { Name = o.TryGetValue("name", out object n) && n is string name && name.Trim().Length > 0 ? name.Trim() : "Importerad" };
            foreach (var kv in settings)
            {
                if (kv.Value != null) p.Settings[kv.Key] = Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
            }
            return p;
        }
    }
}
