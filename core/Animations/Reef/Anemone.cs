// Ported from Sources/AsciiReef/Anemone.swift of https://github.com/a0s/ascii-reef (MIT).
using System.Collections.Generic;
using System.Text;
using static AsciiSS.Reef.M;

namespace AsciiSS.Reef
{
    /// <summary>A sea anemone: arms are chains of points that sway in the surge, make
    /// room for the fish and then ease back to where they grew.</summary>
    public sealed class Anemone
    {
        public const int nodes = 12;
        public static readonly byte[] ramp = Encoding.ASCII.GetBytes(".:;io08");
        public static readonly V3 tipTint = rgb(218, 236, 255);
        public static readonly V3 dimTint = rgb(112, 100, 150);

        public sealed class Arm
        {
            public V3 root;
            public float link;
            public float rad;
            public float bright;
            public float ph1, ph2, f1, f2;
            public V3[] rest;
            public V3[] pos;
            public V3[] prev;
            /// <summary>how far the fish has bent each point away from where it rests: it
            /// eases off over a few seconds, it does not spring back</summary>
            public V3[] bend;
        }

        public readonly List<Arm> arms = new List<Arm>();
        public readonly float rx;
        public readonly float rz;
        readonly Seabed seabed;

        public Anemone(Seabed seabed, int count, RNG rng)
        {
            this.seabed = seabed;
            rx = seabed.rx;
            rz = seabed.rz;
            const int n = nodes;
            for (int i = 0; i < count; i++)
            {
                float lon = i * 2.39996f + rng.range(-0.25f, 0.25f);
                float lat = 0.06f + 1.12f * sqrt((i + 0.5f) / count) + rng.range(-0.05f, 0.05f);
                float rootX = rx * sin(lat) * cos(lon), rootZ = rz * sin(lat) * sin(lon);
                V3 root = new V3(rootX, seabed.height(rootX, rootZ), rootZ);
                float tilt = lat * 0.5f;
                V3 dir = norm(new V3(sin(tilt) * cos(lon) * 1.15f, cos(tilt), sin(tilt) * sin(lon)));
                V3 outward = norm(new V3(cos(lon), 0, sin(lon)), new V3(1, 0, 0));
                float len = rng.range(0.72f, 1.18f);
                float curl = rng.range(-0.1f, 0.3f);
                var rest = new V3[n];
                for (int k = 0; k < n; k++)
                {
                    float u = (float)k / (n - 1);
                    rest[k] = root + dir * (len * u) + outward * (curl * len * u * u) - new V3(0, 0.2f * abs(curl) * len * u * u, 0);
                }
                var arm = new Arm
                {
                    root = root,
                    link = len / (n - 1),
                    rad = rng.range(0.06f, 0.085f),
                    bright = rng.range(0.78f, 1.0f),
                };
                arm.ph1 = rng.range(0, TAU); arm.ph2 = rng.range(0, TAU);
                arm.f1 = rng.range(0.5f, 1.1f); arm.f2 = rng.range(0.4f, 0.9f);
                arm.rest = rest;
                arm.pos = (V3[])rest.Clone();
                arm.prev = (V3[])rest.Clone();
                arm.bend = new V3[n];
                arms.Add(arm);
            }
        }

        public void step(float dt, float t, List<IMover> movers)
        {
            const int n = nodes;
            for (int a = 0; a < arms.Count; a++)
            {
                Arm arm = arms[a];
                V3 root = arm.root;
                float link = arm.link;
                float rad = arm.rad;
                float ph1 = arm.ph1, ph2 = arm.ph2;
                float f1 = arm.f1, f2 = arm.f2;
                for (int k = 1; k < n; k++)
                {
                    float u = (float)k / (n - 1);
                    // the surge: a slow wave that crosses the whole animal
                    float s1 = sin(0.55f * t + root.x * 1.3f + root.z * 0.7f - 1.6f * u);
                    float s2 = cos(0.43f * t + root.x * 0.9f - 1.3f * u + 1.0f);
                    V3 surge = new V3(s1, 0.15f * s2, 0.6f * s2) * (0.17f * pow(u, 1.3f));
                    // and each arm feels about on its own
                    float w1 = sin(t * f1 + ph1 - 2.2f * u);
                    float w2 = cos(t * f2 + ph2 - 2.0f * u);
                    V3 own = new V3(w1, 0.3f * w1 * w2, w2) * (0.055f * u);
                    // Soft arms in water: once bent they drift back slowly and
                    // do not swing past where they rest. The bend fades on its
                    // own; the arm only follows it.
                    V3 bend = arm.bend[k] * exp(-dt / lerp(1.8f, 2.8f, u));
                    V3 p = arm.pos[k];
                    // water dragged along by whoever is passing
                    for (int m = 0; m < movers.Count; m++)
                    {
                        IMover mv = movers[m];
                        float near = exp(-length2(p - mv.Pos) / 0.2f);
                        bend += mv.Vel * (near * u * 0.8f * dt);
                    }
                    V3 target = arm.rest[k] + surge + own + bend;

                    V3 v = (p - arm.prev[k]) * 0.9f;
                    arm.prev[k] = p;
                    p += v + (target - p) * lerp(0.11f, 0.03f, u);
                    for (int m = 0; m < movers.Count; m++)
                    {
                        if (movers[m].PushOut(p, rad) is V3 q)
                        {
                            // pushed aside, and it stays aside for a while
                            V3 moved = (q - p) * 0.6f;
                            p += moved;
                            bend += moved;
                        }
                    }
                    // pressed down, it lies on the sand, not in it
                    float floorY = seabed.height(p.x, p.z) + rad;
                    if (p.y < floorY)
                    {
                        bend.y += floorY - p.y;
                        p.y = floorY;
                    }
                    float bl = length(bend);
                    if (bl > 0.9f) bend *= 0.9f / bl;
                    arm.bend[k] = bend;
                    arm.pos[k] = p;
                }
                // links keep their length
                for (int k = 1; k < n; k++)
                {
                    V3 d = arm.pos[k] - arm.pos[k - 1];
                    arm.pos[k] = arm.pos[k - 1] + norm(d) * link;
                }
            }
        }

