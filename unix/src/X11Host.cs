// The screen saver on Linux, in one of three places:
//
//   asciiss                         full screen, until a key, a click or the mouse moves
//   asciiss -window [1280x720]      in a window; Esc or q closes it
//   asciiss -root, -window-id ID    in a window someone else made: XScreenSaver's (which
//                                   also says so in $XSCREENSAVER_WINDOW), or the root window
//
// With -window, -snap out.png 5 and -record folder from seconds write what is drawn,
// as on Windows.
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AsciiSS
{
    static unsafe class X11Host
    {
        static volatile bool stop;

        public static int Run(string[] args)
        {
            var config = CommandLine.Settings(args);
            using var term = PosixSignalRegistration.Create(PosixSignal.SIGTERM, c => { c.Cancel = true; stop = true; });
            using var hup = PosixSignalRegistration.Create(PosixSignal.SIGINT, c => { c.Cancel = true; stop = true; });

            IntPtr display = X.Open();
            if (display == IntPtr.Zero)
            {
                Console.Error.WriteLine("asciiss: no X display (DISPLAY is " + (Environment.GetEnvironmentVariable("DISPLAY") ?? "not set") + ")");
                return 1;
            }
            X.Quiet();
            int screen = X.XDefaultScreen(display);

            // whose window
            IntPtr foreign = IntPtr.Zero;
            string env = Environment.GetEnvironmentVariable("XSCREENSAVER_WINDOW");
            string given = CommandLine.After(args, "window-id") ?? env;
            if (given != null) foreign = ParseId(given);
            else if (CommandLine.Has(args, "root")) foreign = X.XRootWindow(display, screen);
            if (given != null && foreign == IntPtr.Zero)
            {
                Console.Error.WriteLine("asciiss: not a window id: " + given);
                return 2;
            }
            bool windowed = foreign == IntPtr.Zero && CommandLine.Has(args, "window");
            bool saver = foreign == IntPtr.Zero && !windowed;

            IntPtr window, ctx;
            bool core;
            if (foreign != IntPtr.Zero)
            {
                window = foreign;
                ctx = OnForeign(display, screen, window, out core);
            }
            else
            {
                var size = CommandLine.Positional(args).Select(CommandLine.ParseSize).FirstOrDefault(s => s != null);
                int w = saver ? X.XDisplayWidth(display, screen) : size?.Width ?? 1280;
                int h = saver ? X.XDisplayHeight(display, screen) : size?.Height ?? 720;
                window = OwnWindow(display, screen, w, h, saver, out ctx, out core);
            }
            if (ctx == IntPtr.Zero)
            {
                Console.Error.WriteLine("asciiss: no OpenGL context from GLX");
                return 1;
            }
            Glx.SwapInterval(display, window, 1);

            var gl = GlRenderer.Create(new GlApi(Glx.Proc, core), out string why);
            if (gl == null)
            {
                Console.Error.WriteLine("asciiss: OpenGL will not draw: " + why);
                return 1;
            }
            var engine = new Engine(config, gl)
            {
                Live = !CommandLine.Has(args, "silent") && foreign == IntPtr.Zero,
                Seed = CommandLine.Seed(args, 0),
            };
            string snap = CommandLine.After(args, "snap"), record = CommandLine.After(args, "record");
            if (snap != null)
            {
                engine.Live = false;
                engine.SnapPath = Path.GetFullPath(snap);
                engine.SnapAfter = CommandLine.Number(CommandLine.After(args, "snap", 2), 5);
            }
            if (record != null)
            {
                engine.Live = false;
                engine.RecordPath = Path.GetFullPath(record);
                Directory.CreateDirectory(engine.RecordPath);
                engine.RecordFrom = CommandLine.Number(CommandLine.After(args, "record", 2), 2);
                engine.RecordFor = CommandLine.Number(CommandLine.After(args, "record", 3), 5);
            }
            if (snap != null || record != null)
            {
                engine.Snapped = path =>
                {
                    Console.Error.WriteLine("wrote " + path + ": " + engine.Showing + ", " + engine.RendererName);
                    stop = true;
                };
            }

            byte escape = X.XKeysymToKeycode(display, 0xff1b), q = X.XKeysymToKeycode(display, 0x71);
            IntPtr deleteWindow = X.Atom(display, "WM_DELETE_WINDOW");
            byte* ev = stackalloc byte[256];
            bool pointerKnown = false;
            int px = 0, py = 0;
            try
            {
                while (!stop)
                {
                    while (X.XPending(display) > 0)
                    {
                        X.XNextEvent(display, ev);
                        int type = *(int*)ev;
                        if (foreign != IntPtr.Zero) continue;
                        switch (type)
                        {
                            case X.KeyPress:
                                byte key = (byte)*(uint*)(ev + 84);
                                if (saver || key == escape || key == q) stop = true;
                                break;
                            case X.ButtonPress:
                                if (saver) stop = true;
                                break;
                            case X.MotionNotify:
                                int mx = *(int*)(ev + 72), my = *(int*)(ev + 76);
                                if (!pointerKnown)
                                {
                                    pointerKnown = true;
                                    px = mx;
                                    py = my;
                                }
                                else if (saver && Math.Abs(mx - px) + Math.Abs(my - py) > 12)
                                {
                                    stop = true;
                                }
                                break;
                            case X.ClientMessage:
                                if (*(IntPtr*)(ev + 56) == deleteWindow) stop = true;
                                break;
                        }
                    }
                    if (stop) break;
                    if (!X.Size(display, window, out int ww, out int wh, out _, out _))
                    {
                        // the window is gone
                        break;
                    }
                    if (!engine.Frame(ww, wh))
                    {
                        Thread.Sleep(50);
                        continue;
                    }
                    Glx.glXSwapBuffers(display, window);
                    double wait = engine.Wait();
                    if (wait > 0.001) Thread.Sleep((int)(wait * 1000));
                }
            }
            finally
            {
                engine.Dispose();
                foreach (var a in Animation.All) a.Leaving();
                gl.Dispose();
                Glx.glXMakeContextCurrent(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                Glx.glXDestroyContext(display, ctx);
                if (foreign == IntPtr.Zero) X.XDestroyWindow(display, window);
                X.XCloseDisplay(display);
            }
            return 0;
        }

        static IntPtr ParseId(string s)
        {
            s = s.Trim();
            ulong id;
            bool ok = s.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? ulong.TryParse(s.Substring(2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out id)
                : ulong.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out id);
            return ok ? (IntPtr)(long)id : IntPtr.Zero;
        }

        /// <summary>A context on someone else's window: with a configuration of the window's own visual,
        /// which XScreenSaver chose to be one OpenGL can draw on.</summary>
        static IntPtr OnForeign(IntPtr display, int screen, IntPtr window, out bool core)
        {
            core = false;
            if (!X.Size(display, window, out _, out _, out IntPtr visual, out _)) return IntPtr.Zero;
            ulong id = X.XVisualIDFromVisual(visual);
            var configs = Glx.Configs(display, screen, true);
            IntPtr config = configs.FirstOrDefault(c => Glx.VisualId(display, c) == id);
            if (config == IntPtr.Zero)
            {
                Log.Write("no double-buffered GLX configuration for the window's visual 0x" + id.ToString("x"));
                return IntPtr.Zero;
            }
            IntPtr ctx = Glx.Context(display, config, out core);
            if (ctx == IntPtr.Zero || Glx.glXMakeContextCurrent(display, window, window, ctx) == 0) return IntPtr.Zero;
            return ctx;
        }

        /// <summary>A window of our own with a visual OpenGL can draw on, full screen or not.</summary>
        static IntPtr OwnWindow(IntPtr display, int screen, int w, int h, bool fullScreen, out IntPtr ctx, out bool core)
        {
            ctx = IntPtr.Zero;
            core = false;
            var configs = Glx.Configs(display, screen, true);
            if (configs.Length == 0) return IntPtr.Zero;
            IntPtr config = configs[0];
            IntPtr visual = Glx.Visual(display, config, out int depth);
            IntPtr root = X.XRootWindow(display, screen);

            byte* a = stackalloc byte[112];
            for (int i = 0; i < 112; i++) a[i] = 0;
            *(IntPtr*)(a + 96) = X.XCreateColormap(display, root, visual, 0);      // colormap
            *(long*)(a + 72) = X.KeyPressMask | X.ButtonPressMask | X.PointerMotionMask | X.StructureNotifyMask;   // event_mask
            IntPtr window = X.XCreateWindow(display, root, 0, 0, (uint)w, (uint)h, 0, depth, X.InputOutput, visual,
                                            X.CWBackPixel | X.CWBorderPixel | X.CWColormap | X.CWEventMask, a);
            X.Title(display, window, "ASCII screen saver");
            IntPtr del = X.Atom(display, "WM_DELETE_WINDOW");
            X.XSetWMProtocols(display, window, &del, 1);
            if (fullScreen)
            {
                IntPtr state = X.Atom(display, "_NET_WM_STATE_FULLSCREEN");
                X.XChangeProperty(display, window, X.Atom(display, "_NET_WM_STATE"), (IntPtr)4 /* XA_ATOM */, 32, 0, (byte*)&state, 1);
                // no pointer over the picture
                byte blank = 0;
                IntPtr pix = X.XCreateBitmapFromData(display, window, &blank, 1, 1);
                byte* colour = stackalloc byte[16];
                for (int i = 0; i < 16; i++) colour[i] = 0;
                X.XDefineCursor(display, window, X.XCreatePixmapCursor(display, pix, pix, colour, colour, 0, 0));
                X.XFreePixmap(display, pix);
            }
            X.XMapRaised(display, window);
            X.XSync(display, 0);

            ctx = Glx.Context(display, config, out core);
            if (ctx == IntPtr.Zero || Glx.glXMakeContextCurrent(display, window, window, ctx) == 0) ctx = IntPtr.Zero;
            return window;
        }
    }
}
