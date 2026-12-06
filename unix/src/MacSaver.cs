// The engine of the macOS screen saver: this program built as a library (dotnet publish
// -p:NativeLib=Shared), which the .saver in ../mac loads and calls through these C
// functions. The .saver owns the view and its OpenGL context; each call that draws is made
// with that context current, on the main thread.
//
//   int   asciiss_start(const char *settingsFolder)       once, before anything else
//   void *asciiss_create(int thumbnail)                    an engine for the current context
//   int   asciiss_draw(void *engine, int width, int height)   a frame into framebuffer 0
//   int   asciiss_fps(void *engine)
//   void  asciiss_reload(void *engine)                     after the settings changed
//   void  asciiss_destroy(void *engine)                    with its context current
//   float asciiss_music(void)                              the music's volume, or -1 for none
//   int   asciiss_get(const char *key, char *buffer, int size)
//   int   asciiss_set(const char *key, const char *value)
#if SAVER_LIB
using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using AsciiSS.Shadertoy;

namespace AsciiSS
{
    public static unsafe class MacSaver
    {
        static bool started;
        static IntPtr openGl;
        static readonly MacMusic Music = new MacMusic();

        sealed class Saver
        {
            public GlRenderer Gl;
            public Engine Engine;
            public int Failures;
        }

        static string Text(byte* s) => s == null ? null : Marshal.PtrToStringUTF8((IntPtr)s);

        /// <summary>The text into the caller's buffer, ended by a zero; how long it is, to ask again with more room.</summary>
        static int Put(string s, byte* buffer, int size)
        {
            byte[] b = Encoding.UTF8.GetBytes(s ?? "");
            if (buffer != null && size > 0)
            {
                int n = Math.Min(b.Length, size - 1);
                Marshal.Copy(b, 0, (IntPtr)buffer, n);
                buffer[n] = 0;
            }
            return b.Length;
        }

        static Saver Of(IntPtr handle) => handle == IntPtr.Zero ? null : GCHandle.FromIntPtr(handle).Target as Saver;

        static IntPtr Proc(string name) => NativeLibrary.TryGetExport(openGl, name, out IntPtr p) ? p : IntPtr.Zero;

        [UnmanagedCallersOnly(EntryPoint = "asciiss_start")]
        public static int Start(byte* settingsFolder)
        {
            try
            {
                if (started) return 1;
                UnixPlatform.Install(Text(settingsFolder));
                Platform.Music = Music;
                openGl = NativeLibrary.Load("/System/Library/Frameworks/OpenGL.framework/OpenGL");
                started = true;
                Log.Write("started " + Platform.Version + " in " + Platform.DataFolder);
                return 1;
            }
            catch (Exception e)
            {
                Log.Write("start: " + e);
                return 0;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "asciiss_create")]
        public static IntPtr Create(int thumbnail)
        {
            try
            {
                var gl = GlRenderer.Create(new GlApi(Proc, true), out string why);
                if (gl == null)
                {
                    Log.Write("OpenGL will not draw: " + why);
                    return IntPtr.Zero;
                }
                var engine = new Engine(Config.Load(), gl) { Thumbnail = thumbnail != 0, Live = thumbnail == 0 };
                Log.Write((thumbnail != 0 ? "thumbnail, " : "") + gl.Description);
                // for trying it out (make snap in ../mac): an animation, a scene and a picture of it
                string pin = Environment.GetEnvironmentVariable("ASCIISS_ANIM");
                if (!string.IsNullOrEmpty(pin)) engine.Pin = pin;
                if (ulong.TryParse(Environment.GetEnvironmentVariable("ASCIISS_SEED"), out ulong seed)) engine.Seed = seed;
                string snap = Environment.GetEnvironmentVariable("ASCIISS_SNAP");
                if (!string.IsNullOrEmpty(snap) && thumbnail == 0)
                {
                    engine.SnapPath = snap;
                    engine.SnapAfter = 3;
                    engine.Snapped = path => Log.Write("wrote " + path + ": " + engine.Showing + ", " + engine.RendererName);
                }
                return GCHandle.ToIntPtr(GCHandle.Alloc(new Saver { Gl = gl, Engine = engine }));
            }
            catch (Exception e)
            {
                Log.Write("create: " + e);
                return IntPtr.Zero;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "asciiss_draw")]
        public static int Draw(IntPtr handle, int width, int height)
        {
            var s = Of(handle);
            if (s == null) return 0;
            try
            {
                return s.Engine.Frame(width, height) ? 1 : 0;
            }
            catch (Exception e)
            {
                // once is enough in the log, not thirty times a second
                if (s.Failures++ < 3) Log.Write("draw: " + e);
                return 0;
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "asciiss_fps")]
        public static int Fps(IntPtr handle) => Of(handle)?.Engine.Fps ?? 30;

