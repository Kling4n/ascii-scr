// OpenGL on macOS with no window: a CGL context, on the graphics card or else with Apple's
// software renderer, which needs nobody at the screen (it works over ssh). The command line
// draws the screen saver with it into a texture, for -snap and -record, and the shader scenes
// with it for frame and text. The screen saver itself is the .saver in ../mac.
using System;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace AsciiSS
{
    static unsafe class Cgl
    {
        const string Lib = "/System/Library/Frameworks/OpenGL.framework/OpenGL";
        // CGLPixelFormatAttribute
        const int ColorSize = 8, AlphaSize = 11, RendererID = 70, Accelerated = 73, AllowOfflineRenderers = 96, OpenGLProfile = 99;
        const int VersionGL4Core = 0x4100;
        const int RendererGenericFloatID = 0x00020400;

        [DllImport(Lib)] static extern int CGLChoosePixelFormat(int* attributes, out IntPtr pixelFormat, out int count);
        [DllImport(Lib)] static extern int CGLCreateContext(IntPtr pixelFormat, IntPtr share, out IntPtr context);
        [DllImport(Lib)] static extern int CGLDestroyPixelFormat(IntPtr pixelFormat);
        [DllImport(Lib)] public static extern int CGLSetCurrentContext(IntPtr context);
        [DllImport(Lib)] public static extern int CGLDestroyContext(IntPtr context);

        static IntPtr lib;

        public static IntPtr Proc(string name)
        {
            if (lib == IntPtr.Zero) lib = NativeLibrary.Load(Lib);
            return NativeLibrary.TryGetExport(lib, name, out IntPtr p) ? p : IntPtr.Zero;
        }

        /// <summary>Whether to ask for the software renderer only: -software, or ASCIISS_SOFTWARE=1 as for the .saver.</summary>
        public static bool SoftwareOnly(string[] args) =>
            (args != null && CommandLine.Has(args, "software")) || Environment.GetEnvironmentVariable("ASCIISS_SOFTWARE") == "1";

        /// <summary>An OpenGL 4.1 core context, current on the calling thread; zero if there is none.</summary>
        public static IntPtr Context(bool softwareOnly, out bool software)
        {
            foreach (bool sw in softwareOnly ? new[] { true } : new[] { false, true })
            {
                int[] a = sw
                    ? new[] { OpenGLProfile, VersionGL4Core, ColorSize, 24, AlphaSize, 8, RendererID, RendererGenericFloatID, 0 }
                    : new[] { OpenGLProfile, VersionGL4Core, ColorSize, 24, AlphaSize, 8, Accelerated, AllowOfflineRenderers, 0 };
                IntPtr format;
                fixed (int* p = a)
                {
                    if (CGLChoosePixelFormat(p, out format, out _) != 0 || format == IntPtr.Zero) continue;
                }
                int error = CGLCreateContext(format, IntPtr.Zero, out IntPtr ctx);
                CGLDestroyPixelFormat(format);
                if (error != 0 || ctx == IntPtr.Zero) continue;
                if (CGLSetCurrentContext(ctx) != 0)
                {
                    CGLDestroyContext(ctx);
                    continue;
                }
                software = sw;
                return ctx;
            }
            software = false;
            return IntPtr.Zero;
        }
    }

    /// <summary>A context of its own for a shader scene drawn on the CPU (the text and frame modes).</summary>
    sealed class HiddenCgl : IGlContext
    {
        readonly IntPtr ctx;
        public GlApi Api { get; }

        HiddenCgl(IntPtr ctx, GlApi api)
        {
            this.ctx = ctx;
            Api = api;
        }

        public static IGlContext Create()
        {
            IntPtr ctx = Cgl.Context(Cgl.SoftwareOnly(null), out _);
            if (ctx == IntPtr.Zero) throw new Exception("no OpenGL 4.1 context from CGL");
            return new HiddenCgl(ctx, new GlApi(Cgl.Proc, true));
        }

        public void Dispose()
        {
            Cgl.CGLSetCurrentContext(IntPtr.Zero);
            Cgl.CGLDestroyContext(ctx);
        }
    }

#if !SAVER_LIB
    /// <summary>The screen saver drawn into a texture, the way the .saver draws it on the screen:
    /// pictures (-snap) and films (-record) of it from the command line.</summary>
    static class Offscreen
    {
        public static int Run(string[] args)
        {
            string snap = CommandLine.After(args, "snap"), record = CommandLine.After(args, "record");
            if (snap == null && record == null)
            {
                Console.Error.WriteLine("asciiss: on macOS the screen saver is ASCII-skärmsläckare.saver; here -snap and -record draw it with no window, and there are frame, text, list and config (asciiss help)");
                return 2;
            }
            var config = CommandLine.Settings(args);
            var size = CommandLine.Positional(args).Select(CommandLine.ParseSize).FirstOrDefault(s => s != null);
            int w = size?.Width ?? 1280, h = size?.Height ?? 720;

            IntPtr ctx = Cgl.Context(Cgl.SoftwareOnly(args), out bool software);
            if (ctx == IntPtr.Zero)
            {
                Console.Error.WriteLine("asciiss: no OpenGL 4.1 context from CGL, not even Apple's software renderer");
                return 1;
            }
            var api = new GlApi(Cgl.Proc, true);
            GlTarget screen = null;
            GlRenderer gl = null;
            Engine engine = null;
            try
            {
                screen = GlTarget.Make(api, w, h, GL.RGBA8);
                if (screen == null)
                {
                    Console.Error.WriteLine("asciiss: OpenGL cannot draw into a texture of " + w + "x" + h);
                    return 1;
                }
                api.Screen = screen.Framebuffer;
                gl = GlRenderer.Create(api, out string why);
                if (gl == null)
                {
                    Console.Error.WriteLine("asciiss: OpenGL will not draw: " + why);
                    return 1;
                }
                engine = new Engine(config, gl) { Live = false, Seed = CommandLine.Seed(args, 0) };
                if (snap != null)
                {
                    engine.SnapPath = System.IO.Path.GetFullPath(snap);
                    engine.SnapAfter = CommandLine.Number(CommandLine.After(args, "snap", 2), 5);
                }
                else
                {
                    engine.RecordPath = System.IO.Path.GetFullPath(record);
                    System.IO.Directory.CreateDirectory(engine.RecordPath);
                    engine.RecordFrom = CommandLine.Number(CommandLine.After(args, "record", 2), 2);
                    engine.RecordFor = CommandLine.Number(CommandLine.After(args, "record", 3), 5);
                }
                bool done = false;
                engine.Snapped = path =>
                {
                    Console.Error.WriteLine("wrote " + path + ": " + engine.Showing + ", " + engine.RendererName);
                    done = true;
                };
                var clock = Stopwatch.StartNew();
                int frames = 0;
                while (!done)
                {
                    if (!engine.Frame(w, h))
                    {
                        Console.Error.WriteLine("asciiss: nothing to draw at " + w + "x" + h);
                        return 1;
                    }
                    frames++;
                    double wait = engine.Wait();
                    if (wait > 0.001) Thread.Sleep((int)(wait * 1000));
                }
                double s = clock.Elapsed.TotalSeconds;
                Console.Error.WriteLine(frames + " frames in " + s.ToString("0.0", CultureInfo.InvariantCulture) + " s ("
                    + (frames / s).ToString("0.0", CultureInfo.InvariantCulture) + " a second)"
                    + (software ? ", with Apple's software renderer" : ""));
                return 0;
            }
            finally
            {
                engine?.Dispose();
                foreach (var a in Animation.All) a.Leaving();
                gl?.Dispose();
                screen?.Free(api);
                Cgl.CGLSetCurrentContext(IntPtr.Zero);
                Cgl.CGLDestroyContext(ctx);
            }
        }
    }
#endif
}
