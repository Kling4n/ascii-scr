// Xlib and GLX, as much as a full-screen window or an XScreenSaver hack needs: a window
// of our own or someone else's, a core-profile OpenGL context on it, and the few events
// that end the screen saver. Plain calls with plain types, so that it compiles ahead of
// time without any marshalling.
using System;
using System.Runtime.InteropServices;
using System.Text;

namespace AsciiSS
{
    static unsafe class X
    {
        const string Lib = "libX11.so.6";

        [DllImport(Lib)] public static extern IntPtr XOpenDisplay(byte* name);
        [DllImport(Lib)] public static extern int XCloseDisplay(IntPtr display);
        [DllImport(Lib)] public static extern int XDefaultScreen(IntPtr display);
        [DllImport(Lib)] public static extern IntPtr XRootWindow(IntPtr display, int screen);
        [DllImport(Lib)] public static extern int XDisplayWidth(IntPtr display, int screen);
        [DllImport(Lib)] public static extern int XDisplayHeight(IntPtr display, int screen);
        [DllImport(Lib)] public static extern IntPtr XCreateColormap(IntPtr display, IntPtr window, IntPtr visual, int alloc);
        [DllImport(Lib)] public static extern IntPtr XCreateWindow(IntPtr display, IntPtr parent, int x, int y, uint w, uint h, uint border,
                                                                  int depth, uint klass, IntPtr visual, ulong mask, byte* attributes);
        [DllImport(Lib)] public static extern int XMapRaised(IntPtr display, IntPtr window);
        [DllImport(Lib)] public static extern int XDestroyWindow(IntPtr display, IntPtr window);
        [DllImport(Lib)] public static extern int XStoreName(IntPtr display, IntPtr window, byte* name);
        [DllImport(Lib)] public static extern IntPtr XInternAtom(IntPtr display, byte* name, int onlyIfExists);
        [DllImport(Lib)] public static extern int XChangeProperty(IntPtr display, IntPtr window, IntPtr property, IntPtr type, int format, int mode, byte* data, int count);
        [DllImport(Lib)] public static extern int XSetWMProtocols(IntPtr display, IntPtr window, IntPtr* protocols, int count);
        [DllImport(Lib)] public static extern int XSelectInput(IntPtr display, IntPtr window, long mask);
        [DllImport(Lib)] public static extern int XPending(IntPtr display);
        [DllImport(Lib)] public static extern int XNextEvent(IntPtr display, byte* ev);
        [DllImport(Lib)] public static extern int XGetWindowAttributes(IntPtr display, IntPtr window, byte* attributes);
        [DllImport(Lib)] public static extern ulong XVisualIDFromVisual(IntPtr visual);
        [DllImport(Lib)] public static extern int XFree(void* data);
        [DllImport(Lib)] public static extern int XFlush(IntPtr display);
        [DllImport(Lib)] public static extern int XSync(IntPtr display, int discard);
        [DllImport(Lib)] public static extern byte XKeysymToKeycode(IntPtr display, ulong keysym);
        [DllImport(Lib)] public static extern IntPtr XCreateBitmapFromData(IntPtr display, IntPtr drawable, byte* data, uint w, uint h);
        [DllImport(Lib)] public static extern IntPtr XCreatePixmapCursor(IntPtr display, IntPtr source, IntPtr mask, byte* fg, byte* bg, uint x, uint y);
        [DllImport(Lib)] public static extern int XDefineCursor(IntPtr display, IntPtr window, IntPtr cursor);
        [DllImport(Lib)] public static extern int XFreePixmap(IntPtr display, IntPtr pixmap);
        [DllImport(Lib)] public static extern IntPtr XSetErrorHandler(IntPtr handler);

        // events
        public const int KeyPress = 2, ButtonPress = 4, MotionNotify = 6, ClientMessage = 33;
        public const long KeyPressMask = 1L << 0, ButtonPressMask = 1L << 2, PointerMotionMask = 1L << 6,
                          ExposureMask = 1L << 15, StructureNotifyMask = 1L << 17;
        // window attributes
        public const ulong CWBackPixel = 1 << 1, CWBorderPixel = 1 << 3, CWEventMask = 1 << 11, CWColormap = 1 << 13;
        public const uint InputOutput = 1;

        public static IntPtr Atom(IntPtr display, string name)
        {
            byte[] b = Encoding.ASCII.GetBytes(name + "\0");
            fixed (byte* p = b) return XInternAtom(display, p, 0);
        }

        public static IntPtr Open()
        {
            return XOpenDisplay(null);
        }