        [UnmanagedCallersOnly(EntryPoint = "asciiss_reload")]
        public static void Reload(IntPtr handle)
        {
            var s = Of(handle);
            if (s == null) return;
            try
            {
                s.Engine.Config = Config.Load();
            }
            catch (Exception e)
            {
                Log.Write("reload: " + e.Message);
            }
        }

        [UnmanagedCallersOnly(EntryPoint = "asciiss_destroy")]
        public static void Destroy(IntPtr handle)
        {
            var s = Of(handle);
            if (s == null) return;
            try
            {
                s.Engine.Dispose();
                s.Gl.Dispose();
            }
            catch (Exception e)
            {
                Log.Write("destroy: " + e.Message);
            }
            GCHandle.FromIntPtr(handle).Free();
        }

        [UnmanagedCallersOnly(EntryPoint = "asciiss_music")]
        public static float MusicVolume() => Music.Wanted;

        /// <summary>For the options sheet. A setting as section.key; choices:section.key, its
        /// choices as key TAB label lines; profiles, the picture-tube profiles; shaders, the
        /// shaders as id TAB name lines; file, where the settings are.</summary>
        [UnmanagedCallersOnly(EntryPoint = "asciiss_get")]
        public static int Get(byte* key, byte* buffer, int size)
        {
            try
            {
                return Put(Lookup(Text(key)), buffer, size);
            }
            catch (Exception e)
            {
                Log.Write("get " + Text(key) + ": " + e.Message);
                return -1;
            }
        }

        static string Lookup(string key)
        {
            switch (key)
            {
                case "file":
                    // with every setting in it, to be changed there
                    if (!(Platform.Store is FileStore f)) return "";
                    if (!System.IO.File.Exists(f.Path)) Config.Load().Save();
                    return f.Path;
                case "profiles":
                    return string.Join("\n", Profile.BuiltIns.Concat(Profile.Users()).Select(p => p.Name));
                case "shaders":
                    return string.Join("\n", Library.All().Select(s => s.Id + "\t" + s.Name));
            }
            var c = Config.Load();
            bool choices = key.StartsWith("choices:");
            if (choices) key = key.Substring(8);
            int dot = key.IndexOf('.');
            Values v = dot > 0 ? c.Find(key.Substring(0, dot)) : null;
            Option o = v?.Section.Find(key.Substring(dot + 1));
            if (o == null) throw new ArgumentException("no setting " + key);
            if (!choices) return o.Write(v.Get(o.Key));
            if (o is Choice ch) return string.Join("\n", ch.Items.Select(i => i.Key + "\t" + i.Label));
            return "";
        }

        /// <summary>A setting as section.key, or profile, which sets the picture tube's settings
        /// from the profile with that name. Saved at once.</summary>
        [UnmanagedCallersOnly(EntryPoint = "asciiss_set")]
        public static int Set(byte* key, byte* value)
        {
            string k = Text(key), v = Text(value);
            try
            {
                var c = Config.Load();
                if (k == "profile")
                {
                    var p = Profile.BuiltIns.Concat(Profile.Users()).FirstOrDefault(x => x.Name == v);
                    if (p == null) return 0;
                    p.ApplyTo(c.Tube);
                }
                else
                {
                    CommandLine.Set(c, k + "=" + v);
                }
                c.Save();
                return 1;
            }
            catch (Exception e)
            {
                Log.Write("set " + k + "=" + v + ": " + e.Message);
                return 0;
            }
        }
    }

    /// <summary>The reef's music is played by the .saver, which asks for the volume wanted on
    /// every frame and fades it in or out itself.</summary>
    sealed class MacMusic : IMusic
    {
        volatile float wanted = -1;

        public float Wanted => wanted;

        public void Start(float volume) => wanted = Math.Max(volume, 0);

        public void Stop(float seconds) => wanted = -1;
    }
}
#endif
