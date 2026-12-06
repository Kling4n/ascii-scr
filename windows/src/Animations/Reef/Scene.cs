// Ported from Sources/AsciiReef/Scene.swift of https://github.com/a0s/ascii-reef (MIT).
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using static AsciiSS.Reef.M;

namespace AsciiSS.Reef
{
    /// <summary>Everything in the water, and the pass that turns it into characters.</summary>
    public sealed class ReefScene
    {
        public readonly int cols;
        public readonly int rows;
        public readonly CellBuffer buf;
        public readonly Camera cam = new Camera();
        public float time { get; private set; }
        public bool showHUD = true;
        /// <summary>How far down the fish swims, 0...1: 0 is all the way to the sand,
        /// 1 keeps it at the top of its range.</summary>
        public float lowest
        {
            get => bounds.lowest;
            set => bounds.lowest = clampf(value, 0, 1);
        }

        public bool showFish = true;
        public bool showCrab = true;
        /// <summary>shown in place of the status line</summary>
        public string hudText;

        public readonly Fish fish = new Fish();
        public readonly Crab crab;
        public readonly Anemone anemone;
        public readonly Seabed seabed;
        public int charCount { get; private set; }

        /// <summary>rgb + glyph index (0 = nothing, otherwise ASCII code - 32), one per cell</summary>
        public readonly byte[] cells;
        /// <summary>soft light around the characters, rgba per cell</summary>
        public readonly byte[] glow;

        struct Snow { public V3 p; public float ph, sp, drift; }
        struct Bubble { public V3 p; public float v, ph, size, delay; }
        /// <summary>Sand off the bottom: fine silt that hangs in the water, and grains that drop straight back.</summary>
        struct Silt { public V3 p, v; public float age, life; public bool grain; }
        sealed class Coral
        {
            public readonly List<(V3 a, V3 b)> segs = new List<(V3 a, V3 b)>();
            public readonly List<V3> tips = new List<V3>();
            public float ph;
            public V3 tint;
            public float foot;
        }

        readonly RNG rng;
        readonly List<Snow> snow = new List<Snow>();
        readonly List<Bubble> bubbles = new List<Bubble>();
        readonly List<Silt> silt = new List<Silt>();
        readonly List<Coral> corals = new List<Coral>();
        float nextBurst = 5;
        float acc = 0;
        readonly float visW;
        readonly float visH;
        readonly float topY;
        readonly SwimBounds bounds;
        readonly CrabGround ground;
        readonly RNG crabRng;
        V3[] glowA;
        V3[] glowB;
        readonly List<IMover> movers = new List<IMover>();

