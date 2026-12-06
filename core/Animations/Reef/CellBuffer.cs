// Ported from Sources/AsciiReef/CellBuffer.swift of https://github.com/a0s/ascii-reef (MIT).
using System.Runtime.CompilerServices;
using static AsciiSS.Reef.M;

namespace AsciiSS.Reef
{
    public static class Mat
    {
        public const byte empty = 0;
        public const byte direct = 1;  // glyph and colour already final
        public const byte body = 2;    // fish skin, shaded later from local coordinates
        public const byte arm = 3;     // anemone tentacle
        public const byte shell = 4;   // crab shell and eyes, shaded later like the fish
        public const byte limb = 5;    // crab legs and claws, outlined like the arms
        public const byte sand = 6;    // the seabed, shaded later from where on it the cell is
    }

    public struct Vtx
    {
        public V3 s;      // column, row, depth
        public float lum;
        public V3 p;      // material parameters, interpolated across the triangle

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vtx(V3 s, float lum, V3 p) { this.s = s; this.lum = lum; this.p = p; }
    }

    public static class Glyphs
    {
        /// <summary>Which character continues a stroke running in the given grid direction.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte strokeGlyph(float dx, float dy)
        {
            float ax = abs(dx), ay = abs(dy);
            if (ay < 0.42f * ax) return ch('-');
            if (ax < 0.42f * ay) return ch('|');
            return dx * dy < 0 ? ch('/') : ch('\\');
        }

        /// <summary>Character for a rim cell given the inward gradient.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static byte rimGlyph(float gx, float gy, bool round)
        {
            float tx = -gy, ty = gx;
            float ax = abs(tx), ay = abs(ty);
            if (ay < 0.42f * ax) return gy > 0 ? ch('-') : ch('_');
            if (ax < 0.42f * ay) return round ? (gx > 0 ? ch('(') : ch(')')) : ch('|');
            return tx * ty < 0 ? ch('/') : ch('\\');
        }
    }

    public struct Rim
    {
        public bool edge;
        public float gx, gy;
        public Rim(bool edge, float gx, float gy) { this.edge = edge; this.gx = gx; this.gy = gy; }
    }

    /// <summary>The character grid everything is drawn into: a tiny depth-buffered
    /// rasterizer whose pixels are text cells.</summary>
    public sealed class CellBuffer
    {
        public readonly int cols;
        public readonly int rows;
        public readonly int count;

        public readonly float[] depth;
        public readonly byte[] mat;
        public readonly ushort[] oid;
        public readonly float[] lum;
        public readonly V3[] par;
        public readonly byte[] glyph;
        public readonly V3[] color;

        public CellBuffer(int cols, int rows)
        {
            this.cols = cols;
            this.rows = rows;
            count = cols * rows;
            depth = new float[count];
            mat = new byte[count];
            oid = new ushort[count];
            lum = new float[count];
            par = new V3[count];
            glyph = new byte[count];
            color = new V3[count];
            clear();
        }

        public void clear()
        {
            for (int i = 0; i < count; i++)
            {
                depth[i] = float.MaxValue;
                mat[i] = 0;
                oid[i] = 0;
                glyph[i] = 0;
                color[i] = V3.zero;
            }
        }

        /// <summary>One finished character at a projected point.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void plot(V3 s, byte g, V3 c)
        {
            if (!(s.x >= 0 && s.y >= 0 && s.x < cols && s.y < rows)) return;
            int i = (int)s.y * cols + (int)s.x;
            if (s.z >= depth[i]) return;
            depth[i] = s.z;
            mat[i] = Mat.direct;
            oid[i] = 0;
            glyph[i] = g;
            color[i] = c;
        }

        /// <summary>A stroke between two projected points, drawn with the character that
        /// follows its direction.</summary>
        public void stroke(V3 a, V3 b, V3 c, byte g = 0)
        {
            float dx = b.x - a.x, dy = b.y - a.y;
            if (!(finite(dx) && finite(dy))) return;
            float span = max(abs(dx), abs(dy));
            if (span > 4000) return;
            int n = max((int)ceil(span), 1);
            byte gl = g != 0 ? g : Glyphs.strokeGlyph(dx, dy);
            for (int k = 0; k <= n; k++)
            {
                float t = (float)k / n;
                plot(new V3(a.x + dx * t, a.y + dy * t, a.z + (b.z - a.z) * t), gl, c);
            }
        }

