// What is the same on Linux and macOS in the shared code (core/Host/Platform.cs): settings
// in a text file, letters drawn with stb_truetype from the system's typefaces, and
// pictures read with stb_image.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using StbImageSharp;
using StbTrueTypeSharp;

namespace AsciiSS
{
    static class UnixPlatform
    {
        public static bool Mac => File.Exists("/System/Library/CoreServices/SystemVersion.plist");

        static string Home => Environment.GetEnvironmentVariable("HOME") ?? Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);

        /// <summary>Where the settings file goes: ~/.config/asciiss on Linux, ~/Library/Application Support/AsciiSS on macOS.
        /// On macOS the screen saver runs in the sandbox of legacyScreenSaver, where that folder is in its
        /// container; once the saver has run, the command line uses the same one.</summary>
        public static string ConfigFolder
        {
            get
            {
                if (Mac)
                {
                    string saver = Path.Combine(Home, "Library", "Containers", "com.apple.ScreenSaver.Engine.legacyScreenSaver",
                                                "Data", "Library", "Application Support", "AsciiSS");
                    return Directory.Exists(saver) ? saver : Path.Combine(Home, "Library", "Application Support", "AsciiSS");
                }
                string xdg = Environment.GetEnvironmentVariable("XDG_CONFIG_HOME");
                return Path.Combine(string.IsNullOrEmpty(xdg) ? Path.Combine(Home, ".config") : xdg, "asciiss");
            }
        }

        /// <summary>The log and the shader library: ~/.local/share/asciiss on Linux, the settings folder on macOS.</summary>
        public static string DataFolder
        {
            get
            {
                if (Mac) return ConfigFolder;
                string xdg = Environment.GetEnvironmentVariable("XDG_DATA_HOME");
                return Path.Combine(string.IsNullOrEmpty(xdg) ? Path.Combine(Home, ".local", "share") : xdg, "asciiss");
            }
        }

        public static string SettingsFile => Path.Combine(ConfigFolder, "settings.ini");

        /// <param name="configFolder">where the settings are, if not the usual place (the macOS saver says)</param>
        public static void Install(string configFolder = null)
        {
            string config = configFolder ?? ConfigFolder;
            Platform.DataFolder = configFolder ?? DataFolder;
            Platform.Store = new FileStore(Path.Combine(config, "settings.ini"));
            Platform.Fonts = new StbFonts();
            Platform.LoadImage = LoadImage;
            Platform.DefaultFont = Mac ? "Menlo" : "DejaVu Sans Mono";
            Platform.Version = typeof(UnixPlatform).Assembly.GetName().Version?.ToString(3) ?? "";
            Platform.HiddenGl = Mac ? HiddenCgl.Create : HiddenGlx.Create;
            CommandLine.Slash = false;
        }