        /// <summary>`crabOnly`: bare sand and the crab close up, to look at it.</summary>
        public ReefScene(int cols, int rows, float cellAspect, ulong seed, bool crabOnly = false)
        {
            this.cols = max(cols, 8);
            this.rows = max(rows, 4);
            buf = new CellBuffer(this.cols, this.rows);
            rng = new RNG(seed);
            cells = new byte[this.cols * this.rows * 4];
            glow = new byte[this.cols * this.rows * 4];
            glowA = new V3[this.cols * this.rows];
            glowB = new V3[this.cols * this.rows];

            // Fit the view: a landscape screen shows more water to the sides,
            // a portrait one more water above.
            float gridAspect = this.cols / (this.rows * cellAspect);
            bool landscape = gridAspect >= 2.5f / 2.35f;
            float zoom = crabOnly ? 2.0f : 1;
            if (landscape)
            {
                visH = 2.35f / zoom;
                visW = visH * gridAspect;
            }
            else
            {
                visW = 2.5f / zoom;
                visH = visW / gridAspect;
            }
            float horizon = crabOnly ? (landscape ? 0.3f : 0.42f) : (landscape ? 0.69f : 0.74f);
            cam.aspect = cellAspect;
            cam.focal = this.rows * cam.pos.z / visH;
            cam.cx = this.cols / 2f;
            cam.cy = this.rows * horizon;
            topY = cam.pos.y + horizon * visH;

            float rx = clampf(visW * 0.24f, 0.7f, 1.1f);
            seabed = new Seabed(rx, 0.7f, seed, crabOnly);
            anemone = new Anemone(seabed, crabOnly ? 0 : (int)(36 * rx / 0.9f), rng);
            bounds = new SwimBounds
            {
                seabed = seabed,
                halfW = min(visW * 0.5f, 3.8f), top = min(topY, 3.6f), eye = cam.pos,
                yLo = 0.30f, zLo = -0.7f, zHi = 1.1f, home = rx, homeZ = anemone.rz,
            };

            // as near as it comes, its feet are on the bottom row of the grid
            float rowsBelow = max(this.rows - cam.cy - 0.5f, 1);
            float zFront = clampf(cam.pos.z - 0.48f * cam.focal / rowsBelow - 0.05f, 1.1f, 2.0f);
            ground = new CrabGround
            {
                seabed = seabed, halfW = min(visW * 0.5f, 3.8f), eye = cam.pos, zBack = -1.7f, zFront = zFront,
                home = rx, homeZ = anemone.rz,
            };
            // its own dice, so the fish swims the way it did before there was a crab
            crabRng = new RNG(seed ^ 0xC4AB);
            if (crabOnly)
            {
                ground.stage = new V3(0, 0, 1.3f);
                showFish = false;
            }
            crab = new Crab(crabOnly ? ground.stage.Value : new V3(-0.8f * ground.reach(-1.1f), 0, -1.1f), ground);

            int flakes = (int)(70 * max(visW, visH) / 2.7f);
            for (int i = 0; i < flakes; i++)
            {
                var s = new Snow();
                s.p = new V3(rng.range(-visW, visW), rng.range(0.05f, topY + 0.3f), rng.range(-3, 3.2f));
                s.ph = rng.range(0, TAU);
                s.sp = rng.range(0.4f, 1.6f);
                s.drift = rng.range(0.6f, 1.4f);
                snow.Add(s);
            }

            // a few sea fans beside the anemone
            float[] spots = crabOnly ? new float[0] : (landscape ? new[] { -1.0f, 1.0f, -1.75f } : new[] { -1.0f, 1.0f });
            foreach (float side in spots)
            {
                float x = side * (rx + rng.range(0.45f, 0.8f));
                if (abs(x) > visW * 0.5f + 0.2f) continue;
                float footZ = rng.range(-0.3f, 0.3f);
                V3 foot = new V3(x, seabed.height(x, footZ), footZ);
                corals.Add(makeCoral(foot, rng.range(0.42f, 0.66f)));
                ground.posts.Add(foot);
            }

            fish.pos = new V3(rx * 0.9f, 1.5f, 0.6f);
            // let the arms settle before the first frame
            for (int i = 0; i < 90; i++) tick(1f / 60);
        }

        Coral makeCoral(V3 @base, float height)
        {
            var c = new Coral
            {
                ph = rng.range(0, TAU),
                tint = lerp(rgb(226, 62, 84), rgb(236, 96, 60), rng.uni()),
                foot = @base.y,
            };
            void grow(V3 p, float ang, float len, int depth)
            {
                V3 q = p + new V3(sin(ang), cos(ang), rng.range(-0.12f, 0.12f)) * len;
                c.segs.Add((p, q));
                if (depth == 0)
                {
                    c.tips.Add(q);
                    return;
                }
                int kids = rng.uni() < 0.25f ? 3 : 2;
                for (int k = 0; k < kids; k++)
                {
                    float spread = ((float)k / (kids - 1) - 0.5f) * 1.1f;
                    grow(q, ang * 0.75f + spread + rng.range(-0.2f, 0.2f), len * rng.range(0.62f, 0.8f), depth - 1);
                }
            }
            grow(@base, rng.range(-0.15f, 0.15f), height * 0.3f, 3);
            return c;
        }

