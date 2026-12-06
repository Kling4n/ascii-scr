// OpenGL on a Windows window: a pixel format, a context, and the entry points looked up
// through wgl (and opengl32.dll for those of OpenGL 1.1, which wgl does not hand out).
// The context is the old kind, which gives the newest OpenGL the driver has with the
// compatibility profile, or GLSL 1.20 on old drivers; ASCIISS_GLCORE=1 in the
// environment asks for a core profile of OpenGL 3.3 instead, as macOS and Linux have,
// to try that out.
using System;
using System.Runtime.InteropServices;

namespace AsciiSS
{
    static unsafe class Wgl
    {
        [DllImport("opengl32.dll")] static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport("opengl32.dll")] static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport("opengl32.dll")] static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport("opengl32.dll", CharSet = CharSet.Ansi)] static extern IntPtr wglGetProcAddress(string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Ansi)] static extern IntPtr GetProcAddress(IntPtr module, string name);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern IntPtr LoadLibrary(string name);

        static IntPtr opengl32;

        /// <summary>An entry point of the context current on this thread, or zero.</summary>
        public static IntPtr Proc(string name)
        {
            IntPtr p = wglGetProcAddress(name);
            long v = p.ToInt64();
            if (v == 0 || v == 1 || v == 2 || v == 3 || v == -1)
            {
                if (opengl32 == IntPtr.Zero) opengl32 = LoadLibrary("opengl32.dll");
                p = opengl32 == IntPtr.Zero ? IntPtr.Zero : GetProcAddress(opengl32, name);
            }
            return p;
        }

        /// <summary>Sets a pixel format on the device context and makes a context current on it, on the
        /// calling thread. Zero, with the reason, where there is no OpenGL from the graphics card.</summary>
        public static IntPtr Create(IntPtr hdc, out bool core, out string error)
        {
            core = false;
            error = null;
            var pfd = new Native.PIXELFORMATDESCRIPTOR
            {
                nSize = (ushort)Marshal.SizeOf(typeof(Native.PIXELFORMATDESCRIPTOR)),
                nVersion = 1,
                // composited by the desktop, for a window inside another one (the settings panel's preview)
                dwFlags = Native.PFD_DRAW_TO_WINDOW | Native.PFD_SUPPORT_OPENGL | Native.PFD_DOUBLEBUFFER | Native.PFD_SUPPORT_COMPOSITION,
                iPixelType = 0,
                cColorBits = 32,
                iLayerType = 0,
            };
            int pf = Native.ChoosePixelFormat(hdc, ref pfd);
            if (pf == 0) { error = "no pixel format"; return IntPtr.Zero; }
            var got = new Native.PIXELFORMATDESCRIPTOR();
            Native.DescribePixelFormat(hdc, pf, (uint)Marshal.SizeOf(typeof(Native.PIXELFORMATDESCRIPTOR)), ref got);
            if ((got.dwFlags & Native.PFD_GENERIC_FORMAT) != 0 && (got.dwFlags & Native.PFD_GENERIC_ACCELERATED) == 0)
            {
                error = "only the software OpenGL of Windows";
                return IntPtr.Zero;
            }
            if (!Native.SetPixelFormat(hdc, pf, ref pfd)) { error = "SetPixelFormat failed"; return IntPtr.Zero; }
            IntPtr ctx = wglCreateContext(hdc);
            if (ctx == IntPtr.Zero) { error = "wglCreateContext failed"; return IntPtr.Zero; }
            if (!wglMakeCurrent(hdc, ctx))
            {
                wglDeleteContext(ctx);
                error = "wglMakeCurrent failed";
                return IntPtr.Zero;
            }
            if (Environment.GetEnvironmentVariable("ASCIISS_GLCORE") == "1")
            {
                var make = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int*, IntPtr>)(void*)Proc("wglCreateContextAttribsARB");
                if (make != null)
                {
                    // WGL_CONTEXT_MAJOR_VERSION_ARB 3, WGL_CONTEXT_MINOR_VERSION_ARB 3, WGL_CONTEXT_PROFILE_MASK_ARB core
                    int* attribs = stackalloc int[] { 0x2091, 3, 0x2092, 3, 0x9126, 1, 0 };
                    IntPtr modern = make(hdc, IntPtr.Zero, attribs);
                    if (modern != IntPtr.Zero && wglMakeCurrent(hdc, modern))
                    {
                        wglDeleteContext(ctx);
                        ctx = modern;
                        core = true;
                    }
                    else
                    {
                        if (modern != IntPtr.Zero) wglDeleteContext(modern);
                        wglMakeCurrent(hdc, ctx);
                        Log.Write("no core profile of OpenGL 3.3: the old kind of context");
                    }
                }
            }
            return ctx;
        }

        public static void SwapInterval(int interval)
        {
            var swap = (delegate* unmanaged[Stdcall]<int, int>)(void*)Proc("wglSwapIntervalEXT");
            if (swap != null) swap(interval);
        }

        public static void Destroy(IntPtr ctx)
        {
            wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            wglDeleteContext(ctx);
        }

        public static void MakeCurrent(IntPtr hdc, IntPtr ctx) => wglMakeCurrent(hdc, ctx);
    }

    /// <summary>A context in a hidden window of its own, for a shader scene where the screen is drawn on the CPU.</summary>
    sealed class HiddenWgl : IGlContext
    {
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h,
                                            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);

        readonly IntPtr wnd, dc, ctx;
        public GlApi Api { get; }

        HiddenWgl(IntPtr wnd, IntPtr dc, IntPtr ctx, GlApi api)
        {
            this.wnd = wnd;
            this.dc = dc;
            this.ctx = ctx;
            Api = api;
        }

        public static IGlContext Create()
        {
            IntPtr wnd = CreateWindowEx(0, "STATIC", "AsciiSS shader", Native.WS_POPUP, 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (wnd == IntPtr.Zero) throw new Exception("no window for OpenGL");
            IntPtr dc = Native.GetDC(wnd);
            IntPtr ctx = Wgl.Create(dc, out bool core, out string error);
            if (ctx == IntPtr.Zero)
            {
                Native.ReleaseDC(wnd, dc);
                DestroyWindow(wnd);
                throw new Exception(error);
            }
            return new HiddenWgl(wnd, dc, ctx, new GlApi(Wgl.Proc, core));
        }

        public void Dispose()
        {
            Wgl.Destroy(ctx);
            Native.ReleaseDC(wnd, dc);
            DestroyWindow(wnd);
        }
    }
}