        public static void Title(IntPtr display, IntPtr window, string title)
        {
            byte[] b = Encoding.UTF8.GetBytes(title + "\0");
            fixed (byte* p = b) XStoreName(display, window, p);
            IntPtr utf8 = Atom(display, "UTF8_STRING");
            fixed (byte* p = b) XChangeProperty(display, window, Atom(display, "_NET_WM_NAME"), utf8, 8, 0, p, b.Length - 1);
        }

        /// <summary>The size of a window and its visual.</summary>
        public static bool Size(IntPtr display, IntPtr window, out int w, out int h, out IntPtr visual, out int depth)
        {
            byte* a = stackalloc byte[256];
            if (XGetWindowAttributes(display, window, a) == 0)
            {
                w = h = depth = 0;
                visual = IntPtr.Zero;
                return false;
            }
            w = *(int*)(a + 8);
            h = *(int*)(a + 12);
            depth = *(int*)(a + 20);
            visual = *(IntPtr*)(a + 24);
            return true;
        }

        /// <summary>Errors from the X server are written down rather than ending the program; an XScreenSaver
        /// window may go away at any moment.</summary>
        public static void Quiet()
        {
            XSetErrorHandler((IntPtr)(delegate* unmanaged<IntPtr, IntPtr, int>)&OnError);
        }

        [UnmanagedCallersOnly]
        static int OnError(IntPtr display, IntPtr ev)
        {
            // XErrorEvent: type, display, resourceid, serial, error_code (a byte at 32)
            Log.Write("X error " + *((byte*)ev + 32));
            return 0;
        }
    }

    static unsafe class Glx
    {
        const string Lib = "libGL.so.1";

        [DllImport(Lib)] public static extern int glXQueryVersion(IntPtr display, int* major, int* minor);
        [DllImport(Lib)] public static extern IntPtr* glXChooseFBConfig(IntPtr display, int screen, int* attributes, int* count);
        [DllImport(Lib)] public static extern int glXGetFBConfigAttrib(IntPtr display, IntPtr config, int attribute, int* value);
        [DllImport(Lib)] public static extern byte* glXGetVisualFromFBConfig(IntPtr display, IntPtr config);
        [DllImport(Lib)] public static extern IntPtr glXCreateNewContext(IntPtr display, IntPtr config, int renderType, IntPtr share, int direct);
        [DllImport(Lib)] public static extern int glXMakeContextCurrent(IntPtr display, IntPtr draw, IntPtr read, IntPtr context);
        [DllImport(Lib)] public static extern void glXSwapBuffers(IntPtr display, IntPtr drawable);
        [DllImport(Lib)] public static extern void glXDestroyContext(IntPtr display, IntPtr context);
        [DllImport(Lib)] public static extern IntPtr glXCreatePbuffer(IntPtr display, IntPtr config, int* attributes);
        [DllImport(Lib)] public static extern void glXDestroyPbuffer(IntPtr display, IntPtr pbuffer);
        [DllImport(Lib)] public static extern IntPtr glXGetProcAddressARB(byte* name);

        const int GLX_X_RENDERABLE = 0x8012, GLX_DRAWABLE_TYPE = 0x8010, GLX_RENDER_TYPE = 0x8011, GLX_X_VISUAL_TYPE = 0x22;
        const int GLX_RED_SIZE = 8, GLX_GREEN_SIZE = 9, GLX_BLUE_SIZE = 10, GLX_DOUBLEBUFFER = 5, GLX_VISUAL_ID = 0x800B;
        const int GLX_WINDOW_BIT = 1, GLX_PBUFFER_BIT = 4, GLX_RGBA_BIT = 1, GLX_TRUE_COLOR = 0x8002, GLX_RGBA_TYPE = 0x8014;
        const int GLX_PBUFFER_WIDTH = 0x8041, GLX_PBUFFER_HEIGHT = 0x8040;

        public static IntPtr Proc(string name)
        {
            byte[] b = Encoding.ASCII.GetBytes(name + "\0");
            fixed (byte* p = b) return glXGetProcAddressARB(p);
        }