        // MARK: simulation

        public void advance(float dt)
        {
            acc += min(max(dt, 0), 0.1f);
            const float h = 1f / 60;
            while (acc >= h)
            {
                acc -= h;
                tick(h);
            }
        }

        void tick(float h)
        {
            time += h;
            movers.Clear();
            if (showFish)
            {
                bounds.crab = showCrab ? crab.pos : (V3?)null;
                bounds.crabClawsUp = showCrab && crab.rear > 0.5f;
                fish.update(h, time, rng, bounds);
                movers.Add(fish);
            }
            if (showCrab)
            {
                crab.update(h, time, crabRng, ground, showFish ? fish : null);
                movers.Add(crab);
                foreach (var s in crab.takeStirs()) stir(s);
            }
            anemone.step(h, time, movers);
            seabed.relax(h);
            settleSilt(h);

            for (int i = 0; i < snow.Count; i++)
            {
                Snow s = snow[i];
                s.p.x += (0.03f * s.drift + 0.015f * sin(time * 0.2f + s.ph)) * h;
                s.p.y += (-0.012f + 0.01f * sin(time * 0.31f + s.ph * 2)) * h;
                if (s.p.x > visW) s.p.x -= 2 * visW;
                if (s.p.y < 0.03f) s.p.y = topY + 0.3f;
                snow[i] = s;
            }

            if (time >= nextBurst)
            {
                nextBurst = time + rng.range(6, 15);
                V3 o = new V3(rng.range(-bounds.halfW, bounds.halfW) * 0.9f, 0.05f, rng.range(-0.6f, 1.4f));
                o.y += seabed.height(o.x, o.z);
                float delay = 0;
                int count = 4 + rng.@int(6);
                for (int n = 0; n < count; n++)
                {
                    var b = new Bubble();
                    b.p = o + new V3(rng.range(-0.05f, 0.05f), 0, rng.range(-0.05f, 0.05f));
                    b.v = rng.range(0.28f, 0.5f);
                    b.ph = rng.range(0, TAU);
                    b.size = rng.range(0.15f, 0.8f);
                    b.delay = delay;
                    bubbles.Add(b);
                    delay += rng.range(0.1f, 0.45f);
                }
            }
            int k = 0;
            while (k < bubbles.Count)
            {
                Bubble b = bubbles[k];
                if (b.delay > 0)
                {
                    b.delay -= h;
                }
                else
                {
                    b.p.y += b.v * h;
                    b.p.x += 0.07f * sin(time * 3.1f + b.ph) * h;
                    b.size += 0.06f * h;
                }
                if (b.p.y > topY + 0.3f)
                {
                    bubbles.RemoveAt(k);
                }
                else
                {
                    bubbles[k] = b;
                    k += 1;
                }
            }
        }

        /// <summary>The sand gives where it is dug into, and what was lying loose on it goes up into the water.</summary>
        void stir(Crab.Stir s)
        {
            if (!(s.kind != Crab.Stir.Kind.snap && (seabed.bare || seabed.spread(s.at.x, s.at.z) > 1.05f))) return;
            float force = s.force;
            if (s.kind == Crab.Stir.Kind.step)
            {
                // only a foot coming down at a run raises anything, and not every one
                if (!(force > 0.33f && crabRng.uni() < 0.35f)) return;
                force = 0.15f + 0.3f * force;
            }
            bool dig = s.kind == Crab.Stir.Kind.dig;
            if (dig) seabed.press(s.at.x, s.at.z, 0.055f, 0.014f);
            void fling(float up, float @out, float life, bool grain)
            {
                if (silt.Count >= 400) return;
                float a = crabRng.range(0, TAU);
                V3 away = new V3(cos(a), 0, sin(a));
                silt.Add(new Silt
                {
                    p = s.at + away * crabRng.range(0, 0.03f) + new V3(0, 0.012f, 0),
                    v = away * @out + new V3(0, up, 0), age = 0, life = life, grain = grain,
                });
            }
            float much = 0.4f + 0.6f * force;
            int n = (int)(3 + 13 * force);
            for (int i = 0; i < n; i++)
            {
                fling(crabRng.range(0.02f, 0.12f) * much, crabRng.range(0.04f, 0.22f) * much, crabRng.range(2, 4.5f), false);
            }
            if (dig)
            {
                for (int i = 0; i < 5; i++) fling(crabRng.range(0.15f, 0.3f), crabRng.range(0.04f, 0.16f), 3, true);
            }
        }

