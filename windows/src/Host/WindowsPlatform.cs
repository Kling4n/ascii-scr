// What is Windows' own in the shared code (core/Host/Platform.cs): settings in the
// registry under HKEY_CURRENT_USER\Software\AsciiSS, letters drawn with GDI+, pictures
// read and written with GDI+, the API key kept with DPAPI, and the music through Media
// Foundation and waveOut.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace AsciiSS
{
    static class WindowsPlatform
    {
        public static void Install()
        {
            Platform.DataFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AsciiSS");
            Platform.Store = new RegistryStore(@"Software\AsciiSS");
            Platform.Fonts = new GdiFonts();
            Platform.Music = Reef.Music.Shared;
            Platform.SavePng = SavePng;
            Platform.LoadImage = LoadImage;
            Platform.Protect = b => ProtectedData.Protect(b, null, DataProtectionScope.CurrentUser);
            Platform.Unprotect = b => ProtectedData.Unprotect(b, null, DataProtectionScope.CurrentUser);
            Platform.ImportOld = ImportOld;
            Platform.HiddenGl = HiddenWgl.Create;
            Platform.DefaultFont = "Cascadia Mono SemiBold";
        }

        static void SavePng(int[] pixels, int w, int h, string path)
        {
            using (var bmp = new Bitmap(w, h, PixelFormat.Format32bppRgb))
            {
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
                try
                {
                    for (int y = 0; y < h; y++) Marshal.Copy(pixels, y * w, data.Scan0 + y * data.Stride, w);
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
                bmp.Save(path, ImageFormat.Png);
            }
        }

        static AsciiSS.Image LoadImage(string path)
        {
            using (var bmp = new Bitmap(path))
            {
                int w = bmp.Width, h = bmp.Height;
                var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                var row = new byte[w * 4];
                var rgba = new byte[w * h * 4];
                try
                {
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                        int o = y * w * 4;
                        for (int x = 0; x < w; x++)
                        {
                            rgba[o + x * 4] = row[x * 4 + 2];
                            rgba[o + x * 4 + 1] = row[x * 4 + 1];
                            rgba[o + x * 4 + 2] = row[x * 4];
                            rgba[o + x * 4 + 3] = row[x * 4 + 3];
                        }
                    }
                }
                finally
                {
                    bmp.UnlockBits(data);
                }
                return new AsciiSS.Image { Width = w, Height = h, Rgba = rgba };
            }
        }

        /// <summary>The settings of the separate Norrsken and ASCII Reef screen savers, where there
        /// are some and nothing of this one's yet.</summary>
        static void ImportOld(Config c)
        {
            void From(string keyPath, Values into, params (string from, string to)[] names)
            {
                using (var key = Registry.CurrentUser.OpenSubKey(keyPath))
                {
                    if (key == null) return;
                    foreach (var (from, to) in names)
                    {
                        if (!(key.GetValue(from) is int v)) continue;
                        switch (into.Section.Find(to))
                        {
                            case Toggle _: into.Set(to, v != 0); break;
                            case Slider _: into.Set(to, v / 100f); break;
                            case Choice _ when to == "legs": into.Set(to, v != 0 ? "outline" : "strokes"); break;
                            case Choice _ when to == "rasterization": into.Set(to, v != 0 ? "scanlines" : "none"); break;
                        }
                    }
                }
            }
            From(@"Software\Norrsken", c.Tube, ("bloom", "bloom"), ("afterglow", "burnIn"), ("scanlines", "rasterization"));
            From(@"Software\AsciiReef", c.Anims["reef"], ("music", "music"), ("volume", "volume"), ("hud", "hud"),
                 ("lowest", "lowest"), ("fish", "fish"), ("crab", "crab"), ("outline", "legs"));
        }
    }

    /// <summary>Settings as strings in the registry: the group "profiles/Green phosphor" is the key
    /// Software\AsciiSS\profiles\Green phosphor.</summary>
    sealed class RegistryStore : ISettingsStore
    {
        readonly string root;

        public RegistryStore(string root)
        {
            this.root = root;
        }

        string Key(string path) => string.IsNullOrEmpty(path) ? root : root + "\\" + path.Replace('/', '\\');

        public bool Any()
        {
            using (var key = Registry.CurrentUser.OpenSubKey(root)) return key != null;
        }

        public Dictionary<string, string> Read(string path)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Key(path)))
            {
                if (key == null) return null;
                var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
                foreach (string name in key.GetValueNames())
                {
                    if (key.GetValue(name) is string s) d[name] = s;
                }
                return d;
            }
        }

        public void Write(string path, IDictionary<string, string> values)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key(path)))
            {
                foreach (string k in key.GetValueNames()) key.DeleteValue(k);
                foreach (var kv in values) key.SetValue(kv.Key, kv.Value, RegistryValueKind.String);
            }
        }

        public IEnumerable<string> Children(string path)
        {
            using (var key = Registry.CurrentUser.OpenSubKey(Key(path)))
            {
                return key == null ? new string[0] : key.GetSubKeyNames();
            }
        }

        public void Delete(string path)
        {
            int cut = path.LastIndexOf('/');
            using (var key = Registry.CurrentUser.OpenSubKey(Key(cut < 0 ? "" : path.Substring(0, cut)), true))
            {
                key?.DeleteSubKeyTree(cut < 0 ? path : path.Substring(cut + 1), false);
            }
        }
    }

    /// <summary>Letters drawn with GDI+, from the installed typefaces.</summary>
    sealed class GdiFonts : IFontRasterizer
    {
        static readonly string[] Fallbacks = { "Cascadia Mono SemiBold", "Cascadia Mono", "Consolas", "Lucida Console", "Courier New" };

        public string Draw(string font, int cw, int ch, int glyphH, bool crisp, byte[] alpha, int rowWidth)
        {
            FontFamily family = Family(font, out FontStyle style);
            var fmt = (StringFormat)StringFormat.GenericTypographic.Clone();
            fmt.FormatFlags |= StringFormatFlags.NoClip | StringFormatFlags.MeasureTrailingSpaces;

            // a letter is drawn in a box glyphH high and half as wide, which is then stretched to the
            // width of the cell, in the middle of the cell's height
            float advance = glyphH / 2f;
            float ratio;
            using (var probe = new Font(family, 100, style, GraphicsUnit.Pixel))
            using (var scratch = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(scratch))
            {
                float w10 = g.MeasureString("0000000000", probe, PointF.Empty, fmt).Width;
                ratio = w10 > 10 ? w10 / 1000 : 0.6f;
            }
            float size = advance / ratio;
            float stretch = cw / advance;
            using (var font2 = new Font(family, size, style, GraphicsUnit.Pixel))
            using (var bmp = new Bitmap(cw, ch, PixelFormat.Format32bppArgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.TextRenderingHint = crisp ? TextRenderingHint.SingleBitPerPixelGridFit : TextRenderingHint.AntiAlias;
                float em = family.GetEmHeight(style);
                float ascent = size * family.GetCellAscent(style) / em;
                float descent = size * family.GetCellDescent(style) / em;
                float boxTop = (float)Math.Round((ch - glyphH) / 2f, MidpointRounding.AwayFromZero);
                float baselineUp = (float)Math.Round((glyphH - (ascent + descent)) / 2 + descent, MidpointRounding.AwayFromZero);
                float top = boxTop + glyphH - baselineUp - ascent;
                var row = new byte[cw * 4];
                for (int i = 1; i < 95; i++)
                {
                    // each letter in a bitmap of its own, so that nothing spills into the next cell
                    g.ResetTransform();
                    g.Clear(Color.Black);
                    g.ScaleTransform(stretch, 1);
                    g.DrawString(((char)(32 + i)).ToString(), font2, Brushes.White, 0, top, fmt);
                    g.Flush();
                    var data = bmp.LockBits(new Rectangle(0, 0, cw, ch), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    try
                    {
                        for (int y = 0; y < ch; y++)
                        {
                            Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                            for (int x = 0; x < cw; x++) alpha[y * rowWidth + i * cw + x] = row[x * 4 + 2]; // red, in BGRA
                        }
                    }
                    finally
                    {
                        bmp.UnlockBits(data);
                    }
                }
            }
            return family.Name;
        }

        static FontFamily Family(string name, out FontStyle style)
        {
            var installed = new InstalledFontCollection().Families;
            foreach (string n in new[] { name }.Concat(Fallbacks))
            {
                var f = installed.FirstOrDefault(x => string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase));
                if (f == null) continue;
                if (f.IsStyleAvailable(FontStyle.Regular)) { style = FontStyle.Regular; return f; }
                if (f.IsStyleAvailable(FontStyle.Bold)) { style = FontStyle.Bold; return f; }
            }
            style = FontStyle.Regular;
            return FontFamily.GenericMonospace;
        }

        string[] monospace;

        public string[] Monospace()
        {
            if (monospace != null) return monospace;
            var list = new List<string>();
            var fmt = StringFormat.GenericTypographic;
            using (var bmp = new Bitmap(1, 1))
            using (var g = Graphics.FromImage(bmp))
            {
                foreach (var f in new InstalledFontCollection().Families)
                {
                    try
                    {
                        if (f.Name.StartsWith("@")) continue;
                        FontStyle style = f.IsStyleAvailable(FontStyle.Regular) ? FontStyle.Regular : FontStyle.Bold;
                        if (!f.IsStyleAvailable(style)) continue;
                        using (var font = new Font(f, 40, style, GraphicsUnit.Pixel))
                        {
                            float wi = g.MeasureString("iiiiiiiiii", font, PointF.Empty, fmt).Width;
                            float ww = g.MeasureString("WWWWWWWWWW", font, PointF.Empty, fmt).Width;
                            float w0 = g.MeasureString("0000000000", font, PointF.Empty, fmt).Width;
                            if (ww > 0 && Math.Abs(wi - ww) / ww < 0.02f && Math.Abs(w0 - ww) / ww < 0.02f) list.Add(f.Name);
                        }
                    }
                    catch
                    {
                        // a broken font: leave it out
                    }
                }
            }
            return monospace = list.ToArray();
        }
    }
}
