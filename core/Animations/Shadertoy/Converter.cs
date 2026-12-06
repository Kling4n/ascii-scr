// From pixels to characters. Each cell of the grid covers a few pixels of the shader's
// picture (4 across and about 8 down). Where they are all about as bright, the cell
// gets a character as dense as the light: ' . : - = + * # % @'. Where there is a shape
// in them, an edge or a line, it gets the character whose own shape is most like it
// ('/' for a slope, '_' for a floor, '(' for a curve), with the colour of the bright
// part, and the colour of the dark part goes into the light behind. A character is
// only changed when another is clearly better, so that the picture does not shimmer.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace AsciiSS.Shadertoy
{
    /// <summary>The characters to choose from, with their shapes sampled on the grid the picture is.</summary>
    sealed class Glyphs
    {
        public const string Mixed = ".,:;'\"`^-_~=+*<>/\\|()[]{}!?ilrtcvxzonuaeLTJIYVXCOQ08#%&@$";
        public const string Symbols = "!\"#$%&'()*+,-./:;<=>?@[\\]^_`{|}~";
        public static readonly string All = new string(Enumerable.Range(33, 94).Select(c => (char)c).ToArray());

        public readonly int Sx, Sy, N;
        /// <summary>The characters for shapes, as ASCII codes.</summary>
        public readonly byte[] Shape;
        /// <summary>Per shape character, N values: its coverage less its mean, scaled to length 1.</summary>
        public readonly float[] Unit;
        /// <summary>Per shape character, N values: how much of each sample it covers, 0 to 1.</summary>
        public readonly float[] Cover;
        /// <summary>Characters for an even light, from faint to dense.</summary>
        public readonly byte[] Ramp;
        /// <summary>How dense each of those is, the densest 1.</summary>
        public readonly float[] Level;
        public readonly int[] ShapeIndex = new int[128], RampIndex = new int[128];

        static readonly Dictionary<string, Glyphs> cache = new Dictionary<string, Glyphs>();

        public static Glyphs For(int sx, int sy, string set)
        {
            string chars = set == "all" ? All : set == "symbols" ? Symbols : Mixed;
            string key = sx + "x" + sy + "/" + set;
            lock (cache)
            {
                if (!cache.TryGetValue(key, out Glyphs g)) cache[key] = g = new Glyphs(sx, sy, chars);
                return g;
            }
        }

        Glyphs(int sx, int sy, string chars)
        {
            Sx = sx;
            Sy = sy;
            N = sx * sy;
            const int k = 6;
            var atlas = GlyphAtlas.For(new GridLayout { CellW = sx * k, CellH = sy * k, GlyphH = sy * k }, null, null);
            var codes = chars.Distinct().Where(c => c > 32 && c < 127).Select(c => (byte)c).ToList();
            var covers = new List<float[]>();
            var means = new List<float>();
            foreach (byte c in codes)
            {
                var cov = new float[N];
                int slot = c - 32;
                for (int gy = 0; gy < sy; gy++)
                {
                    for (int gx = 0; gx < sx; gx++)
                    {
                        float sum = 0;
                        for (int y = 0; y < k; y++)
                        {
                            int row = (gy * k + y) * atlas.Width + slot * atlas.CellW + gx * k;
                            for (int x = 0; x < k; x++) sum += atlas.Alpha[row + x];
                        }
                        cov[gy * sx + gx] = sum / (k * k * 255f);
                    }
                }
                covers.Add(cov);
                means.Add(cov.Average());
            }

            // shapes: every character that has one
            var shape = new List<int>();
            for (int i = 0; i < codes.Count; i++)
            {
                float m = means[i], norm = (float)Math.Sqrt(covers[i].Sum(v => (v - m) * (v - m)));
                if (norm > 0.05f) shape.Add(i);
            }
            Shape = shape.Select(i => codes[i]).ToArray();
            Unit = new float[Shape.Length * N];
            Cover = new float[Shape.Length * N];
            for (int s = 0; s < shape.Count; s++)
            {
                var cov = covers[shape[s]];
                float m = means[shape[s]], norm = (float)Math.Sqrt(cov.Sum(v => (v - m) * (v - m)));
                for (int i = 0; i < N; i++)
                {
                    Unit[s * N + i] = (cov[i] - m) / norm;
                    Cover[s * N + i] = cov[i];
                }
            }

            // the ramp: a dozen or so steps of density, each the character nearest to it
            float top = means.Count > 0 ? means.Max() : 1;
            var ramp = new List<int>();
            const int steps = 14;
            for (int s = 1; s <= steps; s++)
            {
                float want = top * s / steps;
                int best = -1;
                for (int i = 0; i < codes.Count; i++)
                {
                    if (ramp.Contains(i)) continue;
                    if (best < 0 || Math.Abs(means[i] - want) < Math.Abs(means[best] - want)) best = i;
                }
                if (best >= 0 && (ramp.Count == 0 || means[best] > means[ramp[ramp.Count - 1]])) ramp.Add(best);
            }
            Ramp = ramp.Select(i => codes[i]).ToArray();
            Level = ramp.Select(i => means[i] / top).ToArray();

            for (int c = 0; c < 128; c++)
            {
                ShapeIndex[c] = Array.IndexOf(Shape, (byte)c);
                RampIndex[c] = Array.IndexOf(Ramp, (byte)c);
            }
        }
    }

    sealed class Converter
    {
        /// <summary>shape: characters by shape and light; ramp: by light alone.</summary>
        public bool Shapes = true;
        public float Contrast = 1.2f, Colour = 1.6f, Backlight = 0.25f;

        readonly float[] curve = new float[256];

        static byte B8(float x) => (byte)(Math.Min(Math.Max(x, 0), 1) * 255 + 0.5f);

        /// <summary>Fills <paramref name="cells"/> and <paramref name="light"/> (4 bytes a cell, the light as
        /// square roots) from <paramref name="px"/>: RGBA, rows from the bottom, <paramref name="g"/>.Sx pixels
        /// across a cell and Sy down. <paramref name="prev"/> holds the characters last chosen.</summary>
        public int Convert(byte[] px, int W, int H, Glyphs g, int cols, int rows, byte[] cells, byte[] light, byte[] prev)
        {
            for (int i = 0; i < 256; i++) curve[i] = Math.Min(Math.Max(0.5f + (i / 255f - 0.5f) * Contrast, 0), 1);
            int N = g.N, sx = g.Sx, sy = g.Sy, shapes = g.Shape.Length;
            bool useShapes = Shapes && shapes > 0;
            float colour = Colour, back = Backlight;
            int count = 0;
            Parallel.For(0, rows, () => 0, (cy, state, local) =>
            {
                var l = new float[N];
                var rr = new float[N];
                var gg = new float[N];
                var bb = new float[N];
                for (int cx = 0; cx < cols; cx++)
                {
                    float sum = 0, sr = 0, sg = 0, sb = 0;
                    for (int j = 0; j < sy; j++)
                    {
                        int py = Math.Max(H - 1 - (cy * sy + j), 0);
                        for (int i = 0; i < sx; i++)
                        {
                            int x = Math.Min(cx * sx + i, W - 1);
                            int o = (py * W + x) * 4;
                            float r = curve[px[o]], gr = curve[px[o + 1]], b = curve[px[o + 2]];
                            int s = j * sx + i;
                            rr[s] = r;
                            gg[s] = gr;
                            bb[s] = b;
                            float lum = 0.2126f * r + 0.7152f * gr + 0.0722f * b;
                            l[s] = lum;
                            sum += lum;
                            sr += r;
                            sg += gr;
                            sb += b;
                        }
                    }
                    float m = sum / N;
                    float e2 = 0;
                    for (int s = 0; s < N; s++) e2 += (l[s] - m) * (l[s] - m);

                    int cell = cy * cols + cx;
                    byte was = prev[cell];
                    byte glyph = 0;
                    float ir = sr / N, ig = sg / N, ib = sb / N;
                    float br = ir, bg = ig, bbk = ib;
                    bool shaped = false;

                    if (useShapes && e2 > N * 0.0025f)
                    {
                        int best = -1;
                        float bestS = 0;
                        for (int k = 0; k < shapes; k++)
                        {
                            float d = 0;
                            int u = k * N;
                            for (int s = 0; s < N; s++) d += l[s] * g.Unit[u + s];
                            if (d > bestS)
                            {
                                bestS = d;
                                best = k;
                            }
                        }
                        // a shape that explains a good part of what is in the cell
                        if (best >= 0 && bestS * bestS > 0.3f * e2)
                        {
                            int pk = was < 128 ? g.ShapeIndex[was] : -1;
                            if (pk >= 0 && pk != best)
                            {
                                float d = 0;
                                for (int s = 0; s < N; s++) d += l[s] * g.Unit[pk * N + s];
                                if (d >= 0.85f * bestS) best = pk;
                            }
                            glyph = g.Shape[best];
                            shaped = true;
                            float wi = 0, wb = 0;
                            ir = ig = ib = br = bg = bbk = 0;
                            for (int s = 0; s < N; s++)
                            {
                                float c = g.Cover[best * N + s];
                                wi += c;
                                wb += 1 - c;
                                ir += c * rr[s];
                                ig += c * gg[s];
                                ib += c * bb[s];
                                br += (1 - c) * rr[s];
                                bg += (1 - c) * gg[s];
                                bbk += (1 - c) * bb[s];
                            }
                            wi = Math.Max(wi, 1e-4f);
                            wb = Math.Max(wb, 1e-4f);
                            ir /= wi;
                            ig /= wi;
                            ib /= wi;
                            br /= wb;
                            bg /= wb;
                            bbk /= wb;
                        }
                    }
                    if (!shaped && m >= 0.045f && g.Ramp.Length > 0)
                    {
                        int q = 0;
                        for (int k = 1; k < g.Ramp.Length; k++)
                        {
                            if (Math.Abs(g.Level[k] - m) < Math.Abs(g.Level[q] - m)) q = k;
                        }
                        int pq = was < 128 ? g.RampIndex[was] : -1;
                        if (pq >= 0 && pq != q && Math.Abs(g.Level[pq] - m) < 0.07f) q = pq;
                        glyph = g.Ramp[q];
                    }

                    int o4 = cell * 4;
                    cells[o4] = B8(ir * colour);
                    cells[o4 + 1] = B8(ig * colour);
                    cells[o4 + 2] = B8(ib * colour);
                    cells[o4 + 3] = glyph > 32 ? (byte)(glyph - 32) : (byte)0;
                    light[o4] = B8((float)Math.Sqrt(Math.Max(br * back, 0)));
                    light[o4 + 1] = B8((float)Math.Sqrt(Math.Max(bg * back, 0)));
                    light[o4 + 2] = B8((float)Math.Sqrt(Math.Max(bbk * back, 0)));
                    light[o4 + 3] = 255;
                    prev[cell] = glyph;
                    if (glyph > 32) local++;
                }
                return local;
            }, local => System.Threading.Interlocked.Add(ref count, local));
            return count;
        }
    }
}
