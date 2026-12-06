// What differs between Windows, Linux and macOS, behind a few small interfaces that each
// program fills in when it starts: where settings are kept, how letters are drawn, how
// pictures are read and written, and the music. Everything in core/ goes through here.
using System;
using System.Collections.Generic;
using System.IO;

namespace AsciiSS
{
    /// <summary>Settings as text, in groups with a path: "tube", "reef", "profiles/Green phosphor".
    /// The registry on Windows, a file elsewhere.</summary>
    public interface ISettingsStore
    {
        /// <summary>Whether anything has been saved at all.</summary>
        bool Any();
        /// <summary>The values of a group, or null if there is none.</summary>
        Dictionary<string, string> Read(string path);
        /// <summary>Puts these values in a group, in place of the ones it had.</summary>
        void Write(string path, IDictionary<string, string> values);
        /// <summary>The names of the groups under a path, such as the profiles.</summary>
        IEnumerable<string> Children(string path);
        void Delete(string path);
    }

    /// <summary>Draws letters for the glyph atlas.</summary>
    public interface IFontRasterizer
    {
        /// <summary>Draws the printable ASCII characters 33 to 126, white on black, one cell each, into
        /// <paramref name="alpha"/> (one byte per pixel, rows <paramref name="rowWidth"/> wide), the
        /// character c at x = (c - 32) * cw. A letter goes in a box <paramref name="glyphH"/> high and half
        /// as wide, stretched to the cell's width, in the middle of the cell's height. Returns the
        /// name of the typeface used.</summary>
        string Draw(string font, int cw, int ch, int glyphH, bool crisp, byte[] alpha, int rowWidth);

        /// <summary>The typefaces whose letters are all as wide, by name.</summary>
        string[] Monospace();
    }

    /// <summary>Music for the animations that have some.</summary>
    public interface IMusic
    {
        void Start(float volume);
        /// <summary>Fades out over this many seconds, and returns when it is quiet.</summary>
        void Stop(float seconds);
    }

    /// <summary>A picture: RGBA, 4 bytes per pixel, rows from the top.</summary>
    public sealed class Image
    {
        public int Width, Height;
        public byte[] Rgba;
    }

    public static class Platform
    {
        public static ISettingsStore Store = new MemoryStore();
        public static IFontRasterizer Fonts;
        /// <summary>Null where there is no music.</summary>
        public static IMusic Music;

        /// <summary>Writes pixels (0xAARRGGBB, rows from the top) to a PNG file.</summary>
        public static Action<int[], int, int, string> SavePng = Png.Save;

        /// <summary>Reads a PNG or JPEG file; null where it cannot.</summary>
        public static Func<string, Image> LoadImage = path => null;

        /// <summary>The log, the shader library and so on.</summary>
        public static string DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsciiSS");

        /// <summary>The typeface that the picture tube starts with.</summary>
        public static string DefaultFont =
            Environment.OSVersion.Platform == PlatformID.Win32NT ? "Cascadia Mono SemiBold"
            : File.Exists("/System/Library/Fonts/Menlo.ttc") ? "Menlo"
            : "DejaVu Sans Mono";

        /// <summary>Keeps a secret, such as the Shadertoy API key, for this user; the same bytes where
        /// there is no way to.</summary>
        public static Func<byte[], byte[]> Protect = b => b, Unprotect = b => b;

        /// <summary>Settings of the programs this one replaced, the first time it runs; Windows only.</summary>
        public static Action<Config> ImportOld;

        /// <summary>An OpenGL context of its own, current on the calling thread, for a shader scene where
        /// the screen is drawn on the CPU; null where there is none.</summary>
        public static Func<IGlContext> HiddenGl = () => null;

        /// <summary>The program's version, for the command line.</summary>
        public static string Version = "";
    }

    /// <summary>An OpenGL context that someone made for us, with its entry points.</summary>
    public interface IGlContext : IDisposable
    {
        GlApi Api { get; }
    }

    /// <summary>Settings that are not kept anywhere: until the program has a store of its own.</summary>
    sealed class MemoryStore : ISettingsStore
    {
        readonly Dictionary<string, Dictionary<string, string>> groups = new Dictionary<string, Dictionary<string, string>>(StringComparer.OrdinalIgnoreCase);

        public bool Any() => groups.Count > 0;
        public Dictionary<string, string> Read(string path) => groups.TryGetValue(path, out var g) ? new Dictionary<string, string>(g, StringComparer.OrdinalIgnoreCase) : null;
        public void Write(string path, IDictionary<string, string> values) => groups[path] = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);

        public IEnumerable<string> Children(string path)
        {
            var list = new List<string>();
            foreach (string k in groups.Keys)
            {
                if (k.StartsWith(path + "/", StringComparison.OrdinalIgnoreCase)) list.Add(k.Substring(path.Length + 1));
            }
            return list;
        }

        public void Delete(string path) => groups.Remove(path);
    }
}