        void settleSilt(float h)
        {
            int k = 0;
            while (k < silt.Count)
            {
                Silt s = silt[k];
                s.age += h;
                if (s.grain)
                {
                    s.v.y -= 0.9f * h;
                    s.v *= 1 - 0.8f * h;
                }
                else
                {
                    // the water stops it almost at once; then it drifts with the current and sinks slowly
                    s.v *= 1 - 2.4f * h;
                    s.v.y -= 0.012f * h;
                    s.p.x += (0.025f + 0.012f * sin(time * 1.1f + s.p.z * 31 + s.life * 5)) * h;
                }
                s.p += s.v * h;
                float floorY = seabed.height(s.p.x, s.p.z);
                if (s.age > s.life || (s.grain && s.p.y < floorY))
                {
                    silt.RemoveAt(k);
                    continue;
                }
                s.p.y = max(s.p.y, floorY + 0.004f);
                silt[k] = s;
                k += 1;
            }
        }

        // MARK: drawing

        public void render()
        {
            // the eye drifts a little, enough for the layers to slide over each other
            cam.pos.x = seabed.bare ? 0 : 0.22f * sin(time * 0.045f);
            cam.pos.y = 0.45f + 0.03f * sin(time * 0.037f);

            buf.clear();
            drawSeabed();
            anemone.draw(buf, cam);
            if (showFish) fish.draw(buf, cam, time);
            if (showCrab) crab.draw(buf, cam, time);
            drawCorals();
            drawParticles();
            resolve();
            if (showHUD) drawHUD();
            pack();
        }

        /// <summary>Where a point of a sea fan is now. It sways with the water and, like
        /// the arms of the anemone, goes along with the water the fish drags
        /// past. The higher up the fan, the more it gives; the foot stays put.</summary>
        V3 swayed(V3 p, Coral c)
        {
            float up = p.y - c.foot;
            V3 q = p + new V3(0.05f * up * sin(time * 0.6f + c.ph + up * 2), 0, 0);
            if (!showFish) return q;
            float near = exp(-length2(p - fish.pos) / 0.2f);
            return q + fish.vel * (near * 0.5f * up);
        }

        void drawCorals()
        {
            foreach (var c in corals)
            {
                foreach (var s in c.segs)
                {
                    V3 a = cam.project(swayed(s.a, c));
                    V3 b = cam.project(swayed(s.b, c));
                    float lit = (0.35f + 0.9f * (s.b.y - c.foot)) * fog(b.z);
                    buf.stroke(a, b, c.tint * min(lit, 0.85f));
                }
                for (int i = 0; i < c.tips.Count; i++)
                {
                    V3 t = c.tips[i];
                    V3 p = cam.project(swayed(t, c) + new V3(0, 0.02f, 0));
                    float lit = min((0.5f + 0.9f * (t.y - c.foot)) * fog(p.z), 1);
                    buf.plot(new V3(p.x, p.y, p.z - 0.01f), i % 3 == 0 ? ch('o') : ch('*'), c.tint * lit);
                }
            }
        }

