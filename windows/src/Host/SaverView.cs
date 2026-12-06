// Keeps the animations going in one window, on a thread of its own: chooses which one
// to show from the settings, makes its scene fit the window, and draws it through the
// picture tube, at the frame rate the settings ask for.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;

namespace AsciiSS
{
    public sealed class SaverView
    {
        const double FadeIn = 1.0, FadeOut = 1.2;

        readonly IntPtr hwnd;
        Random random;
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
        /// as numbered PNGs in this folder, then call <see cref="Snapped"/>. The clock then goes a frame
        /// at a time, however long drawing and writing take, so that the film runs evenly.</summary>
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

        static ulong NewSeed()
        {
            var bytes = Guid.NewGuid().ToByteArray();
            ulong s = BitConverter.ToUInt64(bytes, 0) >> 1;
            return s == 0 ? 1 : s;
        }

        /// <summary>The animation the settings ask for, given the one showing; with <paramref name="next"/>,
        /// the one that follows it when they take turns.</summary>
        Animation Choose(Config c, Animation current, bool next)
        {
            string pin = Pin;
            if (pin != null) return Animation.Find(pin) ?? Animation.All[0];
            string mode = c.General.Text("animation");
            if (mode == Config.Random || mode == Config.Cycle)
            {
                if (current == null) return Animation.All[random.Next(Animation.All.Count)];
                if (!next) return current;
                if (mode == Config.Random)
                {
                    var others = Animation.All.Where(a => a != current).ToList();
                    return others.Count > 0 ? others[random.Next(others.Count)] : current;
                }
                int i = Animation.All.ToList().IndexOf(current);
                return Animation.All[(i + 1) % Animation.All.Count];
            }
            return Animation.Find(mode) ?? Animation.All[0];
        }

        static void Blit(IntPtr hdc, int[] pixels, int w, int h)
        {
            var bmi = new Native.BITMAPINFOHEADER { biSize = 40, biWidth = w, biHeight = -h, biPlanes = 1, biBitCount = 32 };
            Native.SetDIBitsToDevice(hdc, 0, 0, (uint)w, (uint)h, 0, 0, 0, (uint)h, pixels, ref bmi, 0);
        }

