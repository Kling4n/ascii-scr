// The cell layout and the glyph atlas, from the ASCII Reef port (Sources/AsciiReef/
// Renderer.swift, MIT), with a choice of typeface, size, width and line spacing, and
// crisp low-resolution letters.
using System;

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
        public static string DefaultFont => Platform.DefaultFont;
        public readonly int CellW, CellH, Width;
        /// <summary>coverage, one byte per pixel, rows of <see cref="Width"/></summary>
        public readonly byte[] Alpha;
        public readonly string FontName;
        /// <summary>What it was made from: an atlas with the same key is the same atlas.</summary>
        public readonly string Key;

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
            FontName = Platform.Fonts.Draw(font, cw, ch, glyphH, crisp, Alpha, Width);
        }

        /// <summary>The installed typefaces whose letters are all as wide, by name.</summary>
        public static string[] Monospace() => Platform.Fonts.Monospace();
    }
}