        /// <summary>The frame-buffer configurations that can draw into windows (or pbuffers), double-buffered
        /// for windows, with 8 bits a colour.</summary>
        public static IntPtr[] Configs(IntPtr display, int screen, bool window)
        {
            int* a = stackalloc int[]
            {
                GLX_X_RENDERABLE, 1,
                GLX_DRAWABLE_TYPE, window ? GLX_WINDOW_BIT : GLX_PBUFFER_BIT,
                GLX_RENDER_TYPE, GLX_RGBA_BIT,
                GLX_RED_SIZE, 8, GLX_GREEN_SIZE, 8, GLX_BLUE_SIZE, 8,
                GLX_DOUBLEBUFFER, window ? 1 : 0,
                0,
            };
            int count;
            IntPtr* list = glXChooseFBConfig(display, screen, a, &count);
            if (list == null) return new IntPtr[0];
            var configs = new IntPtr[count];
            for (int i = 0; i < count; i++) configs[i] = list[i];
            X.XFree(list);
            return configs;
        }

        public static ulong VisualId(IntPtr display, IntPtr config)
        {
            int v;
            return glXGetFBConfigAttrib(display, config, GLX_VISUAL_ID, &v) == 0 ? (ulong)(uint)v : 0;
        }

        /// <summary>The visual of a configuration, and its depth.</summary>
        public static IntPtr Visual(IntPtr display, IntPtr config, out int depth)
        {
            byte* vi = glXGetVisualFromFBConfig(display, config);
            if (vi == null)
            {
                depth = 0;
                return IntPtr.Zero;
            }
            // XVisualInfo: visual, visualid, screen, depth
            IntPtr visual = *(IntPtr*)vi;
            depth = *(int*)(vi + 20);
            X.XFree(vi);
            return visual;
        }

        /// <summary>A context of OpenGL 3.3 with the core profile, as on macOS; where the driver has none,
        /// the old kind.</summary>
        public static IntPtr Context(IntPtr display, IntPtr config, out bool core)
        {
            var make = (delegate* unmanaged<IntPtr, IntPtr, IntPtr, int, int*, IntPtr>)Proc("glXCreateContextAttribsARB");
            if (make != null)
            {
                int* attributes = stackalloc int[] { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0 };
                IntPtr ctx = make(display, config, IntPtr.Zero, 1, attributes);
                if (ctx != IntPtr.Zero)
                {
                    core = true;
                    return ctx;
                }
            }
            core = false;
            return glXCreateNewContext(display, config, GLX_RGBA_TYPE, IntPtr.Zero, 1);
        }

        public static void SwapInterval(IntPtr display, IntPtr drawable, int interval)
        {
            var ext = (delegate* unmanaged<IntPtr, IntPtr, int, void>)Proc("glXSwapIntervalEXT");
            if (ext != null)
            {
                ext(display, drawable, interval);
                return;
            }
            var mesa = (delegate* unmanaged<uint, int>)Proc("glXSwapIntervalMESA");
            if (mesa != null) mesa((uint)interval);
        }

        public static IntPtr Pbuffer(IntPtr display, IntPtr config, int w, int h)
        {
            int* a = stackalloc int[] { GLX_PBUFFER_WIDTH, w, GLX_PBUFFER_HEIGHT, h, 0 };
            return glXCreatePbuffer(display, config, a);
        }
    }

    /// <summary>A context on a pbuffer of its own, for a shader scene drawn without a window (the text mode).</summary>
    sealed class HiddenGlx : IGlContext
    {
        readonly IntPtr display, pbuffer, ctx;
        public GlApi Api { get; }

        HiddenGlx(IntPtr display, IntPtr pbuffer, IntPtr ctx, GlApi api)
        {
            this.display = display;
            this.pbuffer = pbuffer;
            this.ctx = ctx;
            Api = api;
        }

        public static IGlContext Create()
        {
            IntPtr display = X.Open();
            if (display == IntPtr.Zero) throw new Exception("no X display (DISPLAY is " + (Environment.GetEnvironmentVariable("DISPLAY") ?? "not set") + ")");
            var configs = Glx.Configs(display, X.XDefaultScreen(display), false);
            if (configs.Length == 0) throw new Exception("no GLX configuration for a pbuffer");
            IntPtr pb = Glx.Pbuffer(display, configs[0], 16, 16);
            IntPtr ctx = Glx.Context(display, configs[0], out bool core);
            if (pb == IntPtr.Zero || ctx == IntPtr.Zero || Glx.glXMakeContextCurrent(display, pb, pb, ctx) == 0)
            {
                throw new Exception("no OpenGL context from GLX");
            }
            return new HiddenGlx(display, pb, ctx, new GlApi(Glx.Proc, core));
        }

        public void Dispose()
        {
            Glx.glXMakeContextCurrent(display, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            Glx.glXDestroyContext(display, ctx);
            Glx.glXDestroyPbuffer(display, pbuffer);
            X.XCloseDisplay(display);
        }
    }
}