        /// <summary>The seabed, column by column from the eye outwards: each step fills the rows it rises above the last.</summary>
        void drawSeabed()
        {
            float k = 1 / (cam.focal * cam.aspect);
            for (int c = 0; c < cols; c++)
            {
                float dx = (c + 0.5f - cam.cx) * k;
                int top = rows;
                float d = 1.2f;
                while (d < 13 && top > 0)
                {
                    float wx = cam.pos.x + dx * d, wz = cam.pos.z - d;
                    float h = seabed.height(wx, wz);
                    float row = cam.cy - (h - cam.pos.y) * cam.focal / d;
                    int first = max((int)ceil(row - 0.5f), 0);
                    if (first < top)
                    {
                        for (int r = first; r < top; r++)
                        {
                            int i = r * cols + c;
                            buf.depth[i] = d;
                            buf.mat[i] = Mat.sand;
                            buf.par[i] = new V3(wx, h, wz);
                        }
                        top = first;
                    }
                    d += max(0.03f, d * 0.015f);
                }
            }
        }

        /// <summary>Sand at a cell of the seabed: light drifting over it, slopes lit from the left, ripple marks up close.</summary>
        (byte, V3) sand(int c, int r, int i)
        {
            V3 p = buf.par[i];
            float zd = buf.depth[i];
            float e = seabed.spread(p.x, p.z);
            var (sx, sz) = seabed.slope(p.x, p.z);
            if (e < 1 && !seabed.bare)
            {
                // the body of the anemone: a dim grain that fades out into the sand
                V3 nrm = norm(new V3(-sx, 1, -sz));
                float l = (0.08f + 0.16f * max(0, dot(nrm, sideLight))) * smooth(1.1f, 0.75f, e) * armFog(zd);
                if (l < 0.07f) return (0, V3.zero);
                return (l > 0.15f ? ch(':') : ch('.'), Anemone.dimTint * (0.22f + l));
            }
            // past about as far behind the anemone as the eye is in front of it, haze
            float fade = smooth(12.5f, 7.5f, zd);
            if (fade <= 0) return (0, V3.zero);
            // the lit lip of a dune, where the sand behind it is a good way further off
            // (on level ground the row above is `down / (down - 1)` times as far away)
            float down = r + 0.5f - cam.cy;
            bool lip = r > 0 && down > 1.6f && zd < 7 && buf.mat[i - cols] == Mat.sand
                && buf.depth[i - cols] > zd * down / (down - 1) * 1.25f + 0.3f;
            if (!((c & 1) == 0 || lip)) return (0, V3.zero);
            float b = 0.4f + 0.6f * vnoise(p.x * 1.25f + time * 0.07f, p.z * 1.25f - time * 0.05f);
            b *= clampf(0.62f + 4.5f * (0.7f * sx - 0.45f * sz), 0.12f, 1.5f);
            if (lip) b = max(b, 0.7f) * 1.25f;
            b *= 1 + 0.35f * sin(p.z * 11 + 4 * vnoise(p.x * 0.7f, p.z * 0.7f)) * smooth(6.5f, 3.5f, zd);
            b *= fade;
            // it is dark under the anemone
            if (!seabed.bare)
            {
                float ex = p.x / (anemone.rx * 1.25f), ez = p.z / 1.0f;
                b *= 0.15f + 0.85f * smooth(0.45f, 1.25f, sqrt(ex * ex + ez * ez));
            }
            if (showCrab)
            {
                float dx = p.x - crab.pos.x, dz = (p.z - crab.pos.z) * 1.3f;
                b *= 0.2f + 0.8f * smooth(0.12f, 0.42f, sqrt(dx * dx + dz * dz));
            }
            if (b <= 0.1f) return (0, V3.zero);
            return (b > 0.52f ? ch(':') : ch('.'), new V3(0.56f, 0.58f, 0.68f) * (0.3f + 0.55f * min(b, 1.3f)));
        }

