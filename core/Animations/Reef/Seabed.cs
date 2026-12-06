// Ported from Sources/AsciiReef/Seabed.swift of https://github.com/a0s/ascii-reef (MIT).
using System.Collections.Generic;
using static AsciiSS.Reef.M;

namespace AsciiSS.Reef
{
    /// <summary>The floor of the reef: dunes and a rise with the low body of the anemone on top of it.
    /// Everything stands on it and it hides what is behind its crests.</summary>
    public sealed class Seabed
    {
        const float cell = 0.06f;
        const float x0 = -12;
        const float z0 = -12;
        readonly int nx;
        readonly int nz;
        readonly float[] grid;
        public readonly float rx;
        public readonly float rz;
        /// <summary>plain sand, no anemone</summary>
        public readonly bool bare;

        /// <summary>A hollow something dug, with the sand it pushed aside heaped around it.</summary>
        sealed class Dent { public float x, z, r, depth; }
        readonly List<Dent> dents = new List<Dent>();
        float dugX0, dugX1, dugZ0, dugZ1;

        public Seabed(float rx, float rz, ulong seed, bool bare = false)
        {
            this.rx = rx;
            this.rz = rz;
            this.bare = bare;
            nx = (int)(24 / cell) + 1;
            nz = (int)(17.4f / cell) + 1;
            grid = new float[nx * nz];
            float ox = (seed % 977) * 0.37f, oz = (seed % 613) * 0.41f;
            float near = (seed & 1) == 0 ? 1 : -1;
            for (int j = 0; j < nz; j++)
            {
                float z = z0 + j * cell;
                // one dune close to the eye, off to a side
                float front = 0.24f * exp(-pow((z - 3.1f) / 0.9f, 2));
                for (int i = 0; i < nx; i++)
                {
                    float x = x0 + i * cell;
                    float e = spread(x, z);
                    float dunes = 0.2f * (vnoise(x * 0.33f + ox, z * 0.26f + oz) - 0.5f)
                        + 0.16f * (vnoise(x * 0.85f + oz, z * 0.7f + ox) - 0.5f)
                        + 0.04f * (vnoise(x * 2.1f + ox, z * 1.7f + oz) - 0.5f);
                    float rise = bare ? 0 : 0.14f * exp(-e * e / 5);
                    // level ground where the anemone stands
                    grid[j * nx + i] = dunes * (0.25f + 0.75f * smooth(1.05f, 1.9f, e)) + rise
                        + (bare ? 0 : front * smooth(0.1f, 0.9f, near * x) + body(e));
                }
            }
        }

        /// <summary>1 on the edge of the anemone's body, less inside it.</summary>
        public float spread(float x, float z)
        {
            float ex = x / rx, ez = z / rz;
            return sqrt(ex * ex + ez * ez);
        }

        static float body(float e) =>
            (0.03f + 0.14f * sqrt(max(1 - e * e, 0))) * smooth(1.12f, 0.92f, e);

        public float height(float x, float z)
        {
            float fx = clampf((x - x0) / cell, 0, nx - 1 - 0.001f);
            float fz = clampf((z - z0) / cell, 0, nz - 1 - 0.001f);
            int i = (int)fx, j = (int)fz;
            float u = fx - i, v = fz - j;
            int k = j * nx + i;
            float h = lerp(lerp(grid[k], grid[k + 1], u), lerp(grid[k + nx], grid[k + nx + 1], u), v);
            if (x > dugX0 && x < dugX1 && z > dugZ0 && z < dugZ1)
            {
                for (int n = 0; n < dents.Count; n++)
                {
                    Dent d = dents[n];
                    float dx = x - d.x, dz = z - d.z;
                    float q = (dx * dx + dz * dz) / (d.r * d.r);
                    if (q < 5)
                    {
                        float rim = sqrt(q) - 1.3f;
                        h += d.depth * (0.45f * exp(-6 * rim * rim) - exp(-1.5f * q));
                    }
                }
            }
            return h;
        }

        /// <summary>Something pokes into the sand here.</summary>
        public void press(float x, float z, float radius, float depth)
        {
            int k = dents.FindIndex(d => abs(d.x - x) < radius * 0.5f && abs(d.z - z) < radius * 0.5f);
            if (k >= 0)
            {
                dents[k].depth = min(dents[k].depth + depth * 0.6f, depth * 2.5f);
            }
            else
            {
                if (dents.Count >= 24) dents.RemoveAt(0);
                dents.Add(new Dent { x = x, z = z, r = radius, depth = depth });
            }
            fence();
        }

        /// <summary>Loose sand slumps back into what was dug.</summary>
        public void relax(float dt)
        {
            if (dents.Count == 0) return;
            foreach (var d in dents) d.depth *= 1 - dt / 30;
            if (dents.Exists(d => d.depth < 0.002f))
            {
                dents.RemoveAll(d => d.depth < 0.002f);
                fence();
            }
        }

        void fence()
        {
            dugX0 = dugX1 = dugZ0 = dugZ1 = 0;
            if (dents.Count == 0) return;
            var first = dents[0];
            dugX0 = first.x; dugX1 = first.x; dugZ0 = first.z; dugZ1 = first.z;
            foreach (var d in dents)
            {
                dugX0 = min(dugX0, d.x - 2.3f * d.r);
                dugX1 = max(dugX1, d.x + 2.3f * d.r);
                dugZ0 = min(dugZ0, d.z - 2.3f * d.r);
                dugZ1 = max(dugZ1, d.z + 2.3f * d.r);
            }
        }

        /// <summary>How steeply it rises to the right and towards the eye.</summary>
        public (float x, float z) slope(float x, float z)
        {
            const float d = cell;
            return ((height(x + d, z) - height(x - d, z)) / (2 * d), (height(x, z + d) - height(x, z - d)) / (2 * d));
        }
    }
}
