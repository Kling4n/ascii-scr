// ASCII-skärmsläckare: animations drawn in characters, on a picture tube, as a Windows screen saver.
//
//   AsciiSS.scr /s               the screen saver, an animation on each display
//   AsciiSS.scr /p <hwnd>        the preview in the Screen Saver Settings dialog
//   AsciiSS.scr /c[:<hwnd>]      the settings panel (also with no arguments); /page Effekter opens it on a page
//
// and, to look at it outside the screen saver settings:
//
//   AsciiSS.exe /window [1280x800] [/snap out.png seconds] [/silent]
//   AsciiSS.exe /window [1280x800] /record folder from seconds   every frame as a PNG, on an even clock
//   AsciiSS.exe /frame out.png [1920x1080] [seconds]     drawn on the CPU, without the tube's effects
//   AsciiSS.exe /text [seconds]                          a frame as plain text
//   AsciiSS.exe /list                                    every setting and what it can be
//
// where each of the last four also takes, over the saved settings:
//
//   /anim shadertoy              the animation (or random, or cycle)
//   /profile "Grön fosfor"       a picture-tube profile
//   /flat                        the picture tube without its effects
//   /set tube.bloom=0.8          any setting, as /list shows them; again for more
//   /seed 42                     the same scene each time
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Globalization;
using System.Linq;
using System.Windows.Forms;

namespace AsciiSS
{
    static class Program
    {
        public const string Title = "ASCII-skärmsläckare";

        [STAThread]
        static int Main(string[] args)
        {
            string mode = "c";
            string value = null;
            if (args.Length > 0)
            {
                string a = args[0].Trim();
                if (a.StartsWith("/") || a.StartsWith("-")) a = a.Substring(1);
                int colon = a.IndexOf(':');
                if (colon >= 0)
                {
                    value = a.Substring(colon + 1);
                    a = a.Substring(0, colon);
                }
                mode = a.ToLowerInvariant();
                if (value == null && args.Length > 1) value = args[1];
            }

            try
            {
                switch (mode)
                {
                    case "s": return Saver(args);
                    case "p": return Preview(value);
                    case "window": return Demo(args);
                    case "frame": return Frame(args);
                    case "text": return Text(args);
                    case "list": return List(args);
                    default: return Configure(mode == "c" ? value : null, args);
                }
            }
            catch (ArgumentException e)
            {
                Console.Error.WriteLine(e.Message);
                return 2;
            }
            catch (Exception e)
            {
                Log.Write("fatal: " + e);
                Console.Error.WriteLine(e);
                return 1;
            }
        }

        static IntPtr ParseHwnd(string s)
        {
            if (string.IsNullOrEmpty(s)) return IntPtr.Zero;
            return long.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long v) ? new IntPtr(v) : IntPtr.Zero;
        }

        /// <summary>The screen saver goes: each animation tidies up (the music fades), then the program ends.</summary>
        static void Leave()
        {
            foreach (var a in Animation.All)
            {
                try
                {
                    a.Leaving();
                }
                catch (Exception e)
                {
                    Log.Write(a.Id + " leaving: " + e.Message);
                }
            }
            Application.ExitThread();
        }

        static int Saver(string[] args)
        {
            Native.BeDpiAware(perMonitor: true);
            Native.timeBeginPeriod(1);
            var config = Config.Load();
            var windows = Screen.AllScreens
                .OrderByDescending(s => s.Primary)
                .Select(s => SaverWindow.ForScreen(s.Bounds, config))
                .ToList();
            Native.ShowCursor(false);
            foreach (var w in windows) w.View.Start();
            if (windows.Count > 0)
            {
                Native.SetForegroundWindow(windows[0].Handle);
                Native.SetFocus(windows[0].Handle);
            }
            SaverWindow.Leaving = Leave;
            Application.Run();
            Native.timeEndPeriod(1);
            return 0;
        }

        static int Preview(string hwnd)
        {
            IntPtr parent = ParseHwnd(hwnd);
            if (parent == IntPtr.Zero || !Native.IsWindow(parent)) return 1;
            Native.BeDpiAware(perMonitor: true);
            var window = SaverWindow.ForPreview(parent, Config.Load());
            window.View.Start();
            SaverWindow.Leaving = Leave;
            // the dialog may go away without telling the window inside it
            var watch = new Timer { Interval = 500 };
            watch.Tick += (s, e) =>
            {
                if (!window.ParentAlive) SaverWindow.Dismiss();
            };
            watch.Start();
            Application.Run();
            return 0;
        }

        static int Configure(string hwnd, string[] args)
        {
            Native.BeDpiAware(perMonitor: false);
            Native.timeBeginPeriod(1);
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (var form = new ConfigForm())
            {
                // /c /page Effekter opens it on a page
                string page = After(args, "page");
                if (page != null) form.Open(page);
                IntPtr parent = ParseHwnd(hwnd);
                if (parent != IntPtr.Zero && Native.IsWindow(parent))
                {
                    form.StartPosition = FormStartPosition.CenterParent;
                    form.ShowDialog(new Owner(parent));
                }
                else
                {
                    form.ShowDialog();
                }
            }
            foreach (var a in Animation.All) a.Leaving();
            Native.timeEndPeriod(1);
            return 0;
        }

        sealed class Owner : IWin32Window
        {
            public Owner(IntPtr h) { Handle = h; }
            public IntPtr Handle { get; }
        }

        // the command line

        static bool Is(string arg, string flag) => string.Equals(arg.TrimStart('/', '-'), flag, StringComparison.OrdinalIgnoreCase)
                                                   && (arg.StartsWith("/") || arg.StartsWith("-"));

        static bool Has(string[] args, string flag) => args.Any(a => Is(a, flag));

