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
        public const string Effects = "Effects", Screen = "Screen", Colours = "Colors", Letters = "Characters", Speed = "Performance";

        static bool Framed(Values v) => v.Float("frameSize") > 0;

        public static readonly Section Section = new Section("tube", "Picture tube", new Option[]
        {
            // effects
            new Slider { Page = Effects, Key = "bloom", Label = "Bloom", Value = 0.6f,
                Help = "A soft glow around everything that is lit, as when light spreads in the glass." },
            new Slider { Page = Effects, Key = "burnIn", Label = "Burn-in", Value = 0.4f,
                Help = "Light lingers for a while after it has moved on, as in the phosphor of a picture tube." },
            new Slider { Page = Effects, Key = "staticNoise", Label = "Static noise", Value = 0.1f,
                Help = "Snow in the picture, most of it in the middle of the screen." },
            new Slider { Page = Effects, Key = "jitter", Label = "Jitter", Value = 0,
                Help = "The picture trembles a little, point by point." },
            new Slider { Page = Effects, Key = "glowLine", Label = "Glow line", Value = 0.2f,
                Help = "A bright band that sweeps down the screen again and again." },
            new Slider { Page = Effects, Key = "flickering", Label = "Flickering", Value = 0.1f,
                Help = "The brightness flutters from frame to frame." },
            new Slider { Page = Effects, Key = "horizontalSync", Label = "Horizontal sync", Value = 0,
                Help = "The picture now and then jerks sideways, as when the sync of an old TV does not quite hold." },
            new Slider { Page = Effects, Key = "rgbShift", Label = "RGB shift", Value = 0.15f,
                Help = "Red, green and blue drift a little apart sideways." },
            new Slider { Page = Effects, Key = "ambientLight", Label = "Ambient light", Value = 0.15f,
                Help = "Light from the room, reflected in the glass and lighting up the frame." },
            new Slider { Page = Effects, Key = "frameShininess", Label = "Frame shininess", Value = 0.3f, EnabledWhen = Framed,
                Help = "How much of the screen's light the frame reflects. Shows only with a frame." },

            // the screen
            new Slider { Page = Screen, Key = "brightness", Label = "Brightness", Value = 0.5f,
                Help = "The brightness of the whole picture. In the middle of the scale the picture is as the animation draws it." },
            new Slider { Page = Screen, Key = "contrast", Label = "Contrast", Value = 1,
                Help = "With less contrast the black gets lighter and the characters fainter, as on an old picture tube." },
            new Choice { Page = Screen, Key = "rasterization", Label = "Rasterization", Value = "scanlines",
                Items = new[] { ("none", "None"), ("scanlines", "Scanlines"), ("pixels", "Pixels"), ("subpixels", "Subpixels") },
                Help = "The pattern the screen is drawn in: none, the lines the electron beam draws, visible pixels, "
                    + "or pixels split into red, green and blue." },
            new Slider { Page = Screen, Key = "frameSize", Label = "Frame", Value = 0,
                Help = "A frame around the screen, as on an old TV or monitor." },
            new Slider { Page = Screen, Key = "margin", Label = "Margin", Value = 0,
                Help = "A dark border between the frame and the picture." },
            new Slider { Page = Screen, Key = "radius", Label = "Corner radius", Value = 0,
                Help = "How round the screen's corners are." },

            // colours
            new Slider { Page = Colours, Key = "chroma", Label = "Color", Value = 1, Low = "one color", High = "all colors",
                Help = "At the far left everything glows in the font color, as on a green or amber monitor. "
                    + "At the far right the picture has the animation's own colors." },
            new Slider { Page = Colours, Key = "saturation", Label = "Bleaching", Value = 0,
                Help = "Draws the font color toward white." },
            new ColorOption { Page = Colours, Key = "fontColor", Label = "Font color", Value = Color.White,
                Help = "The color of what is lit. With all colors on, it tints the picture, so white gives the animation's own colors." },
            new ColorOption { Page = Colours, Key = "backgroundColor", Label = "Background", Value = Color.Black,
                Help = "The color of what is dark." },
            new ColorOption { Page = Colours, Key = "frameColor", Label = "Frame color", Value = Color.FromArgb(52, 52, 56), EnabledWhen = Framed },

            // letters
            new FontOption { Page = Letters, Key = "font", Label = "Font", Value = GlyphAtlas.DefaultFont,
                Help = "The font the characters are drawn in. Only fonts whose characters are all the same width are listed." },
            new Toggle { Page = Letters, Key = "pixelFont", Label = "Pixel font", Value = false,
                Help = "Sharp characters without anti-aliasing, on a grid of 8 × 16 dots as on an old computer." },
            new Slider { Page = Letters, Key = "fontScaling", Label = "Size", Min = 0.6f, Max = 1.6f, Value = 1, Step = 0.05f,
                Show = v => Percent(v), Help = "Larger characters mean fewer of them on the screen." },
            new Slider { Page = Letters, Key = "fontWidth", Label = "Width", Min = 0.7f, Max = 1.4f, Value = 1, Step = 0.05f,
                Show = v => Percent(v), Help = "How wide the characters are." },
            new Slider { Page = Letters, Key = "lineSpacing", Label = "Line spacing", Min = 0, Max = 0.5f, Value = 0, Step = 0.05f,
                Show = v => "+" + Percent(v), Help = "Room between the lines." },

            // how much work it is
            new Choice { Page = Speed, Key = "fps", Label = "Frames per second", Value = "30", InProfile = false,
                Items = new[] { ("20", "20"), ("30", "30"), ("60", "60") },
                Help = "How often the picture is drawn. Fewer frames save power." },
            new Slider { Page = Speed, Key = "textureQuality", Label = "Texture quality", Min = 0.25f, Max = 1, Value = 1, InProfile = false,
                Show = v => Percent(v), Help = "The picture is drawn at this resolution, then scaled up to the screen." },
            new Slider { Page = Speed, Key = "bloomQuality", Label = "Bloom quality", Min = 0.1f, Max = 1, Value = 1, InProfile = false,
                Show = v => Percent(v), Help = "Lower quality works the bloom out at a lower resolution." },
            new Slider { Page = Speed, Key = "burnInQuality", Label = "Burn-in quality", Min = 0.1f, Max = 1, Value = 0.5f, InProfile = false,
                Show = v => Percent(v), Help = "Lower quality keeps the burn-in at a lower resolution, so that it is blurrier." },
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
    /// and the user's own, kept in the settings under profiles.</summary>
    public sealed class Profile
    {
        public string Name;
        public bool BuiltIn;
        /// <summary>Settings as text, by key; the ones left out are as they are to begin with.</summary>
        public Dictionary<string, string> Settings = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public override string ToString() => BuiltIn ? Name : Name + " (custom)";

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
            Make("Green phosphor",
                ("chroma", "0"), ("fontColor", "#33FF66"), ("backgroundColor", "#010A04"), ("saturation", "0.15"),
                ("contrast", "0.9"), ("bloom", "0.75"), ("burnIn", "0.5"), ("staticNoise", "0.12"), ("glowLine", "0.25"),
                ("rgbShift", "0")),
            Make("Amber",
                ("chroma", "0"), ("fontColor", "#FFA817"), ("backgroundColor", "#0A0500"), ("saturation", "0.1"),
                ("contrast", "0.9"), ("bloom", "0.7"), ("burnIn", "0.55"), ("staticNoise", "0.12"), ("glowLine", "0.25"),
                ("rgbShift", "0")),
            Make("White phosphor",
                ("chroma", "0"), ("fontColor", "#DCE8FF"), ("backgroundColor", "#04060A"), ("saturation", "0.1"),
                ("contrast", "0.92"), ("bloom", "0.6"), ("burnIn", "0.45"), ("staticNoise", "0.15"), ("rgbShift", "0")),
            Make("Old color TV",
                ("chroma", "0.85"), ("contrast", "0.85"), ("rgbShift", "0.45"), ("jitter", "0.15"), ("horizontalSync", "0.15"),
                ("staticNoise", "0.25"), ("glowLine", "0.35"), ("flickering", "0.2"), ("bloom", "0.7"), ("burnIn", "0.45"),
                ("frameSize", "0.35"), ("margin", "0.3"), ("radius", "0.35"), ("ambientLight", "0.3"), ("frameShininess", "0.4"),
                ("rasterization", "subpixels")),
            Make("Pixelated",
                ("pixelFont", "1"), ("rasterization", "pixels"), ("fontScaling", "1.3"), ("bloom", "0.5"), ("rgbShift", "0"),
                ("staticNoise", "0.06")),
            Make(Clean,
                ("bloom", "0"), ("burnIn", "0"), ("staticNoise", "0"), ("glowLine", "0"), ("flickering", "0"), ("rgbShift", "0"),
                ("ambientLight", "0"), ("rasterization", "none")),
        };

        /// <summary>The profile with no effects, which -flat picks.</summary>
        public const string Clean = "Clean picture";

        /// <summary>The built-in profiles' names from when the program was in Swedish, so that
        /// command lines and XScreenSaver settings written then still find them.</summary>
        static readonly Dictionary<string, string> OldNames = new Dictionary<string, string>(StringComparer.CurrentCultureIgnoreCase)
        {
            ["Grön fosfor"] = "Green phosphor", ["Bärnsten"] = "Amber", ["Vit fosfor"] = "White phosphor",
            ["Gammal färg-tv"] = "Old color TV", ["Pixlig"] = "Pixelated", ["Ren bild"] = Clean,
        };

        /// <summary>Every profile: the built-in ones, then the user's.</summary>
        public static IEnumerable<Profile> All() => BuiltIns.Concat(Users());

        /// <summary>The profile with this name, the case not mattering, or null; a built-in one also by its old Swedish name.</summary>
        public static Profile Find(string name)
        {
            var all = All().ToList();
            return all.FirstOrDefault(p => string.Equals(p.Name, name, StringComparison.CurrentCultureIgnoreCase))
                ?? (name != null && OldNames.TryGetValue(name, out string now) ? BuiltIns.First(p => p.Name == now) : null);
        }

        const string UserPath = "profiles";

        public static List<Profile> Users()
        {
            var list = new List<Profile>();
            try
            {
                foreach (string name in Platform.Store.Children(UserPath).OrderBy(n => n, StringComparer.CurrentCultureIgnoreCase))
                {
                    var p = new Profile { Name = name };
                    foreach (var kv in Platform.Store.Read(UserPath + "/" + name) ?? new Dictionary<string, string>()) p.Settings[kv.Key] = kv.Value;
                    list.Add(p);
                }
            }
            catch (Exception e)
            {
                Log.Write("profiles: " + e.Message);
            }
            return list;
        }

        public void SaveAsUser() => Platform.Store.Write(UserPath + "/" + Name, Settings);

        public static void RemoveUser(string name) => Platform.Store.Delete(UserPath + "/" + name);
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
            return Json.Write(o);
        }

        /// <summary>A profile from a file written by <see cref="ToJson"/>; throws with a message for the user if it is not one.</summary>
        public static Profile FromJson(string json)
        {
            Dictionary<string, object> o;
            try
            {
                o = Json.Parse(json) as Dictionary<string, object>;
            }
            catch (Exception)
            {
                throw new FormatException("The file is not a profile.");
            }
            if (o == null || !(o.TryGetValue("format", out object f) && (f as string) == Format)
                || !(o.TryGetValue("settings", out object s) && s is Dictionary<string, object> settings))
            {
                throw new FormatException("The file is not a profile.");
            }
            var p = new Profile { Name = o.TryGetValue("name", out object n) && n is string name && name.Trim().Length > 0 ? name.Trim() : "Imported" };
            foreach (var kv in settings)
            {
                if (kv.Value != null) p.Settings[kv.Key] = Convert.ToString(kv.Value, CultureInfo.InvariantCulture);
            }
            return p;
        }
    }
}