        const int K = 8;
        readonly Vtx[] ring = new Vtx[(nodes + 1) * K];
        readonly V3[] sc = new V3[nodes];
        readonly float[] cl = new float[nodes];

        public void draw(CellBuffer buf, Camera cam)
        {
            const int n = nodes;
            for (int a = 0; a < arms.Count; a++)
            {
                Arm arm = arms[a];
                ushort id = (ushort)(100 + a);
                for (int k = 0; k < n; k++) sc[k] = cam.project(arm.pos[k]);

                V3 tipDir = new V3(0, 1, 0);
                V3 tipAxis = new V3(0, 0, 0);
                for (int k = 0; k < n; k++)
                {
                    float u = (float)k / (n - 1);
                    int ka = max(k - 1, 0), kb = min(k + 1, n - 1);
                    V3 T = norm(arm.pos[kb] - arm.pos[ka]);
                    V3 view = norm(cam.pos - arm.pos[k]);
                    V3 e1 = norm(cross(T, view), new V3(1, 0, 0));
                    V3 e2 = cross(e1, T);
                    // which way the arm runs on the grid, for its outline
                    float ax = sc[kb].x - sc[ka].x, ay = sc[kb].y - sc[ka].y;
                    float al = max(sqrt(ax * ax + ay * ay), 1e-4f);
                    V3 axis = new V3(u, ax / al, ay / al);

                    float bulb = 0.2f * exp(-pow((u - 0.9f) / 0.09f, 2));
                    float r = arm.rad * (1 - 0.28f * u + bulb);
                    float along = 0.08f + 0.92f * smooth(0.02f, 0.72f, u);
                    float f = armFog(sc[k].z);
                    cl[k] = along * arm.bright * f * 0.9f;
                    for (int j = 0; j < K; j++)
                    {
                        float ang = (float)j / K * TAU;
                        V3 nrm = e1 * cos(ang) + e2 * sin(ang);
                        float shade = 0.5f + 0.62f * max(0, dot(nrm, sideLight));
                        ring[k * K + j] = new Vtx(
                            cam.project(arm.pos[k] + nrm * r),
                            min(along * shade * arm.bright * f, 1),
                            axis);
                    }
                    if (k == n - 1)
                    {
                        tipDir = T;
                        tipAxis = axis;
                        // one more, smaller ring to round the tip off
                        for (int j = 0; j < K; j++)
                        {
                            float ang = (float)j / K * TAU;
                            V3 nrm = e1 * cos(ang) + e2 * sin(ang);
                            ring[n * K + j] = new Vtx(
                                cam.project(arm.pos[k] + T * (r * 0.7f) + nrm * (r * 0.72f)),
                                arm.bright * f * 0.9f,
                                axis);
                        }
                    }
                }

                for (int k = 0; k < n; k++)
                {
                    for (int j = 0; j < K; j++)
                    {
                        int jb = (j + 1) % K;
                        buf.tri(ring[k * K + j], ring[(k + 1) * K + j], ring[k * K + jb], Mat.arm, id);
                        buf.tri(ring[k * K + jb], ring[(k + 1) * K + j], ring[(k + 1) * K + jb], Mat.arm, id);
                    }
                }
                const int last = n - 1;
                float rTip = arm.rad * 0.92f;
                V3 apexS = cam.project(arm.pos[last] + tipDir * (rTip * 1.15f));
                var apex = new Vtx(apexS, arm.bright * armFog(apexS.z), tipAxis);
                for (int j = 0; j < K; j++)
                {
                    buf.tri(ring[n * K + j], apex, ring[n * K + (j + 1) % K], Mat.arm, id);
                }

                // the centre line, a hair behind the surface
                for (int k = 0; k < n - 1; k++)
                {
                    float ax = sc[k + 1].x - sc[k].x, ay = sc[k + 1].y - sc[k].y;
                    float al = max(sqrt(ax * ax + ay * ay), 1e-4f);
                    V3 p0 = sc[k], p1 = sc[k + 1];
                    p0.z += 0.01f;
                    p1.z += 0.01f;
                    buf.thread(p0, p1, Mat.arm, id, cl[k], cl[k + 1], new V3((float)k / (n - 1), ax / al, ay / al));
                }
            }
        }
    }
}
