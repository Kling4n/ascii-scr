// Keeps the animations going on one screen: chooses which one to show from the
// settings, makes its scene fit the window, and draws it through the picture tube.
// The platform owns the window and the OpenGL context: it calls Frame, shows what was
// drawn, and waits for the next one.
using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;

namespace AsciiSS
{
    public sealed class Engine : IDisposable
    {
        const double FadeIn = 1.0, FadeOut = 1.2;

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
        /// <summary>The seed of the first scene, for pictures that can be compared; 0 for a new one each time.</summary>
        public ulong Seed;
        public string RendererName { get; private set; }
        /// <summary>The animation on the screen now.</summary>
        public string Showing { get; private set; }
        /// <summary>Whether the picture or the film asked for has been written.</summary>
        public bool Done => snapped;

        /// <summary>The frame drawn on the CPU, where there is no OpenGL: 0xAARRGGBB, rows from the top.</summary>
        public int[] Pixels { get; private set; }
        public int PixelsWidth { get; private set; }
        public int PixelsHeight { get; private set; }

        readonly GlRenderer gl;
        readonly SoftwareRenderer sw;
        Random random;
        Animation anim, playing, coming;
        IScene scene;
        readonly GridLayout layout = new GridLayout();
        GlyphAtlas atlas;
        readonly Stopwatch clock = new Stopwatch();
        double last = -1, next, shownSince, leaveAt = -1;
        bool snapped, told;
        int frame, recorded, fps = 30;

        /// <param name="gl">the renderer in the context current on this thread, or null to draw on the CPU</param>
        public Engine(Config config, GlRenderer gl)
        {
            Config = config;
            this.gl = gl;
            if (gl == null) sw = new SoftwareRenderer();
            RendererName = gl != null ? gl.Description : "CPU";
        }

        public GlRenderer Renderer => gl;

        /// <summary>Whether frames go by a clock of their own, a frame at a time.</summary>
        public bool Filming => RecordPath != null;

        /// <summary>The frame rate the settings ask for.</summary>
        public int Fps => Thumbnail ? 30 : Math.Max(Config.Look.Fps, 10);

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

        /// <summary>Draws one frame for a window of <paramref name="w"/> by <paramref name="h"/> pixels:
        /// with OpenGL into framebuffer 0, which the platform then shows; on the CPU into <see cref="Pixels"/>.
        /// False when there was nothing to draw (the window is too small): try again in a while.</summary>
        public bool Frame(int w, int h)
        {
            if (random == null)
            {
                // with a seed, the same animations in the same order as well
                random = new Random(Seed != 0 ? (int)(Seed % int.MaxValue) : Guid.NewGuid().GetHashCode());
                clock.Start();
            }
            Config c = Config;
            TubeLook look = c.Look;
            fps = Fps;
            double now = Filming ? frame / (double)fps : clock.Elapsed.TotalSeconds;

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

            if (w < 16 || h < 16) return false;
            // with the picture tube the picture goes inside its frame, at the texture quality,
            // and the tube scales it up; otherwise it fills the window
            bool tube = gl != null && gl.HasTube;
            Rectangle picture = tube ? look.Picture(w, h) : new Rectangle(0, 0, w, h);
            float q = tube ? look.TextureQuality : 1;
            int rw = Math.Max((int)Math.Round(picture.Width * q), 16), rh = Math.Max((int)Math.Round(picture.Height * q), 16);
            layout.Update(rw, rh, anim.MinCols, anim.MinRows, look.FontScaling, look.FontWidth, look.LineSpacing);
            if (!layout.Ready) return false;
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
            bool filmNow = Filming && !snapped && now >= RecordFrom - 1e-6;
            string saveTo = snapNow ? SnapPath
                : filmNow ? Path.Combine(RecordPath, "frame-" + recorded.ToString("D5") + ".png")
                : null;
            if (gl != null)
            {
                gl.Draw(scene, anim.Backdrop, layout, atlas, look, w, h, picture, dt, fade);
                if (saveTo != null) Platform.SavePng(gl.ReadBack(w, h), w, h, saveTo);
                if (!told)
                {
                    told = true;
                    RendererName = gl.Description + "; " + gl.TubeState;
                }
            }
            else
            {
                if (Pixels == null || Pixels.Length != layout.Width * layout.Height) Pixels = new int[layout.Width * layout.Height];
                PixelsWidth = layout.Width;
                PixelsHeight = layout.Height;
                sw.Render(scene, anim.Backdrop, look, layout, atlas, Pixels, fade);
                if (saveTo != null) Platform.SavePng(Pixels, layout.Width, layout.Height, saveTo);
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
            return true;
        }

        /// <summary>Seconds until the next frame is due: none while a film is being made.</summary>
        public double Wait()
        {
            if (Filming && !snapped) return 0;
            double t = clock.Elapsed.TotalSeconds;
            next = Math.Max(next + 1.0 / fps, t - 0.1);
            return Math.Max(next - t, 0);
        }

        /// <summary>The scene's characters as plain text, for the command line.</summary>
        public string Text() => scene?.Text();
        public int CharCount => scene?.CharCount ?? 0;
        public string Grid => layout.Cols + "x" + layout.Rows + " cells of " + layout.CellW + "x" + layout.CellH;

        /// <summary>Stops the sound and lets the scene go; call it on the drawing thread, with the context current.</summary>
        public void Dispose()
        {
            if (playing != null)
            {
                playing.Stopped();
                playing = null;
            }
            Drop();
        }
    }
}