        static Image LoadImage(string path)
        {
            using (var f = File.OpenRead(path))
            {
                var r = ImageResult.FromStream(f, ColorComponents.RedGreenBlueAlpha);
                return new Image { Width = r.Width, Height = r.Height, Rgba = r.Data };
            }
        }
    }

    /// <summary>The settings in a file like an .ini: a [group] and then key = value lines. The
    /// profiles are the groups [profiles/Name].</summary>
    sealed class FileStore : ISettingsStore
    {
        const string Header =
            "# The ASCII screen saver's settings. Every setting, and what it can be: asciiss list\n" +
            "# A line can be changed here, or on the command line for one run: asciiss -set tube.bloom=0.8\n";

        readonly string path;
        readonly object gate = new object();
        List<(string Name, Dictionary<string, string> Values)> groups;
        DateTime readAt;

        public FileStore(string path)
        {
            this.path = path;
        }

        public string Path => path;

        void Load()
        {
            DateTime stamp = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue;
            if (groups != null && stamp == readAt) return;
            readAt = stamp;
            groups = new List<(string, Dictionary<string, string>)>();
            if (stamp == DateTime.MinValue) return;
            Dictionary<string, string> current = null;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                if (line[0] == '[' && line.EndsWith("]"))
                {
                    string name = line.Substring(1, line.Length - 2).Trim();
                    current = Find(name);
                    if (current == null)
                    {
                        current = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                        groups.Add((name, current));
                    }
                    continue;
                }
                int eq = line.IndexOf('=');
                if (eq <= 0 || current == null) continue;
                current[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
        }

        Dictionary<string, string> Find(string name) =>
            groups.FirstOrDefault(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)).Values;

        void Save()
        {
            var sb = new StringBuilder(Header);
            foreach (var (name, values) in groups)
            {
                sb.Append('\n').Append('[').Append(name).Append("]\n");
                foreach (var kv in values) sb.Append(kv.Key).Append(" = ").Append(kv.Value.Replace("\n", " ")).Append('\n');
            }
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path));
            string tmp = path + ".tmp";
            File.WriteAllText(tmp, sb.ToString(), new UTF8Encoding(false));
            File.Move(tmp, path, true);
            readAt = File.GetLastWriteTimeUtc(path);
        }

        public bool Any()
        {
            lock (gate)
            {
                Load();
                return groups.Count > 0;
            }
        }

        public Dictionary<string, string> Read(string name)
        {
            lock (gate)
            {
                Load();
                var g = Find(name);
                return g == null ? null : new Dictionary<string, string>(g, StringComparer.OrdinalIgnoreCase);
            }
        }

        public void Write(string name, IDictionary<string, string> values)
        {
            lock (gate)
            {
                Load();
                var copy = new Dictionary<string, string>(values, StringComparer.OrdinalIgnoreCase);
                int i = groups.FindIndex(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) groups[i] = (groups[i].Name, copy);
                else groups.Add((name, copy));
                Save();
            }
        }

        public IEnumerable<string> Children(string name)
        {
            lock (gate)
            {
                Load();
                return groups.Where(g => g.Name.StartsWith(name + "/", StringComparison.OrdinalIgnoreCase))
                             .Select(g => g.Name.Substring(name.Length + 1)).ToList();
            }
        }

        public void Delete(string name)
        {
            lock (gate)
            {
                Load();
                if (groups.RemoveAll(g => string.Equals(g.Name, name, StringComparison.OrdinalIgnoreCase)) > 0) Save();
            }
        }
    }

    /// <summary>Letters drawn with stb_truetype, from a typeface file found by name: with fontconfig on
    /// Linux, among the system's typefaces on macOS.</summary>
    sealed class StbFonts : IFontRasterizer
    {
        readonly Dictionary<string, (StbTrueType.stbtt_fontinfo Font, string Name)> loaded = new Dictionary<string, (StbTrueType.stbtt_fontinfo, string)>(StringComparer.OrdinalIgnoreCase);

        public unsafe string Draw(string font, int cw, int ch, int glyphH, bool crisp, byte[] alpha, int rowWidth)
        {
            var (info, name) = Load(font);
            if (info == null) return "none";
            // the size at which a 0 is half as wide as the box is high, stretched to the cell's width
            float advance = glyphH / 2f;
            int adv0, lsb0, ascent, descent, gap;
            StbTrueType.stbtt_GetCodepointHMetrics(info, '0', &adv0, &lsb0);
            StbTrueType.stbtt_GetFontVMetrics(info, &ascent, &descent, &gap);
            float scale = advance / Math.Max(adv0, 1);
            float stretch = cw / advance;
            float asc = ascent * scale, desc = -descent * scale;
            float boxTop = (float)Math.Round((ch - glyphH) / 2f, MidpointRounding.AwayFromZero);
            float baselineUp = (float)Math.Round((glyphH - (asc + desc)) / 2 + desc, MidpointRounding.AwayFromZero);
            int baseline = (int)(boxTop + glyphH - baselineUp);

            var bmp = new byte[(cw + 8) * (ch + 8) * 4];
            for (int c = 33; c < 127; c++)
            {
                int x0, y0, x1, y1;
                StbTrueType.stbtt_GetCodepointBitmapBoxSubpixel(info, c, scale * stretch, scale, 0, 0, &x0, &y0, &x1, &y1);
                int w = x1 - x0, h = y1 - y0;
                if (w <= 0 || h <= 0) continue;
                if (bmp.Length < w * h) bmp = new byte[w * h];
                Array.Clear(bmp, 0, w * h);
                fixed (byte* b = bmp) StbTrueType.stbtt_MakeCodepointBitmapSubpixel(info, b, w, h, w, scale * stretch, scale, 0, 0, c);
                int slot = (c - 32) * cw;
                for (int y = 0; y < h; y++)
                {
                    int ty = baseline + y0 + y;
                    if (ty < 0 || ty >= ch) continue;
                    for (int x = 0; x < w; x++)
                    {
                        int tx = x0 + x;
                        if (tx < 0 || tx >= cw) continue;
                        byte v = bmp[y * w + x];
                        if (crisp) v = v >= 128 ? (byte)255 : (byte)0;
                        int o = ty * rowWidth + slot + tx;
                        if (v > alpha[o]) alpha[o] = v;
                    }
                }
            }
            return name;
        }

        (StbTrueType.stbtt_fontinfo, string) Load(string font)
        {
            lock (loaded)
            {
                if (loaded.TryGetValue(font ?? "", out var got)) return got;
                (StbTrueType.stbtt_fontinfo, string) result = (null, null);
                foreach (var (file, index, name) in Candidates(font))
                {
                    try
                    {
                        byte[] data = File.ReadAllBytes(file);
                        int offset;
                        unsafe
                        {
                            fixed (byte* p = data) offset = StbTrueType.stbtt_GetFontOffsetForIndex(p, index);
                        }
                        if (offset < 0) continue;
                        var info = StbTrueType.CreateFont(data, offset);
                        if (info == null) continue;
                        result = (info, name);
                        break;
                    }
                    catch (Exception e)
                    {
                        Log.Write("font " + file + ": " + e.Message);
                    }
                }
                if (result.Item1 == null) Log.Write("no typeface for \"" + font + "\"");
                loaded[font ?? ""] = result;
                return result;
            }
        }

        // ---------------------------------------------------------------- finding typefaces

        IEnumerable<(string File, int Index, string Name)> Candidates(string font)
        {
            // a typeface file named by its path, as tube.font=/usr/share/fonts/TTF/Hack-Regular.ttf
            if (font != null && Path.IsPathRooted(font) && File.Exists(font)) yield return (font, 0, Path.GetFileNameWithoutExtension(font));
            if (UnixPlatform.Mac)
            {
                foreach (var c in MacFiles(font)) yield return c;
                foreach (var c in MacFiles("Menlo")) yield return c;
            }
            else
            {
                var m = FcMatch(font);
                if (m.File != null && Same(m.Name, font)) yield return m;
                var mono = FcMatch(UnixPlatform.Mac ? "Menlo" : "monospace");
                if (mono.File != null) yield return mono;
                if (m.File != null) yield return m;
            }
        }

        static bool Same(string family, string wanted) =>
            family != null && wanted != null && family.Split(',').Any(f =>
                wanted.StartsWith(f.Trim(), StringComparison.OrdinalIgnoreCase) || f.Trim().StartsWith(wanted, StringComparison.OrdinalIgnoreCase));

        static string Run(string program, string args)
        {
            try
            {
                var psi = new ProcessStartInfo(program, args) { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
                using (var p = Process.Start(psi))
                {
                    string output = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(5000);
                    return p.ExitCode == 0 ? output : null;
                }
            }
            catch (Exception e)
            {
                Log.Write(program + ": " + e.Message);
                return null;
            }
        }

        static (string File, int Index, string Name) FcMatch(string font)
        {
            string output = Run("fc-match", "-f \"%{file}\\n%{index}\\n%{family}\\n\" \"" + (font ?? "monospace").Replace("\"", "") + "\"");
            if (output == null) return (null, 0, null);
            var lines = output.Split('\n');
            if (lines.Length < 3 || !File.Exists(lines[0])) return (null, 0, null);
            int.TryParse(lines[1], out int index);
            return (lines[0], index, lines[2].Split(',')[0]);
        }

        static readonly string[] MacFolders =
        {
            "/System/Library/Fonts", "/System/Library/Fonts/Supplemental", "/Library/Fonts",
            "/System/Applications/Utilities/Terminal.app/Contents/Resources/Fonts",
        };

        static IEnumerable<(string, int, string)> MacFiles(string font)
        {
            if (string.IsNullOrWhiteSpace(font)) yield break;
            string want = Key(font);
            var folders = MacFolders.Concat(new[] { Path.Combine(Environment.GetEnvironmentVariable("HOME") ?? "", "Library", "Fonts") });
            foreach (string dir in folders)
            {
                if (!Directory.Exists(dir)) continue;
                string[] files;
                try
                {
                    files = Directory.GetFiles(dir);
                }
                catch
                {
                    continue;
                }
                // SF Mono is SFMono-Regular.otf, Menlo is Menlo.ttc, Courier New is Courier New.ttf
                foreach (string f in files.OrderBy(f => f.Length))
                {
                    string ext = Path.GetExtension(f).ToLowerInvariant();
                    if (ext != ".ttf" && ext != ".ttc" && ext != ".otf") continue;
                    string k = Key(Path.GetFileNameWithoutExtension(f));
                    if (k == want || k == want + "regular" || k == want.Replace("sfmono", "sfnsmono")) yield return (f, 0, font);
                }
            }
        }

        static string Key(string name) => new string(name.ToLowerInvariant().Where(char.IsLetterOrDigit).ToArray());

        string[] monospace;

        public string[] Monospace()
        {
            if (monospace != null) return monospace;
            if (UnixPlatform.Mac)
            {
                return monospace = new[] { "Menlo", "Monaco", "SF Mono", "Courier New", "Andale Mono", "PT Mono" }
                    .Where(n => MacFiles(n).Any()).ToArray();
            }
            string output = Run("fc-list", "\":spacing=mono\" family") ?? "";
            return monospace = output.Split('\n').Select(l => l.Split(',')[0].Trim()).Where(l => l.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(l => l, StringComparer.OrdinalIgnoreCase).ToArray();
        }
    }
}
