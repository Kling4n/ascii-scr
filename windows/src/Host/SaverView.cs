// Keeps the animations going in one window, on a thread of its own: OpenGL on the
// window (or GDI where there is none), and the shared Engine (core/Host/Engine.cs)
// for what is drawn, at the frame rate the settings ask for.
using System;
using System.Threading;

namespace AsciiSS
{
    public sealed class SaverView
    {
        readonly IntPtr hwnd;
        Thread thread;
        volatile bool stop;
        volatile bool presented;

        /// <summary>The little picture in the Screen Saver Settings dialog: drawn on the CPU.</summary>
        public bool Thumbnail;
        /// <summary>The real thing, not a preview: the animations may play sound.</summary>
        public bool Live;
        /// <summary>The settings. Replace it with a new one to change them; one given here is not changed any more.</summary>
        public volatile Config Config;
        /// <summary>Show this animation, whatever the settings say: the settings panel's preview.</summary>
        public volatile string Pin;
        /// <summary>Write the frame drawn this many seconds after the start to a PNG, then call <see cref="Snapped"/>.</summary>
        public string SnapPath;
        public double SnapAfter = 5;
        /// <summary>Write the frames from <see cref="RecordFrom"/> seconds on, for <see cref="RecordFor"/> seconds,
        /// as numbered PNGs in this folder, then call <see cref="Snapped"/>.</summary>
        public string RecordPath;
        public double RecordFrom = 2, RecordFor = 5;
        /// <summary>Called with <see cref="SnapPath"/> or <see cref="RecordPath"/> when the picture or the film is written.</summary>
        public Action<string> Snapped;
        /// <summary>Show OpenGL's frames through GDI rather than by swapping buffers: for a window inside
        /// another program's window, where not every driver shows OpenGL (the settings panel's preview).</summary>
        public bool CopyOut;
        /// <summary>The seed of the first scene, for pictures that can be compared; 0 for a new one each time.</summary>
        public ulong Seed;
        public string RendererName { get; private set; }
        /// <summary>The animation on the screen now.</summary>
        public string Showing { get; private set; }

        public bool HasPresented => presented;

        public SaverView(IntPtr hwnd, Config config)
        {
            this.hwnd = hwnd;
            Config = config;
        }

        public void Start()
        {
            thread = new Thread(Run) { IsBackground = true, Name = "saver view" };
            thread.Start();
        }

        public void Stop()
        {
            stop = true;
            if (thread != null && thread != Thread.CurrentThread) thread.Join(1500);
        }

        static void Blit(IntPtr hdc, int[] pixels, int w, int h)
        {
            var bmi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            Native.SetDIBitsToDevice(hdc, 0, 0, (uint)w, (uint)h, 0, 0, 0, (uint)h, pixels, ref bmi, 0);
        }

        void Run()
        {
            IntPtr hdc = Native.GetDC(hwnd);
            IntPtr ctx = IntPtr.Zero;
            GlRenderer gl = null;
            Engine engine = null;
            int[] pixels = null;
            try
            {
                // ASCIISS_CPU=1 in the environment draws on the CPU, to try that out
                if (!Thumbnail && Environment.GetEnvironmentVariable("ASCIISS_CPU") != "1")
                {
                    ctx = Wgl.Create(hdc, out bool core, out string why);
                    if (ctx != IntPtr.Zero)
                    {
                        gl = GlRenderer.Create(new GlApi(Wgl.Proc, core), out why);
                        if (gl == null)
                        {
                            Wgl.Destroy(ctx);
                            ctx = IntPtr.Zero;
                        }
                        else
                        {
                            // in step with the display where the driver allows it
                            Wgl.SwapInterval(1);
                        }
                    }
                    if (gl == null) Log.Write("drawing on the CPU: " + why);
                }
                engine = new Engine(Config, gl)
                {
                    Thumbnail = Thumbnail, Live = Live, Pin = Pin, Seed = Seed,
                    SnapPath = SnapPath, SnapAfter = SnapAfter, RecordPath = RecordPath, RecordFrom = RecordFrom, RecordFor = RecordFor,
                };
                engine.Snapped = path =>
                {
                    RendererName = engine.RendererName;
                    Showing = engine.Showing;
                    Snapped?.Invoke(path);
                };
                RendererName = engine.RendererName;

                while (!stop)
                {
                    engine.Config = Config;
                    engine.Pin = Pin;
                    Native.GetClientRect(hwnd, out Native.RECT rc);
                    int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
                    if (!engine.Frame(w, h))
                    {
                        Thread.Sleep(50);
                        continue;
                    }
                    if (gl != null)
                    {
                        if (CopyOut)
                        {
                            pixels = gl.ReadBack(w, h, pixels);
                            Blit(hdc, pixels, w, h);
                        }
                        else
                        {
                            Native.SwapBuffers(hdc);
                        }
                    }
                    else
                    {
                        Blit(hdc, engine.Pixels, engine.PixelsWidth, engine.PixelsHeight);
                    }
                    presented = true;
                    RendererName = engine.RendererName;
                    Showing = engine.Showing;
                    double wait = engine.Wait();
                    if (wait > 0.001) Thread.Sleep((int)(wait * 1000));
                }
            }
            catch (Exception e)
            {
                Log.Write("view: " + e);
            }
            finally
            {
                engine?.Dispose();
                gl?.Dispose();
                if (ctx != IntPtr.Zero) Wgl.Destroy(ctx);
                Native.ReleaseDC(hwnd, hdc);
            }
        }
    }
}