        void drawParticles()
        {
            V3 blue = rgb(104, 160, 250);
            foreach (var s in snow)
            {
                V3 p = cam.project(s.p);
                if (p.z < 0.6f) continue;
                float w = 0.5f + 0.5f * sin(time * s.sp + s.ph);
                float b = 0.3f + 0.7f * w * w;
                byte g = b < 0.5f ? ch('.') : (b < 0.8f ? ch('+') : ch('*'));
                buf.plot(p, g, blue * (b * (0.45f + 0.55f * fog(p.z))));
            }
            V3 dust = rgb(226, 204, 164);
            foreach (var s in silt)
            {
                V3 p = cam.project(s.p);
                if (p.z < 0.6f) continue;
                if (s.grain)
                {
                    buf.plot(p, s.v.y > 0 ? ch('\'') : ch(','), dust * (0.9f * fog(p.z)));
                    continue;
                }
                // thick at first and hiding what is behind it; thinned out, it only shows against the sand and the water
                float f = 1 - s.age / s.life;
                if (f < 0.5f)
                {
                    if (!(p.x >= 0 && p.y >= 0 && p.x < cols && p.y < rows)) continue;
                    byte m = buf.mat[(int)p.y * cols + (int)p.x];
                    if (m != Mat.empty && m != Mat.sand && m != Mat.direct) continue;
                }
                buf.plot(p, f > 0.5f ? ch(':') : ch('.'), dust * ((0.4f + 0.6f * f) * fog(p.z)));
            }
            V3 pale = rgb(170, 214, 255);
            foreach (var b in bubbles)
            {
                if (b.delay > 0) continue;
                V3 p = cam.project(b.p);
                if (p.z < 0.6f) continue;
                byte g = b.size < 0.4f ? ch('.') : (b.size < 0.75f ? ch('o') : ch('O'));
                buf.plot(p, g, pale * (0.85f * fog(p.z)));
            }
        }

        /// <summary>What shows through where nothing was drawn: shafts of light.</summary>
        (byte, V3) background(int c, int r)
        {
            // light falls in slanted lanes; the dashes on a lane creep downwards
            int lane = c + r;
            if (lane % 3 == 0)
            {
                float band = vnoise(lane * 0.042f + time * 0.025f, 3.7f);
                float inten = max(0, band - 0.56f) / 0.44f;
                inten *= smooth(cam.cy + 8, cam.cy - 14, r);
                if (inten > 0.04f)
                {
                    int shift = (int)(time * 1.3f);
                    if (hash01(lane, (r - shift) >> 2) < 0.5f)
                    {
                        return (ch('/'), new V3(0.30f, 0.37f, 0.52f) * (0.22f + 0.7f * inten));
                    }
                }
            }
            return (0, V3.zero);
        }