        static string After(string[] args, string flag, int n = 1)
        {
            for (int i = 0; i + n < args.Length; i++)
            {
                if (Is(args[i], flag)) return args[i + n];
            }
            return null;
        }

        /// <summary>How many words follow each flag that takes some.</summary>
        static readonly Dictionary<string, int> Takes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["anim"] = 1, ["profile"] = 1, ["set"] = 1, ["seed"] = 1, ["snap"] = 2, ["record"] = 3,
        };

        /// <summary>The words that are not flags or what follows them, the first (the mode) left out.</summary>
        static List<string> Positional(string[] args)
        {
            var list = new List<string>();
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("/") || a.StartsWith("-"))
                {
                    if (Takes.TryGetValue(a.TrimStart('/', '-'), out int n)) i += n;
                    continue;
                }
                list.Add(a);
            }
            return list;
        }

        static Size? ParseSize(string s)
        {
            if (s == null) return null;
            var p = s.ToLowerInvariant().Split('x');
            if (p.Length == 2 && int.TryParse(p[0], out int w) && int.TryParse(p[1], out int h) && w >= 16 && h >= 16) return new Size(w, h);
            return null;
        }

        static ulong Seed(string[] args, ulong otherwise) =>
            ulong.TryParse(After(args, "seed"), NumberStyles.Integer, CultureInfo.InvariantCulture, out ulong s) && s != 0 ? s : otherwise;

        /// <summary>The saved settings with what the command line says over them.</summary>
        static Config Settings(string[] args)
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
                string s = args[i + 1];
                int dot = s.IndexOf('.'), eq = s.IndexOf('=');
                if (dot <= 0 || eq < dot) throw new ArgumentException("/set wants section.key=value, as /list shows them, not \"" + s + "\"");
                Values v = c.Find(s.Substring(0, dot)) ?? throw new ArgumentException("no section \"" + s.Substring(0, dot) + "\"; see /list");
                string key = s.Substring(dot + 1, eq - dot - 1);
                if (v.Section.Find(key) == null) throw new ArgumentException("no setting \"" + s.Substring(0, eq) + "\"; see /list");
                if (!v.TrySet(key, s.Substring(eq + 1))) throw new ArgumentException("\"" + s.Substring(eq + 1) + "\" is not a value of " + s.Substring(0, eq) + "; see /list");
            }
            return c;
        }

        /// <summary>The animation the settings ask for; the first one for random or cycle.</summary>
        static Animation Chosen(Config c) => Animation.Find(c.General.Text("animation")) ?? Animation.All[0];

        static int Demo(string[] args)
        {
            Native.AttachConsole(-1);
            Native.BeDpiAware(perMonitor: true);
            Native.timeBeginPeriod(1);
            var config = Settings(args);
            Size size = Positional(args).Select(ParseSize).FirstOrDefault(s => s != null) ?? new Size(1280, 800);
            var window = SaverWindow.ForDemo(size, config);
            window.View.Seed = Seed(args, 0);
            window.View.Live = !Has(args, "silent");
            string snap = After(args, "snap");
            if (snap != null)
            {
                window.View.Live = false;
                window.View.SnapPath = System.IO.Path.GetFullPath(snap);
                if (double.TryParse(After(args, "snap", 2), NumberStyles.Float, CultureInfo.InvariantCulture, out double t)) window.View.SnapAfter = t;
            }
            string record = After(args, "record");
            if (record != null)
            {
                window.View.Live = false;
                window.View.RecordPath = System.IO.Path.GetFullPath(record);
                System.IO.Directory.CreateDirectory(window.View.RecordPath);
                if (double.TryParse(After(args, "record", 2), NumberStyles.Float, CultureInfo.InvariantCulture, out double from)) window.View.RecordFrom = from;
                if (double.TryParse(After(args, "record", 3), NumberStyles.Float, CultureInfo.InvariantCulture, out double length)) window.View.RecordFor = length;
            }
            if (snap != null || record != null)
            {
                window.View.Snapped = path =>
                {
                    Console.Error.WriteLine("wrote " + path + ": " + window.View.Showing + ", " + window.View.RendererName);
                    Native.PostMessage(window.Handle, Native.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
                };
            }
            window.View.Start();
            Native.SetForegroundWindow(window.Handle);
            SaverWindow.Leaving = Leave;
            Application.Run();
            Native.timeEndPeriod(1);
            return 0;
        }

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
        static int Frame(string[] args)
        {
            Native.AttachConsole(-1);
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
            SoftwareRenderer.SavePng(pixels, size.Width, size.Height, path);
            Console.Error.WriteLine($"{anim.Name}: grid {layout.Cols}x{layout.Rows}, cell {layout.CellW}x{layout.CellH} px, font {atlas.FontName}, {scene.CharCount} chars");
            Console.Error.WriteLine($"scene: {msPerFrame:0.00} ms per frame, CPU drawing {drawMs:0.0} ms");
            Console.Error.WriteLine($"wrote {path} (t={seconds})");
            return 0;
        }

        static int Text(string[] args)
        {
            Native.AttachConsole(-1);
            var c = Settings(args);
            var rest = Positional(args);
            float seconds = rest.Count > 0 && float.TryParse(rest[0], NumberStyles.Float, CultureInfo.InvariantCulture, out float s) ? s : 8;
            var (_, scene, _, _) = Run(c, new Size(2560, 1440), seconds, Seed(args, 7));
            Console.Out.Write(scene.Text());
            Console.Out.Flush();
            return 0;
        }

        /// <summary>Every setting, as /set takes it, with its value now and what it can be.</summary>
        static int List(string[] args)
        {
            Native.AttachConsole(-1);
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
