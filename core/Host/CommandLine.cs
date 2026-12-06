// The parts of the command line that are the same everywhere: the settings with what
// the command line says over them, and the modes that need no window.
//
//   frame out.png [1920x1080] [seconds]     drawn on the CPU, without the tube's effects
//   text [seconds]                          a frame as plain text
//   list                                    every setting and what it can be
//
// each of them, and the window, also taking over the saved settings:
//
//   anim shadertoy              the animation (or random, or cycle)
//   profile "Grön fosfor"       a picture-tube profile
//   flat                        the picture tube without its effects
//   set tube.bloom=0.8          any setting, as list shows them; again for more
//   seed 42                     the same scene each time
//
// On Windows the flags start with / or -, elsewhere with - or --.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;

namespace AsciiSS
{
    public static class CommandLine
    {
        /// <summary>Whether a flag may start with a slash, as on Windows; elsewhere that is a path.</summary>
        public static bool Slash = Environment.OSVersion.Platform == PlatformID.Win32NT;

        static bool Flag(string arg) => (Slash && arg.StartsWith("/")) || (arg.StartsWith("-") && arg.Length > 1 && !char.IsDigit(arg[1]));

        public static bool Is(string arg, string flag) => Flag(arg) && string.Equals(arg.TrimStart('/', '-'), flag, StringComparison.OrdinalIgnoreCase);

        public static bool Has(string[] args, string flag) => args.Any(a => Is(a, flag));

        public static string After(string[] args, string flag, int n = 1)
        {
            for (int i = 0; i + n < args.Length; i++)
            {
                if (Is(args[i], flag)) return args[i + n];
            }
            return null;
        }

        /// <summary>How many words follow each flag that takes some.</summary>
        public static readonly Dictionary<string, int> Takes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["anim"] = 1, ["profile"] = 1, ["set"] = 1, ["seed"] = 1, ["snap"] = 2, ["record"] = 3,
            ["window-id"] = 1, ["config"] = 1, ["page"] = 1,
        };

