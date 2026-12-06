// The cell layout and the glyph atlas, from the ASCII Reef port (Sources/AsciiReef/
// Renderer.swift, MIT), with a choice of typeface, size, width and line spacing, and
// crisp low-resolution letters.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Drawing.Text;
using System.Linq;
using System.Runtime.InteropServices;

namespace AsciiSS
{
    /// <summary>How the character grid sits on a target of a given size in pixels.</summary>
    public sealed class GridLayout
    {
        public int CellW, CellH, Cols, Rows, Width, Height, OriginX, OriginY;
        /// <summary>The height of a letter's box in the cell, without the line spacing. Before it is
        /// stretched by the width setting, the box is half as wide as it is high.</summary>
        public int GlyphH;
        /// <summary>Set by the last <see cref="Update"/> that changed the cells.</summary>
        public bool CellChanged;
        int minCols, minRows;
        float scaling, widthK, spacing;

        public float CellAspect => CellW > 0 ? (float)CellH / CellW : 2;
        public bool Ready => CellW > 0 && Cols >= 8 && Rows >= 4;

        /// <summary>Chooses cells for a target of the given size: at least about <paramref name="minCols"/>
        /// columns and <paramref name="minRows"/> rows, whichever asks for smaller cells, then scaled.
        /// Returns false if nothing changed.</summary>
        public bool Update(int w, int h, int minCols, int minRows, float scaling = 1, float width = 1, float spacing = 0)
        {
            CellChanged = false;
            if (w < 16 || h < 16) return false;
            if (w == Width && h == Height && CellW > 0 && minCols == this.minCols && minRows == this.minRows
                && scaling == this.scaling && width == widthK && spacing == this.spacing)
            {
                return false;
            }
            Width = w;
            Height = h;
            this.minCols = minCols;
            this.minRows = minRows;
            this.scaling = scaling;
            widthK = width;
            this.spacing = spacing;
            double cwd = Math.Min(w / (double)minCols, h / (double)minRows / 2) * scaling;
            int cw0 = Math.Max((int)Math.Round(cwd, MidpointRounding.AwayFromZero), 4);
            int cw = Math.Max((int)Math.Round(cw0 * width, MidpointRounding.AwayFromZero), 3);
            int gh = cw0 * 2;
            int ch = Math.Max((int)Math.Round(gh * (1 + spacing), MidpointRounding.AwayFromZero), 6);
            CellChanged = cw != CellW || ch != CellH || gh != GlyphH;
            CellW = cw;
            CellH = ch;
            GlyphH = gh;
            Cols = (w + cw - 1) / cw;
            Rows = (h + ch - 1) / ch;
            OriginX = (int)Math.Round((w - Cols * cw) / 2.0, MidpointRounding.AwayFromZero);
            OriginY = (int)Math.Round((h - Rows * ch) / 2.0, MidpointRounding.AwayFromZero);
            return true;
        }
    }

    /// <summary>The 95 printable ASCII characters side by side, white on black, one cell each.</summary>
    public sealed class GlyphAtlas
    {
        public const int Slots = 96;
        public const string DefaultFont = "Cascadia Mono SemiBold";
        public readonly int CellW, CellH, Width;
        /// <summary>coverage, one byte per pixel, rows of <see cref="Width"/></summary>
        public readonly byte[] Alpha;
        public readonly string FontName;
        /// <summary>What it was made from: an atlas with the same key is the same atlas.</summary>
        public readonly string Key;

        static readonly string[] Fallbacks =
        {
            DefaultFont, "Cascadia Mono", "Consolas", "Lucida Console", "Courier New",
        };

        /// <summary>The atlas for cells of this layout, with the letters as the picture tube has them;
        /// <paramref name="old"/> if that is the same one.</summary>
        public static GlyphAtlas For(GridLayout L, TubeLook look, GlyphAtlas old)
        {
            int cw, ch, gh;
            bool crisp = look != null && look.PixelFont;
            if (crisp)
            {
                // 8 x 16 dots, as on an old PC
                gh = 16;
                cw = Math.Max((int)Math.Round(8 * look.FontWidth, MidpointRounding.AwayFromZero), 4);
                ch = (int)Math.Round(16 * (1 + look.LineSpacing), MidpointRounding.AwayFromZero);
            }
            else
            {
                cw = L.CellW;
                ch = L.CellH;
                gh = L.GlyphH;
            }
            string font = look?.Font ?? DefaultFont;
            string key = cw + "x" + ch + "/" + gh + "/" + font + "/" + crisp;
            return old != null && old.Key == key ? old : new GlyphAtlas(cw, ch, gh, font, crisp, key);
        }

        GlyphAtlas(int cw, int ch, int glyphH, string font, bool crisp, string key)
        {
            CellW = cw;
            CellH = ch;
            Width = cw * Slots;
            Alpha = new byte[Width * ch];
            Key = key;

            FontFamily family = Family(font, out FontStyle style);
            FontName = family.Name;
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
                            for (int x = 0; x < cw; x++) Alpha[y * Width + i * cw + x] = row[x * 4 + 2]; // red, in BGRA
                        }
                    }
                    finally
                    {
                        bmp.UnlockBits(data);
                    }
                }
            }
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

        static string[] monospace;

        /// <summary>The installed typefaces whose letters are all as wide, by name.</summary>
        public static string[] Monospace()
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