        void resolve()
        {
            int n = 0;
            float armN = Anemone.ramp.Length;
            float bodyN = Fish.ramp.Length;
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    int i = r * cols + c;
                    switch (buf.mat[i])
                    {
                        case Mat.empty:
                        {
                            var (g, col) = background(c, r);
                            buf.glyph[i] = g;
                            buf.color[i] = col;
                            break;
                        }
                        case Mat.sand:
                        {
                            var (g, col) = sand(c, r, i);
                            if (g == 0) (g, col) = background(c, r);
                            buf.glyph[i] = g;
                            buf.color[i] = col;
                            break;
                        }
                        case Mat.direct:
                            n += 1;
                            break;

                        case Mat.body:
                        {
                            n += 1;
                            float l = buf.lum[i];
                            var (@base, mark) = Fish.skin(buf.par[i]);
                            if (mark == 3)
                            {
                                // the dark edge of a bar
                                buf.glyph[i] = ch('|');
                                buf.color[i] = @base * (0.45f + 0.5f * l);
                                break;
                            }
                            if (mark == 4)
                            {
                                buf.glyph[i] = ch('_');
                                buf.color[i] = @base * (0.5f + 0.5f * l);
                                break;
                            }
                            if (mark == 2)
                            {
                                buf.glyph[i] = ch('@');
                                buf.color[i] = @base;
                                break;
                            }
                            if (mark == 1)
                            {
                                buf.glyph[i] = ch('0');
                                buf.color[i] = @base * min(1, 0.6f + 0.6f * l);
                                break;
                            }
                            Rim e = buf.rim(c, r);
                            if (e.edge && l < 0.5f)
                            {
                                buf.glyph[i] = Glyphs.rimGlyph(e.gx, e.gy, round: true);
                                buf.color[i] = @base * (0.3f + 0.6f * l);
                            }
                            else
                            {
                                int k = min((int)(pow(l, 0.85f) * bodyN), Fish.ramp.Length - 1);
                                buf.glyph[i] = Fish.ramp[k];
                                buf.color[i] = @base * (0.36f + 0.7f * l);
                            }
                            break;
                        }

                        case Mat.shell:
                        case Mat.limb:
                        {
                            n += 1;
                            var (g, col) = crabCell(c, r);
                            buf.glyph[i] = g;
                            buf.color[i] = col;
                            break;
                        }

                        case Mat.arm:
                        {
                            float l = buf.lum[i];
                            Rim e = buf.rim(c, r);
                            if (e.edge)
                            {
                                n += 1;
                                V3 p = buf.par[i];
                                byte g;
                                if (abs(e.gx) + abs(e.gy) < 0.5f)
                                {
                                    g = Glyphs.strokeGlyph(p.y, p.z);
                                }
                                else
                                {
                                    g = Glyphs.rimGlyph(e.gx, e.gy, round: false);
                                }
                                float lb = max(l, 0.17f);
                                buf.glyph[i] = g;
                                buf.color[i] = lerp(Anemone.dimTint, Anemone.tipTint, smooth(0.15f, 0.7f, lb)) * (0.3f + 0.7f * lb);
                            }
                            else if (l < 0.09f)
                            {
                                buf.glyph[i] = 0;
                                buf.color[i] = V3.zero;
                            }
                            else
                            {
                                n += 1;
                                int k = min((int)(pow(l, 0.8f) * armN), Anemone.ramp.Length - 1);
                                buf.glyph[i] = Anemone.ramp[k];
                                buf.color[i] = lerp(Anemone.dimTint, Anemone.tipTint, smooth(0.1f, 0.65f, l)) * (0.3f + 0.72f * l);
                            }
                            break;
                        }
                    }
                }
            }
            charCount = n;
        }

        (byte, V3) crabCell(int c, int r)
        {
            CellBuffer b = buf;
            int i = r * cols + c;
            float l = b.lum[i];
            V3 p = b.par[i];
            byte fill = Crab.ramp[min((int)(pow(l, 0.85f) * Crab.ramp.Length), Crab.ramp.Length - 1)];
            if (b.mat[i] == Mat.limb)
            {
                V3 @base = Crab.limbColor(p.x);
                Rim e = b.rim(c, r);
                if (p.x < 2 && !crab.outlinedLegs)
                {
                    // a leg is a bundle of strokes that run along it, darker at its edges
                    return (Glyphs.strokeGlyph(p.y, p.z), @base * ((0.42f + 0.58f * l) * (e.edge ? 0.5f : 1)));
                }
                if (e.edge) return (Glyphs.rimGlyph(e.gx, e.gy, round: true), @base * (0.42f + 0.58f * l));
                return (fill, @base * (0.4f + 0.66f * l));
            }
            bool eye = b.oid[i] != Crab.shellOid;
            var (sb, mark) = crab.skin(p, eye);
            if (mark == 2) return (ch('@'), sb);
            if (eye) return (ch('0'), sb * min(1, 0.55f + 0.6f * l));
            Rim re = b.rim(c, r);
            // only the sides get an outline: the shell is a few rows high
            if (re.edge && abs(re.gx) > abs(re.gy)) return (re.gx > 0 ? ch('(') : ch(')'), sb * (0.4f + 0.6f * l));
            return (fill, sb * (0.4f + 0.66f * l));
        }

        void drawHUD()
        {
            if (!(rows > 24 && cols > 60)) return;
            string text = hudText ?? (showFish
                ? string.Format(CultureInfo.InvariantCulture, "tail {0:0.0} Hz   speed {1:0.00}   chars {2}", fish.hz, fish.speed, charCount)
                : "chars " + charCount.ToString(CultureInfo.InvariantCulture));
            const int row = 2;
            int col = 4;
            V3 tint = new V3(0.50f, 0.55f, 0.63f);
            foreach (char chr in text)
            {
                if (col >= cols - 1) break;
                byte b = chr < 128 ? (byte)chr : (byte)'?';
                int i = row * cols + col;
                buf.glyph[i] = b == 32 ? (byte)0 : b;
                buf.color[i] = tint;
                col += 1;
            }
        }

        static float ink(byte g)
        {
            switch (g)
            {
                case 0: case 32: return 0;
                case 46: case 44: case 39: case 96: return 0.3f;            // . , ' `
                case 45: case 95: case 58: case 59: case 47: case 92: case 124: case 40: case 41: case 43: case 61: case 42: return 0.6f;
                default: return 1;
            }
        }

        static byte b8(float x) => (byte)(clamp01(x) * 255);

        void pack()
        {
            int n = cols * rows;
            for (int i = 0; i < n; i++)
            {
                byte g = buf.glyph[i];
                V3 c = buf.color[i];
                cells[i * 4] = b8(c.x);
                cells[i * 4 + 1] = b8(c.y);
                cells[i * 4 + 2] = b8(c.z);
                cells[i * 4 + 3] = g > 32 && g < 127 ? (byte)(g - 32) : (byte)0;
                glowA[i] = c * ink(g);
            }
            // blur: wide across, narrow down (cells are twice as tall as wide)
            blurH(glowA, glowB, 3);
            blurH(glowB, glowA, 2);
            blurV(glowA, glowB, 1);
            blurV(glowB, glowA, 1);
            for (int i = 0; i < n; i++)
            {
                V3 c = glowA[i];
                glow[i * 4] = b8(c.x);
                glow[i * 4 + 1] = b8(c.y);
                glow[i * 4 + 2] = b8(c.z);
                glow[i * 4 + 3] = 255;
            }
        }

        void blurH(V3[] src, V3[] dst, int rad)
        {
            float k = 1f / (2 * rad + 1);
            for (int r = 0; r < rows; r++)
            {
                int o = r * cols;
                V3 sum = V3.zero;
                for (int c = -rad; c <= rad; c++) sum += src[o + min(max(c, 0), cols - 1)];
                for (int c = 0; c < cols; c++)
                {
                    dst[o + c] = sum * k;
                    sum += src[o + min(c + rad + 1, cols - 1)] - src[o + max(c - rad, 0)];
                }
            }
        }

        void blurV(V3[] src, V3[] dst, int rad)
        {
            float k = 1f / (2 * rad + 1);
            for (int c = 0; c < cols; c++)
            {
                V3 sum = V3.zero;
                for (int r = -rad; r <= rad; r++) sum += src[min(max(r, 0), rows - 1) * cols + c];
                for (int r = 0; r < rows; r++)
                {
                    dst[r * cols + c] = sum * k;
                    sum += src[min(r + rad + 1, rows - 1) * cols + c] - src[max(r - rad, 0) * cols + c];
                }
            }
        }

        /// <summary>The frame as plain text (for tests and curiosity).</summary>
        public string text()
        {
            var sb = new StringBuilder(rows * (cols + 2));
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    byte g = buf.glyph[r * cols + c];
                    sb.Append(g > 32 && g < 127 ? (char)g : ' ');
                }
                sb.Append('\n');
            }
            return sb.ToString();
        }
    }
}