        /// <summary>A thin line that belongs to a shaded object (keeps tentacles that are
        /// narrower than one cell from breaking up).</summary>
        public void thread(V3 a, V3 b, byte m, ushort id, float lumA, float lumB, V3 p)
        {
            float dx = b.x - a.x, dy = b.y - a.y;
            if (!(finite(dx) && finite(dy))) return;
            float span = max(abs(dx), abs(dy));
            if (span > 4000) return;
            int n = max((int)ceil(span), 1);
            for (int k = 0; k <= n; k++)
            {
                float t = (float)k / n;
                float x = a.x + dx * t, y = a.y + dy * t;
                if (!(x >= 0 && y >= 0 && x < cols && y < rows)) continue;
                int i = (int)y * cols + (int)x;
                float z = a.z + (b.z - a.z) * t;
                if (z >= depth[i]) continue;
                depth[i] = z;
                mat[i] = m;
                oid[i] = id;
                lum[i] = lumA + (lumB - lumA) * t;
                par[i] = p;
            }
        }

        /// <summary>A filled triangle, sampled at cell centres.</summary>
        public void tri(in Vtx a, in Vtx b, in Vtx c, byte m, ushort id)
        {
            float x0 = a.s.x, y0 = a.s.y, x1 = b.s.x, y1 = b.s.y, x2 = c.s.x, y2 = c.s.y;
            float area = (x1 - x0) * (y2 - y0) - (x2 - x0) * (y1 - y0);
            if (!(abs(area) > 1e-5f) || !finite(area)) return;
            float minX = min(x0, min(x1, x2)), maxX = max(x0, max(x1, x2));
            float minY = min(y0, min(y1, y2)), maxY = max(y0, max(y1, y2));
            if (maxX < 0 || maxY < 0 || minX > cols || minY > rows) return;
            int c0 = max(0, (int)ceil(max(minX, -1) - 0.5f));
            int c1 = min(cols - 1, (int)floor(min(maxX, cols + 1f) - 0.5f));
            int r0 = max(0, (int)ceil(max(minY, -1) - 0.5f));
            int r1 = min(rows - 1, (int)floor(min(maxY, rows + 1f) - 0.5f));
            if (c0 > c1 || r0 > r1) return;
            float inv = 1 / area;
            const float e = -1e-4f;
            for (int r = r0; r <= r1; r++)
            {
                float py = r + 0.5f;
                for (int cc = c0; cc <= c1; cc++)
                {
                    float px = cc + 0.5f;
                    float w0 = ((x1 - px) * (y2 - py) - (x2 - px) * (y1 - py)) * inv;
                    float w1 = ((x2 - px) * (y0 - py) - (x0 - px) * (y2 - py)) * inv;
                    float w2 = 1 - w0 - w1;
                    if (w0 < e || w1 < e || w2 < e) continue;
                    float z = w0 * a.s.z + w1 * b.s.z + w2 * c.s.z;
                    int i = r * cols + cc;
                    if (z >= depth[i]) continue;
                    depth[i] = z;
                    mat[i] = m;
                    oid[i] = id;
                    lum[i] = w0 * a.lum + w1 * b.lum + w2 * c.lum;
                    par[i] = a.p * w0 + b.p * w1 + c.p * w2;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        float inside(int c, int r, int i, ushort id, float z, int dc, int dr)
        {
            int cc = c + dc, rr = r + dr;
            if (cc < 0 || rr < 0 || cc >= cols || rr >= rows) return 1;
            int j = rr * cols + cc;
            if (oid[j] == id && mat[j] == mat[i]) return 1;
            // something nearer covers that cell: the rim there is not ours
            if (mat[j] != Mat.empty && depth[j] < z - 0.02f) return 1;
            return 0;
        }

        /// <summary>Is this cell on the visible rim of its object, and which way does the
        /// rim run? The gradient points into the object.</summary>
        public Rim rim(int c, int r)
        {
            int i = r * cols + c;
            ushort id = oid[i];
            float z = depth[i];

            float l = inside(c, r, i, id, z, -1, 0), rt = inside(c, r, i, id, z, 1, 0);
            float u = inside(c, r, i, id, z, 0, -1), d = inside(c, r, i, id, z, 0, 1);
            bool edge = l == 0 || rt == 0;
            if (!edge)
            {
                // a flat rim only gets an outline if the shape is thick enough
                // to still have a filling under it
                if (u == 0 && d == 0) return new Rim(false, 0, 0);
                if (u == 0) edge = inside(c, r, i, id, z, 0, 2) == 1 && inside(c, r, i, id, z, 0, 3) == 1;
                if (d == 0) edge = inside(c, r, i, id, z, 0, -2) == 1 && inside(c, r, i, id, z, 0, -3) == 1;
            }
            if (!edge) return new Rim(false, 0, 0);
            float ul = inside(c, r, i, id, z, -1, -1), ur = inside(c, r, i, id, z, 1, -1);
            float dl = inside(c, r, i, id, z, -1, 1), dr = inside(c, r, i, id, z, 1, 1);
            float gx = (ur + 2 * rt + dr) - (ul + 2 * l + dl);
            float gy = (dl + 2 * d + dr) - (ul + 2 * u + ur);
            return new Rim(true, gx, gy);
        }
    }
}