        /// <summary>The words that are not flags or what follows them, the first (the mode) left out.</summary>
        public static List<string> Positional(string[] args)
        {
            var list = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if (Flag(a))
                {
                    if (Takes.TryGetValue(a.TrimStart('/', '-'), out int n)) i += n;
                    continue;
                }
                list.Add(a);
            }
            return list;
        }

        public static Size? ParseSize(string s)
        {
            if (s == null) return null;
            var p = s.ToLowerInvariant().Split('x');
            if (p.Length == 2 && int.TryParse(p[0], out int w) && int.TryParse(p[1], out int h) && w >= 16 && h >= 16) return new Size(w, h);
            return null;
        }

        public static ulong Seed(string[] args, ulong otherwise) =>
            ulong.TryParse(After(args, "seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong s) && s != 0 ? s : otherwise;

        public static double Number(string text, double otherwise) =>
            double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : otherwise;

        /// <summary>The saved settings with what the command line says over them.</summary>
        public static Config Settings(string[] args)
        {
            var c = Config.Load();
            string anim = After(args, "anim");
            if (anim != null && !c.General.TrySet("animation", anim))
            {
                throw new ArgumentException("no animation \"" + anim + "\"; there are "
                    + string.Join(", ", Animation.All.Select(a => a.Id)) + ", " + Config.Random + " and " + Config.Cycle);
            }
            string profile = After(args, "profile");
            if (profile != null)
            {
                var p = Profile.BuiltIns.Concat(Profile.Users())
                    .FirstOrDefault(x => string.Equals(x.Name, profile, StringComparison.CurrentCultureIgnoreCase))
                    ?? throw new ArgumentException("no profile \"" + profile + "\"; there are "
                        + string.Join(", ", Profile.BuiltIns.Concat(Profile.Users()).Select(x => "\"" + x.Name + "\"")));
                p.ApplyTo(c.Tube);
            }
            if (Has(args, "flat")) Profile.BuiltIns.First(p => p.Name == "Ren bild").ApplyTo(c.Tube);
            for (int i = 0; i + 1 < args.Length; i++)
            {
                if (!Is(args[i], "set")) continue;
                Set(c, args[i + 1]);
            }
            return c;
        }

        /// <summary>One setting from text such as tube.bloom=0.8.</summary>
        public static void Set(Config c, string s)
        {
            int dot = s.IndexOf('.'), eq = s.IndexOf('=');
            if (dot <= 0 || eq < dot) throw new ArgumentException("set wants section.key=value, as list shows them, not \"" + s + "\"");
            Values v = c.Find(s.Substring(0, dot)) ?? throw new ArgumentException("no section \"" + s.Substring(0, dot) + "\"; see list");
            string key = s.Substring(dot + 1, eq - dot - 1);
            if (v.Section.Find(key) == null) throw new ArgumentException("no setting \"" + s.Substring(0, eq) + "\"; see list");
            if (!v.TrySet(key, s.Substring(eq + 1))) throw new ArgumentException("\"" + s.Substring(eq + 1) + "\" is not a value of " + s.Substring(0, eq) + "; see list");
        }

        /// <summary>The animation the settings ask for; the first one for random or cycle.</summary>
        static Animation Chosen(Config c) => Animation.Find(c.General.Text("animation")) ?? Animation.All[0];

        /// <summary>A scene of the chosen animation on a grid for a screen of this size, run for some seconds.</summary>
        static (Animation, IScene, GridLayout, double) Run(Config c, Size size, float seconds, ulong seed)
        {
            var anim = Chosen(c);
            var look = c.Look;
            var layout = new GridLayout();
            layout.Update(size.Width, size.Height, anim.MinCols, anim.MinRows, look.FontScaling, look.FontWidth, look.LineSpacing);
            var values = c.Of(anim);
            var scene = anim.Create(layout.Cols, layout.Rows, layout.CellAspect, seed, values);
            var watch = Stopwatch.StartNew();
            int frames = 0;
            for (float now = 0; now < seconds; now += 1f / 30)
            {
                scene.Apply(values, false);
                scene.Advance(1f / 30);
                scene.Render();
                frames++;
            }
            return (anim, scene, layout, frames > 0 ? watch.Elapsed.TotalMilliseconds / frames : 0);
        }

        /// <summary>A frame drawn on the CPU and written to a PNG.</summary>
        public static int Frame(string[] args)
        {
            var c = Settings(args);
            var rest = Positional(args);
            string path = rest.FirstOrDefault(a => a.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) ?? "frame.png";
            Size size = rest.Select(ParseSize).FirstOrDefault(s => s != null) ?? new Size(1920, 1080);
            var numbers = rest.Where(a => ParseSize(a) == null && a != path).ToList();
            float seconds = numbers.Count > 0 ? float.Parse(numbers[0], CultureInfo.InvariantCulture) : 8;

            var (anim, scene, layout, msPerFrame) = Run(c, size, seconds, Seed(args, 7));
            var atlas = GlyphAtlas.For(layout, c.Look, null);
            var pixels = new int[size.Width * size.Height];
            var sw = Stopwatch.StartNew();
            new SoftwareRenderer().Render(scene, anim.Backdrop, c.Look, layout, atlas, pixels);
            double drawMs = sw.Elapsed.TotalMilliseconds;
            Platform.SavePng(pixels, size.Width, size.Height, path);
            (scene as IDisposable)?.Dispose();
            Console.Error.WriteLine($"{anim.Name}: grid {layout.Cols}x{layout.Rows}, cell {layout.CellW}x{layout.CellH} px, font {atlas.FontName}, {scene.CharCount} chars");
            Console.Error.WriteLine($"scene: {msPerFrame:0.00} ms per frame, CPU drawing {drawMs:0.0} ms");
            Console.Error.WriteLine($"wrote {path} (t={seconds})");
            return 0;
        }

        public static int Text(string[] args)
        {
            var c = Settings(args);
            var rest = Positional(args);
            float seconds = rest.Count > 0 && float.TryParse(rest[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float s) ? s : 8;
            var (_, scene, _, _) = Run(c, new Size(2560, 1440), seconds, Seed(args, 7));
            Console.Out.Write(scene.Text());
            Console.Out.Flush();
            (scene as IDisposable)?.Dispose();
            return 0;
        }

        /// <summary>Every setting, as set takes it, with its value now and what it can be.</summary>
        public static int List(string[] args)
        {
            var c = Settings(args);
            var o = Console.Out;
            foreach (var v in c.All)
            {
                o.WriteLine();
                o.WriteLine($"{v.Section.Id}  ({v.Section.Name})");
                foreach (var opt in v.Section.Options)
                {
                    string can;
                    switch (opt)
                    {
                        case Slider sl: can = sl.Min.ToString(CultureInfo.InvariantCulture) + " ... " + sl.Max.ToString(CultureInfo.InvariantCulture); break;
                        case Toggle _: can = "0 or 1"; break;
                        case Choice ch: can = string.Join(" | ", ch.Items.Select(i => i.Key)); break;
                        case ColorOption _: can = "#RRGGBB"; break;
                        case FontOption _: can = "a monospaced font"; break;
                        default: can = ""; break;
                    }
                    o.WriteLine($"  {v.Section.Id}.{opt.Key} = {opt.Write(v.Get(opt.Key))}".PadRight(40) + $"{can}".PadRight(40) + opt.Label);
                }
            }
            o.WriteLine();
            o.WriteLine("profiles: " + string.Join(", ", Profile.BuiltIns.Concat(Profile.Users()).Select(p => "\"" + p.Name + "\"")));
            o.Flush();
            return 0;
        }
    }
}
