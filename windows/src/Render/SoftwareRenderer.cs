// The picture the GPU's grid pass makes, made on the CPU: for the small preview in the
// Screen Saver Settings dialog, for machines without a usable OpenGL, and for writing
// frames to files. It has the picture tube's colours and brightness, but none of its
// effects. From the ASCII Reef port.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace AsciiSS
{
    public sealed class SoftwareRenderer
    {
        int w, h, cellW, atlasCellW;
        float[] colU = new float[0], colFx = new float[0];
        int[] colG0 = new int[0], colG1 = new int[0], colCi = new int[0], colLp = new int[0];

        void Prepare(GridLayout L, GlyphAtlas atlas)
        {
            if (L.Width == w && L.Height == h && L.CellW == cellW && atlas.CellW == atlasCellW && colCi.Length == L.Width) return;
            w = L.Width;
            h = L.Height;
            cellW = L.CellW;
            atlasCellW = atlas.CellW;
            colU = new float[w];
            colFx = new float[w];
            colG0 = new int[w];
            colG1 = new int[w];
            colCi = new int[w];
            colLp = new int[w];
            for (int x = 0; x < w; x++)
            {
                float fx = x + 0.5f;
                colU[x] = fx / w;
                float px = fx - L.OriginX;
                float cf = px / L.CellW;
                float gx = cf - 0.5f;
                float g0 = (float)Math.Floor(gx);
                colFx[x] = gx - g0;
                colG0[x] = Math.Min(Math.Max((int)g0, 0), L.Cols - 1);
                colG1[x] = Math.Min(Math.Max((int)g0 + 1, 0), L.Cols - 1);
                int ci = (int)Math.Floor(cf);
                colCi[x] = ci >= 0 && ci < L.Cols ? ci : -1;
                // the pixel of the atlas cell, which may have fewer pixels than the screen's
                colLp[x] = ((int)Math.Floor(px) - ci * L.CellW) * atlas.CellW / L.CellW;
            }
        }

        static float Smooth(float e0, float e1, float x)
        {
            float t = Math.Min(Math.Max((x - e0) / (e1 - e0), 0), 1);
            return t * t * (3 - 2 * t);
        }

        /// <summary>Draws a frame into <paramref name="pixels"/>: 0xAARRGGBB, rows top to bottom.
        /// <paramref name="look"/> may be null, for the colours as the scene made them. <paramref name="fade"/>
        /// dims the picture while one animation gives way to the next.</summary>
        public void Render(IScene scene, Backdrop bd, TubeLook look, GridLayout L, GlyphAtlas atlas, int[] pixels, float fade = 1)
        {
            Prepare(L, atlas);
            byte[] cells = scene.Cells, light = scene.Light, alpha = atlas.Alpha;
            int cols = L.Cols, rows = L.Rows, ch = L.CellH, aw = atlas.Width, acw = atlas.CellW, ach = atlas.CellH;
            const float k = 1f / 255;
            bool tint = look != null && !look.TrueColour;
            float gain = (look?.Gain ?? 1) * fade;
            Rgb lit = look?.Lit ?? new Rgb(1, 1, 1), dark = look?.Dark ?? new Rgb(0, 0, 0);
            float chroma = look?.Chroma ?? 1;
            Parallel.For(0, h, y =>
            {
                float fy = y + 0.5f;
                float v = fy / h;
                float t = Smooth(0, 0.9f, v);
                float br = bd.Top.R + (bd.Bottom.R - bd.Top.R) * t;
                float bg = bd.Top.G + (bd.Bottom.G - bd.Top.G) * t;
                float bb = bd.Top.B + (bd.Bottom.B - bd.Top.B) * t;
                float vy = v - bd.CenterY, vy2 = vy * vy;
                float py = fy - L.OriginY;
                float cfy = py / ch;
                float gy = cfy - 0.5f;
                float gy0 = (float)Math.Floor(gy);
                float fyw = gy - gy0;
                int r0 = Math.Min(Math.Max((int)gy0, 0), rows - 1) * cols * 4;
                int r1 = Math.Min(Math.Max((int)gy0 + 1, 0), rows - 1) * cols * 4;
                int ciy = (int)Math.Floor(cfy);
                bool rowIn = ciy >= 0 && ciy < rows;
                int lpy = ((int)Math.Floor(py) - ciy * ch) * ach / ch;
                int cellRow = ciy * cols;
                int atlasRow = lpy * aw;
                int o = y * w;
                for (int x = 0; x < w; x++)
                {
                    float vx = colU[x] - bd.CenterX;
                    float vig = 1 - bd.Vignette * (vx * vx + vy2);

                    float fxw = colFx[x];
                    int a0 = colG0[x] * 4, a1 = colG1[x] * 4;
                    float w00 = (1 - fxw) * (1 - fyw), w01 = fxw * (1 - fyw), w10 = (1 - fxw) * fyw, w11 = fxw * fyw;
                    float lr = (light[r0 + a0] * w00 + light[r0 + a1] * w01 + light[r1 + a0] * w10 + light[r1 + a1] * w11) * k;
                    float lg = (light[r0 + a0 + 1] * w00 + light[r0 + a1 + 1] * w01 + light[r1 + a0 + 1] * w10 + light[r1 + a1 + 1] * w11) * k;
                    float lb = (light[r0 + a0 + 2] * w00 + light[r0 + a1 + 2] * w01 + light[r1 + a0 + 2] * w10 + light[r1 + a1 + 2] * w11) * k;
                    if (bd.SquareLight)
                    {
                        lr *= lr;
                        lg *= lg;
                        lb *= lb;
                    }
                    float lk = bd.LightGain * (bd.LightVignetted ? vig : 1);
                    float r = br * vig + lr * lk, g = bg * vig + lg * lk, b = bb * vig + lb * lk;

                    int cix = colCi[x];
                    if (rowIn && cix >= 0)
                    {
                        int ci = (cellRow + cix) * 4;
                        int gi = cells[ci + 3];
                        if (gi > 0)
                        {
                            float a = alpha[atlasRow + gi * acw + colLp[x]] * k;
                            if (a > 0)
                            {
                                r += (cells[ci] * k - r) * a;
                                g += (cells[ci + 1] * k - g) * a;
                                b += (cells[ci + 2] * k - b) * a;
                            }
                        }
                    }
                    if (tint)
                    {
                        // lit and dark in the tube's colours, the animation's own colours as far as the chroma goes
                        float grey = Math.Max(Math.Min(r * 0.21f + g * 0.72f + b * 0.07f, 1), 0);
                        float inv = 1 / Math.Max(grey, 1e-4f);
                        float fr = lit.R + (r * lit.R * inv - lit.R) * chroma;
                        float fg = lit.G + (g * lit.G * inv - lit.G) * chroma;
                        float fb = lit.B + (b * lit.B * inv - lit.B) * chroma;
                        r = dark.R + (fr - dark.R) * grey;
                        g = dark.G + (fg - dark.G) * grey;
                        b = dark.B + (fb - dark.B) * grey;
                    }
                    r *= gain;
                    g *= gain;
                    b *= gain;
                    int ir = (int)(Math.Min(Math.Max(r, 0), 1) * 255 + 0.5f);
                    int ig = (int)(Math.Min(Math.Max(g, 0), 1) * 255 + 0.5f);
                    int ib = (int)(Math.Min(Math.Max(b, 0), 1) * 255 + 0.5f);
                    pixels[o + x] = unchecked((int)0xFF000000) | (ir << 16) | (ig << 8) | ib;
                }
            });
        }

        public static void SavePng(int[] pixels, int w, int h, string path)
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
    }
}