        void Run()
        {
            // with a seed, the same animations in the same order as well
            random = new Random(Seed != 0 ? (int)(Seed % int.MaxValue) : Guid.NewGuid().GetHashCode());
            IntPtr hdc = Native.GetDC(hwnd);
            GlRenderer gl = null;
            SoftwareRenderer sw = null;
            int[] pixels = null;
            Animation anim = null, playing = null;
            IScene scene = null;
            // a scene that holds something of its own (the shaders hold graphics memory) lets go of it
            // here, on this thread, where its graphics context is
            void Drop()
            {
                try
                {
                    (scene as IDisposable)?.Dispose();
                }
                catch (Exception e)
                {
                    Log.Write("scene: " + e.Message);
                }
                scene = null;
            }
            try
            {
                // ASCIISS_CPU=1 in the environment draws on the CPU, to try that out
                if (!Thumbnail && Environment.GetEnvironmentVariable("ASCIISS_CPU") != "1")
                {
                    gl = GlRenderer.TryCreate(hdc, out string why);
                    if (gl == null) Log.Write("drawing on the CPU: " + why);
                }
                if (gl == null) sw = new SoftwareRenderer();
                RendererName = gl != null ? gl.Description : "CPU";
                bool told = false;

                var layout = new GridLayout();
                GlyphAtlas atlas = null;
                Animation coming = null;
                var clock = Stopwatch.StartNew();
                double last = -1, next = 0, shownSince = 0, leaveAt = -1;
                bool snapped = false;
                int frame = 0, recorded = 0;

                void Show(Animation a, Config c, double at)
                {
                    if (Live && playing != null)
                    {
                        playing.Stopped();
                        playing = null;
                    }
                    anim = a;
                    Drop();
                    shownSince = at;
                    Showing = a.Name;
                    if (Live)
                    {
                        a.Started(c.Of(a));
                        playing = a;
                    }
                }

                while (!stop)
                {
                    Config c = Config;
                    TubeLook look = c.Look;
                    int fps = Thumbnail ? 30 : Math.Max(look.Fps, 10);
                    bool filming = RecordPath != null;
                    double now = filming ? frame / (double)fps : clock.Elapsed.TotalSeconds;

                    // which animation: the one asked for, or after a while the next one, with a fade between
                    if (leaveAt < 0)
                    {
                        Animation want = Choose(c, anim, false);
                        if (want != anim)
                        {
                            Show(want, c, now);
                        }
                        else if (Pin == null && Animation.All.Count > 1
                                 && c.General.Text("animation") == Config.Cycle
                                 && now - shownSince > c.General.Float("minutes") * 60)
                        {
                            coming = Choose(c, anim, true);
                            leaveAt = now;
                        }
                    }
                    float fade = (float)Math.Min((now - shownSince) / FadeIn, 1);
                    if (leaveAt >= 0)
                    {
                        fade = (float)(1 - (now - leaveAt) / FadeOut);
                        if (fade <= 0 || Pin != null)
                        {
                            leaveAt = -1;
                            fade = 0;
                            Show(Pin != null ? Choose(c, anim, false) : coming, c, now);
                        }
                    }
                    fade *= fade;

                    Native.GetClientRect(hwnd, out Native.RECT rc);
                    int w = rc.Right - rc.Left, h = rc.Bottom - rc.Top;
                    if (w < 16 || h < 16)
                    {
                        Thread.Sleep(50);
                        continue;
                    }
                    // with the picture tube the picture goes inside its frame, at the texture quality,
                    // and the tube scales it up; otherwise it fills the window
                    bool tube = gl != null && gl.HasTube;
                    Rectangle picture = tube ? look.Picture(w, h) : new Rectangle(0, 0, w, h);
                    float q = tube ? look.TextureQuality : 1;
                    int rw = Math.Max((int)Math.Round(picture.Width * q), 16), rh = Math.Max((int)Math.Round(picture.Height * q), 16);
                    layout.Update(rw, rh, anim.MinCols, anim.MinRows, look.FontScaling, look.FontWidth, look.LineSpacing);
                    if (!layout.Ready)
                    {
                        Thread.Sleep(50);
                        continue;
                    }
                    atlas = GlyphAtlas.For(layout, look, atlas);

                    Values values = c.Of(anim);
                    // a new scene when the grid changes or the settings need one, and now and then
                    // on a very long run, before its clock loses precision
                    if (scene == null || scene.Cols != layout.Cols || scene.Rows != layout.Rows || scene.Time > 6 * 3600
                        || anim.Outdated(scene, values))
                    {
                        Drop();
                        scene = anim.Create(layout.Cols, layout.Rows, layout.CellAspect, Seed != 0 ? Seed : NewSeed(), values);
                        Seed = 0;
                    }

                    float dt = last < 0 ? 1f / 30 : (float)Math.Min(now - last, 0.25);
                    last = now;
                    scene.Apply(values, Thumbnail);
                    scene.Advance(dt);
                    scene.Render();

                    bool snapNow = SnapPath != null && !snapped && now >= SnapAfter;
                    bool filmNow = filming && !snapped && now >= RecordFrom - 1e-6;
                    string saveTo = snapNow ? SnapPath
                        : filmNow ? System.IO.Path.Combine(RecordPath, "frame-" + recorded.ToString("D5") + ".png")
                        : null;
                    if (gl != null)
                    {
                        gl.Draw(scene, anim.Backdrop, layout, atlas, look, w, h, picture, dt, fade);
                        if (CopyOut)
                        {
                            pixels = gl.ReadBack(w, h, pixels);
                            Blit(hdc, pixels, w, h);
                            if (saveTo != null) SoftwareRenderer.SavePng(pixels, w, h, saveTo);
                        }
                        else
                        {
                            if (saveTo != null) SoftwareRenderer.SavePng(gl.ReadBack(w, h), w, h, saveTo);
                            gl.Present();
                        }
                    }
                    else
                    {
                        if (pixels == null || pixels.Length != layout.Width * layout.Height) pixels = new int[layout.Width * layout.Height];
                        sw.Render(scene, anim.Backdrop, look, layout, atlas, pixels, fade);
                        Blit(hdc, pixels, layout.Width, layout.Height);
                        if (saveTo != null) SoftwareRenderer.SavePng(pixels, layout.Width, layout.Height, saveTo);
                    }
                    presented = true;
                    if (gl != null && !told)
                    {
                        told = true;
                        RendererName = gl.Description + "; " + gl.TubeState;
                    }
                    if (snapNow)
                    {
                        snapped = true;
                        Snapped?.Invoke(SnapPath);
                    }
                    if (filmNow && ++recorded >= Math.Max(1, (int)Math.Round(RecordFor * fps)))
                    {
                        snapped = true;
                        Snapped?.Invoke(RecordPath);
                    }

                    frame++;
                    if (filming && !snapped) continue;
                    next = Math.Max(next + 1.0 / fps, clock.Elapsed.TotalSeconds - 0.1);
                    double wait = next - clock.Elapsed.TotalSeconds;
                    if (wait > 0.001) Thread.Sleep((int)(wait * 1000));
                }
            }
            catch (Exception e)
            {
                Log.Write("view: " + e);
            }
            finally
            {
                if (playing != null) playing.Stopped();
                Drop();
                gl?.Dispose();
                Native.ReleaseDC(hwnd, hdc);
            }
        }
    }
}
