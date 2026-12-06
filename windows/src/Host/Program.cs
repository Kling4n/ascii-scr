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
            WindowsPlatform.Install();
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
                string page = CommandLine.After(args, "page");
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

        // the command line: what is the same everywhere is in core/Host/CommandLine.cs

        static int Demo(string[] args)
        {
            Native.AttachConsole(-1);
            Native.BeDpiAware(perMonitor: true);
            Native.timeBeginPeriod(1);
            var config = CommandLine.Settings(args);
            Size size = CommandLine.Positional(args).Select(CommandLine.ParseSize).FirstOrDefault(s => s != null) ?? new Size(1280, 800);
            var window = SaverWindow.ForDemo(size, config);
            window.View.Seed = CommandLine.Seed(args, 0);
            window.View.Live = !CommandLine.Has(args, "silent");
            string snap = CommandLine.After(args, "snap");
            if (snap != null)
            {
                window.View.Live = false;
                window.View.SnapPath = System.IO.Path.GetFullPath(snap);
                if (double.TryParse(CommandLine.After(args, "snap", 2), NumberStyles.Float, CultureInfo.InvariantCulture, out double t)) window.View.SnapAfter = t;
            }
            string record = CommandLine.After(args, "record");
            if (record != null)
            {
                window.View.Live = false;
                window.View.RecordPath = System.IO.Path.GetFullPath(record);
                System.IO.Directory.CreateDirectory(window.View.RecordPath);
                if (double.TryParse(CommandLine.After(args, "record", 2), NumberStyles.Float, CultureInfo.InvariantCulture, out double from)) window.View.RecordFrom = from;
                if (double.TryParse(CommandLine.After(args, "record", 3), NumberStyles.Float, CultureInfo.InvariantCulture, out double length)) window.View.RecordFor = length;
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

        static int Frame(string[] args)
        {
            Native.AttachConsole(-1);
            return CommandLine.Frame(args);
        }

        static int Text(string[] args)
        {
            Native.AttachConsole(-1);
            return CommandLine.Text(args);
        }

        static int List(string[] args)
        {
            Native.AttachConsole(-1);
            return CommandLine.List(args);
        }    }
}
