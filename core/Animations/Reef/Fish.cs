// Ported from Sources/AsciiReef/Fish.swift of https://github.com/a0s/ascii-reef (MIT).
using System.Text;
using static AsciiSS.Reef.M;

namespace AsciiSS.Reef
{
    public sealed class SwimBounds
    {
        public Seabed seabed;
        public float halfW;  // half the width of the view at the anemone's depth
        public float top;    // height of the top edge of the view there
        public V3 eye;       // where the camera is
        public float yLo;    // as low as the fish goes: its belly all but on the sand
        public float zLo;
        public float zHi;
        public float home;   // half width of the anemone
        public float homeZ;  // and half its depth
        /// <summary>How far down the fish swims: the bottom of its range as a share of
        /// the way up from the lowest it can go to the top of the range. 0 lets
        /// it go all the way down, 1 keeps it at the top.</summary>
        public float lowest = 0;
        /// <summary>The crab, when there is one: the fish rides up over it.</summary>
        public V3? crab;
        public bool crabClawsUp = false;

        /// <summary>As high as the fish can be at this depth and still be in view whole.</summary>
        public float ceiling(float z)
        {
            float k = max(eye.z - z, 1) / eye.z;
            return max(eye.y + (top - eye.y) * k - 0.66f, yLo + 0.45f);
        }

        /// <summary>Pull a point back to where the whole fish is still in view: the
        /// nearer it comes, the less room there is.</summary>
        public V3 fit(V3 p, float side = 0.9f)
        {
            float k = max(eye.z - p.z, 1) / eye.z;
            float xr = max(halfW * k - side, 0.3f);
            return new V3(min(max(p.x, -xr), xr), min(max(p.y, yLo), ceiling(p.z)), p.z);
        }

        /// <summary>As low as the fish goes at a place. Over the anemone that is higher:
        /// the arms get out of its way, the crown they grow from cannot.</summary>
        public float bed(float x, float z)
        {
            float y = yLo + seabed.height(x, z) + max(0.55f - yLo, 0) * smooth(1.3f, 0.5f, seabed.spread(x, z));
            if (crab is V3 c)
            {
                float dx = x - c.x, dz = z - c.z;
                y = max(y, c.y + 0.62f * smooth(0.8f, 0.3f, sqrt(dx * dx + dz * dz)));
            }
            return y;
        }

        /// <summary>Bring a point at the top of the range down to a height to swim at,
        /// anywhere from the bottom of the range up, for a random `u` in 0..&lt;1.
        /// The two ends come up more often than the middle: the fish spends
        /// most of its time on the way from one height to another as it is.</summary>
        public V3 level(V3 p, float u)
        {
            float share = lerp(lowest, 1, 0.5f - 0.5f * cos(PI * u));
            return new V3(p.x, lerp(bed(p.x, p.z), p.y, share), p.z);
        }
    }

    /// <summary>A clownfish: a bending body of revolution plus fins made of single rays.</summary>
    public sealed class Fish : IMover
    {
        public static readonly V3 orange = rgb(255, 126, 26);
        public static readonly V3 deep = rgb(230, 72, 20);
        public static readonly V3 face = rgb(255, 172, 62);
        public static readonly V3 white = rgb(250, 248, 240);
        public static readonly V3 dark = rgb(104, 80, 148);
        public static readonly V3 rimTint = rgb(208, 224, 255);
        public static readonly V3 eyeTint = rgb(255, 236, 170);
        public static readonly byte[] ramp = Encoding.ASCII.GetBytes("-=+#@&%8BQ$");
        public const ushort oid = 1;
        /// <summary>body length in world units</summary>
        public const float L = 1.2f;

        // half height of the body along its length (0 = nose, 1 = root of the tail)
        static readonly float[] profS = { 0, 0.02f, 0.06f, 0.12f, 0.20f, 0.30f, 0.42f, 0.55f, 0.68f, 0.80f, 0.90f, 1.0f };
        static readonly float[] profH = { 0, 0.074f, 0.124f, 0.168f, 0.206f, 0.236f, 0.248f, 0.236f, 0.194f, 0.132f, 0.086f, 0.070f };
        public static readonly V3 eyeAt = new V3(0.5f - 0.09f, 0.055f, 0);
        public const float eyeR = 0.044f;
        public static readonly V3 pupilTint = rgb(74, 64, 124);

        public static float halfHeight(float s)
        {
            if (s <= 0) return 0;
            if (s >= 1) return profH[profH.Length - 1];
            int i = 1;
            while (profS[i] < s) i += 1;
            float t = (s - profS[i - 1]) / (profS[i] - profS[i - 1]);
            return lerp(profH[i - 1], profH[i], t);
        }

        /// <summary>A plump head that thins out towards the tail.</summary>
        public static float halfWidth(float s) => halfHeight(s) * (0.68f - 0.38f * min(s, 1));

        /// <summary>Colour of the skin at a point of the unbent body. `mark` is 1 on the
        /// iris, 2 on the pupil, 3 on the dark edge of a bar and 4 on the mouth.</summary>
        public static (V3 color, int mark) skin(V3 lp)
        {
            float s = 0.5f - lp.x;
            float h = max(halfHeight(s), 1e-3f);
            float v = clampf(lp.y / h, -1, 1);

            float ex = lp.x - eyeAt.x, ey = lp.y - eyeAt.y;
            float ed = sqrt(ex * ex + ey * ey);
            if (ed < eyeR * 0.5f) return (pupilTint, 2);
            if (ed < eyeR) return (eyeTint, 1);

            // the mouth: a slit round the tip of the snout, corners turned down
            if (s < 0.036f && abs(lp.y - (-0.010f - 0.35f * s)) < 0.010f) return (dark, 4);

            // three white bars, each edged in dark
            float d1 = abs(s - (0.222f - 0.030f * v)) - 0.046f;
            float d2 = abs(s - (0.535f - 0.045f * (1 - v * v))) - (0.058f + 0.012f * v);
            float d3 = abs(s - 0.885f) - 0.030f;
            float d = min(d1, min(d2, d3));
            if (d < 0) return (white, 0);
            if (d < 0.011f) return (dark, 3);

            V3 c = lerp(deep, orange, smooth(-1.4f, 0.2f, v));
            c = lerp(c, face, smooth(0.17f, 0.02f, s) * 0.8f);
            return (c, 0);
        }

        public static V3 finColor(float q)
        {
            if (q < 0.5f) return lerp(deep, orange, q * 2);
            if (q < 0.62f) return lerp(orange, dark, (q - 0.5f) / 0.12f);
            if (q < 0.84f) return dark;
            return rimTint;
        }

        // state
        public V3 pos = new V3(0.9f, 1.35f, 0.35f);
        public V3 vel = V3.zero;
        public float yaw = PI;
        public float pitch = 0;
        public float roll = 0;
        public float yawRate = 0;
        public float bend = 0;
        public float speed = 0.25f;
        public float effort = 0.4f;
        public float hz = 1.2f;
        public float phase = 0;
        public float pect = 0;
        public V3 F = new V3(-1, 0, 0), U = new V3(0, 1, 0), S = new V3(0, 0, -1);

        public V3 Pos => pos;
        public V3 Vel => vel;

        enum Leg { cruise, toRest, resting, approach, gazing, visit, peering }

        V3 target = new V3(-0.8f, 1.2f, 0.3f);
        public string mood => leg.ToString();
        Leg leg = Leg.cruise;
        int legCount = 0;
        int sinceApproach = 0;
        int sinceCrab = 0;
        float crabSide = 1;
        float restLeft = 0;
        float legEffort = 0.6f;
        float legTime = 0;

        void pickTarget(RNG rng, SwimBounds b)
        {
            legCount += 1;
            sinceApproach += 1;
            legTime = 0;
            restLeft = rng.range(3.5f, 9);

            if (leg == Leg.gazing || leg == Leg.peering)
            {
                // done looking: turn round and go back in among the arms
                float side = pos.x > 0 ? -1 : 1;
                target = new V3(side * rng.range(0.1f, 0.6f) * b.home, rng.range(1.1f, 1.5f), rng.range(0.2f, 0.8f));
                leg = Leg.cruise;
                legEffort = rng.range(0.45f, 0.6f);
                return;
            }

            // and now and then it goes to see what the crab is up to
            sinceCrab += 1;
            if (b.crab is V3 c && sinceCrab > 9)
            {
                sinceCrab = -rng.@int(8);
                crabSide = pos.x > c.x ? 1 : -1;
                target = beside(c);
                leg = Leg.visit;
                legEffort = rng.range(0.4f, 0.55f);
                return;
            }

            // Now and then swim straight up to the glass and have a look at
            // whoever is out there.
            if (legCount == 1 || (sinceApproach > 4 && rng.uni() < 0.25f))
            {
                sinceApproach = 0;
                float x = rng.range(-0.22f, 0.22f);
                // as close as it can come and still turn round inside the view
                float z = min(rng.range(2.0f, 2.35f), b.eye.z * (1 - 0.86f / b.halfW));
                // a third of the way up from eye level, so the whole face fits
                float k = (b.eye.z - z) / b.eye.z;
                float y = b.eye.y + (b.top - b.eye.y) * k * rng.range(0.3f, 0.4f);
                target = b.fit(new V3(x, 0, z), side: 0.5f);
                target.y = y;
                leg = Leg.approach;
                legEffort = rng.range(0.4f, 0.55f);
                return;
            }

            V3 best = target;
            bool rest = false;
            for (int n = 0; n < 14; n++)
            {
                float r = rng.uni();
                V3 t;
                bool isRest = false;
                if (r < 0.2f)
                {
                    // a quiet place among the arms
                    t = new V3(rng.range(-0.6f, 0.6f) * b.home, rng.range(1.05f, 1.35f), rng.range(0.35f, 0.85f));
                    isRest = true;
                }
                else if (r < 0.68f)
                {
                    // around and above the anemone
                    t = new V3(rng.range(-1.2f, 1.2f) * b.home, rng.range(1.1f, 1.9f), rng.range(0.0f, 1.05f));
                }
                else
                {
                    // out into open water
                    t = new V3(rng.range(-b.halfW, b.halfW), rng.range(1.1f, b.top), rng.range(b.zLo, b.zHi));
                }
                t = b.fit(t);
                // All three kinds of place start about as high as a wide
                // screen has room for, so `fit` used to bring nearly every one
                // down to that one height, and there the fish stayed. What comes
                // out of `fit` is the top of the range now.
                t = b.level(t, rng.uni());
                best = t;
                rest = isRest;
                V3 d = t - pos;
                float hl = sqrt(d.x * d.x + d.z * d.z);
                if (length(d) > 0.8f && abs(d.x) > 0.6f * hl) break;
            }
            target = best;
            leg = rest ? Leg.toRest : Leg.cruise;
            legEffort = rest ? rng.range(0.35f, 0.5f) : rng.range(0.42f, 0.85f);
        }

        /// <summary>Where to hang to look at the crab: off to one side, nose just over it.</summary>
        V3 beside(V3 c) => new V3(c.x + crabSide * 0.8f, c.y + 0.62f, c.z + 0.2f);

        public void update(float dt, float t, RNG rng, SwimBounds b)
        {
            legTime += dt;
            if (leg == Leg.visit || leg == Leg.peering)
            {
                if (b.crab is V3 c0) target = beside(c0); else pickTarget(rng, b);
            }
            V3 to = target - pos;
            float dist = length(to);

            switch (leg)
            {
                case Leg.resting:
                case Leg.gazing:
                    restLeft -= dt;
                    if (restLeft <= 0) pickTarget(rng, b);
                    break;
                case Leg.toRest:
                    if (dist < 0.26f) leg = Leg.resting; else if (legTime > 24) pickTarget(rng, b);
                    break;
                case Leg.approach:
                    if (dist < 0.3f || legTime > 20)
                    {
                        leg = Leg.gazing;
                        restLeft = rng.range(3.5f, 6);
                    }
                    break;
                case Leg.visit:
                    if (dist < 0.3f || legTime > 20)
                    {
                        leg = Leg.peering;
                        restLeft = rng.range(4, 7);
                    }
                    break;
                case Leg.peering:
                    restLeft -= dt;
                    if (b.crabClawsUp)
                    {
                        // claws up: it bolts for the anemone
                        pickTarget(rng, b);
                        legEffort = 0.85f;
                        effort = 0.9f;
                    }
                    else if (restLeft <= 0)
                    {
                        pickTarget(rng, b);
                    }
                    break;
                case Leg.cruise:
                    if (dist < 0.34f || legTime > 22) pickTarget(rng, b);
                    break;
            }
            bool resting = leg == Leg.resting || leg == Leg.gazing || leg == Leg.peering;
            to = target - pos;
            dist = length(to);

            float hl = max(sqrt(to.x * to.x + to.z * to.z), 1e-4f);
            float wantYaw = atan2(to.z, to.x);
            float wantPitch = clampf(atan2(to.y, hl), -0.42f, 0.42f) * 0.7f;
            float wantEffort = clampf(0.3f + dist * 0.22f, 0.3f, legEffort);
            // ease off well before the glass
            if (leg == Leg.approach) wantEffort = clampf(0.08f + dist * 0.32f, 0.08f, legEffort);
            if (leg == Leg.resting)
            {
                // hang side-on, looking around a little
                float look = 0.3f * sin(t * 0.23f) + 0.12f * sin(t * 0.61f);
                wantYaw = cos(yaw) >= 0 ? look : PI + look;
                wantPitch = 0.07f * sin(t * 0.47f);
                wantEffort = 0.05f;
            }
            else if (leg == Leg.gazing)
            {
                // face the eye, turning the head a little from side to side
                V3 e = b.eye - pos;
                wantYaw = atan2(e.z, e.x) + 0.2f * sin(t * 0.8f) + 0.06f * sin(t * 1.9f);
                wantPitch = -0.05f + 0.05f * sin(t * 0.47f);
                wantEffort = 0.05f;
            }
            else if (leg == Leg.peering && b.crab is V3 c)
            {
                V3 e = c - pos;
                wantYaw = atan2(e.z, e.x) + 0.08f * sin(t * 0.9f);
                wantPitch = clampf(atan2(e.y, max(sqrt(e.x * e.x + e.z * e.z), 1e-3f)), -0.35f, 0) * 0.7f;
                wantEffort = 0.05f;
            }

            float dyaw = wrapAngle(wantYaw - yaw);
            float maxTurn = resting ? 0.5f : 0.6f + 1.1f * effort + (dist < 0.9f ? 0.8f : 0);
            float wantRate = clampf(dyaw * 1.8f, -maxTurn, maxTurn);
            yawRate += (wantRate - yawRate) * min(1, dt * 2.5f);
            yaw = wrapAngle(yaw + yawRate * dt);
            pitch += (wantPitch - pitch) * min(1, dt * 1.3f);
            roll += (clampf(yawRate * 0.2f, -0.28f, 0.28f) - roll) * min(1, dt * 2);
            bend += (yawRate - bend) * min(1, dt * 4);
            effort += (wantEffort - effort) * min(1, dt * 1.4f);

            hz = 0.75f + 1.5f * effort;
            phase += TAU * hz * dt;
            if (phase > 1000 * TAU) phase -= 1000 * TAU;
            pect += TAU * (0.8f + 0.6f * (1 - effort)) * dt;
            if (pect > 1000 * TAU) pect -= 1000 * TAU;

            // every sweep of the tail gives a push, twice per beat
            float want = resting ? 0 : (0.12f + 0.8f * effort) * (1 - 0.55f * min(1, abs(dyaw) / 2.2f));
            want *= 1 + 0.22f * sin(2 * phase);
            speed += (want - speed) * min(1, dt * 1.3f);

            float cp = cos(pitch);
            F = new V3(cp * cos(yaw), sin(pitch), cp * sin(yaw));
            V3 s0 = norm(cross(F, new V3(0, 1, 0)), new V3(0, 0, 1));
            V3 u0 = cross(s0, F);
            U = u0 * cos(roll) + s0 * sin(roll);
            S = s0 * cos(roll) - u0 * sin(roll);

            vel = F * speed;
            pos += vel * dt;
            if (resting)
            {
                pos += (target - pos) * min(1, dt * 0.2f);
                pos.y += 0.03f * sin(t * 0.9f) * dt;
            }
            // and it rides up over the crown of the anemone, not through it:
            // the head and the tail have to clear it as well as the middle
            V3 reach = F * (0.45f * L);
            V3 head = pos + reach, tail = pos - reach;
            float bedY = max(b.bed(pos.x, pos.z), b.bed(head.x, head.z), b.bed(tail.x, tail.z));
            if (pos.y < bedY) pos.y += (bedY - pos.y) * min(1, dt * 3);
        }

        /// <summary>Sideways displacement of the spine: the swimming wave plus the curl
        /// of a turn.</summary>
        float lateral(float s)
        {
            float amp = 0.04f + 0.075f * effort;
            float env = 0.08f + 0.92f * pow(max(s, 0), 1.8f);
            float c = s - 0.4f;
            return amp * env * sin(phase - TAU * 0.85f * s) + bend * 0.2f * c * c;
        }

        V3 world(float lx, float ly, float lz) => pos + (F * lx + U * ly + S * lz) * L;

        /// <summary>Is a world point inside the body? Returns where to push it to if so.</summary>
        public V3? PushOut(V3 p, float margin)
        {
            V3 d = p - pos;
            float lx = dot(d, F), ly = dot(d, U), lz = dot(d, S);
            float a = 0.54f * L + margin, b = 0.28f * L + margin, c = 0.17f * L + margin;
            float q = (lx * lx) / (a * a) + (ly * ly) / (b * b) + (lz * lz) / (c * c);
            if (q >= 1 || q < 1e-6f) return null;
            float k = 1 / sqrt(q);
            return pos + F * (lx * k) + U * (ly * k) + S * (lz * k);
        }

        // MARK: drawing

        void ray(CellBuffer buf, Camera cam, V3 a, V3 m, V3 b, float bright)
        {
            const int n = 7;
            V3 prev = cam.project(a);
            for (int k = 1; k <= n; k++)
            {
                float q = (float)k / n;
                V3 ab = lerp(a, m, q), mb = lerp(m, b, q);
                V3 cur = cam.project(lerp(ab, mb, q));
                V3 col = finColor(q - 0.5f / n) * (bright * (0.45f + 0.55f * fog(cur.z)));
                buf.stroke(prev, cur, col);
                prev = cur;
            }
        }

        void ray(CellBuffer buf, Camera cam, V3 a, V3 b, float bright) => ray(buf, cam, a, (a + b) * 0.5f, b, bright);

        const int NS = 34, NT = 22;
        readonly V3[] P = new V3[NS * NT];
        readonly V3[] LP = new V3[NS * NT];
        readonly V3[] C = new V3[NS];
        readonly Vtx[] V = new Vtx[NS * NT];

        /// <summary>A fin gets about one ray per column it covers, so it reads as a
        /// row of strokes at any distance.</summary>
        int rays(Camera cam, float s0, float s1, float y)
        {
            V3 a = cam.project(world(0.5f - s0, y, lateral(s0)));
            V3 b = cam.project(world(0.5f - s1, y, lateral(s1)));
            float d = max(abs(b.x - a.x), abs(b.y - a.y) * 1.5f);
            return min(max((int)(d * 0.92f) + 1, 5), 72);
        }

        public void draw(CellBuffer buf, Camera cam, float time)
        {
            // body
            for (int i = 0; i < NS; i++)
            {
                float s = pow((float)i / (NS - 1), 1.25f);
                float h = halfHeight(s), w = halfWidth(s);
                float lat = lateral(s);
                C[i] = world(0.5f - s, 0, lat);
                for (int j = 0; j < NT; j++)
                {
                    float a = (float)j / NT * TAU;
                    // not quite an ellipse: narrower along the back and the belly
                    float ca = cos(a);
                    float ly = h * sin(a), lz = w * (ca < 0 ? -1 : 1) * pow(abs(ca), 1.25f);
                    LP[i * NT + j] = new V3(0.5f - s, ly, lz);
                    // the eyes stand out from the head, so they show from the front too
                    float ex = 0.5f - s - eyeAt.x, ey = ly - eyeAt.y;
                    float ed = sqrt(ex * ex + ey * ey) / (eyeR * 1.7f);
                    float bulge = 0;
                    if (ed < 1 && abs(ca) > 0.3f)
                    {
                        float q = 1 - ed * ed;
                        bulge = (ca < 0 ? -1 : 1) * 0.026f * q * q;
                    }
                    P[i * NT + j] = world(0.5f - s, ly, lz + bulge + lat);
                }
            }
            for (int i = 0; i < NS; i++)
            {
                int ia = max(i - 1, 0), ib = min(i + 1, NS - 1);
                for (int j = 0; j < NT; j++)
                {
                    int k = i * NT + j;
                    int ja = (j + NT - 1) % NT, jb = (j + 1) % NT;
                    V3 ds = P[ib * NT + j] - P[ia * NT + j];
                    V3 da = P[i * NT + jb] - P[i * NT + ja];
                    V3 n = norm(cross(da, ds), F);
                    if (dot(n, P[k] - C[i]) < 0) n = -n;
                    if (i == 0) n = F;
                    V3 toCam = norm(cam.pos - P[k]);
                    float diff = max(0, dot(n, lightDir));
                    float head = max(0, dot(n, toCam));
                    float l = 0.3f + 0.5f * diff + 0.3f * head * head;
                    // light rippling down from the surface
                    l *= 0.82f + 0.36f * vnoise(P[k].x * 3.1f + time * 0.9f, P[k].y * 2.2f + P[k].z * 3.1f - time * 0.6f);
                    V3 sp = cam.project(P[k]);
                    V[k] = new Vtx(sp, min(l, 1) * (0.45f + 0.55f * fog(sp.z)), LP[k]);
                }
            }
            for (int i = 0; i < NS - 1; i++)
            {
                for (int j = 0; j < NT; j++)
                {
                    int jb = (j + 1) % NT;
                    buf.tri(V[i * NT + j], V[(i + 1) * NT + j], V[i * NT + jb], Mat.body, oid);
                    buf.tri(V[i * NT + jb], V[(i + 1) * NT + j], V[(i + 1) * NT + jb], Mat.body, oid);
                }
            }

            // eyes: one sure mark each, the near one wins the depth test
            foreach (float side in Sides)
            {
                float s = 0.5f - eyeAt.x;
                float w = halfWidth(s);
                float hh = halfHeight(s);
                float y = eyeAt.y;
                float z = w * sqrt(1 - (y * y) / (hh * hh)) * side;
                V3 sp = cam.project(world(eyeAt.x, y, z + lateral(s)) + S * (side * 0.004f));
                // only when the fish is so small that the eye could fall between cells
                float cols = eyeR * L * cam.focal * cam.aspect / sp.z;
                if (cols > 1.2f) continue;
                sp.z -= 0.012f;
                buf.plot(sp, ch('@'), eyeTint);
            }

            const float lit = 0.95f;

            // dorsal fin: two lobes with a notch between them
            int nd = rays(cam, 0.24f, 0.81f, 0.2f);
            for (int i = 0; i < nd; i++)
            {
                float u = (float)i / (nd - 1);
                float s = 0.24f + 0.57f * u;
                float l1 = u < 0.52f ? pow(sin(PI * u / 0.52f), 0.55f) * 0.12f : 0;
                float l2 = u > 0.42f ? pow(sin(PI * (u - 0.42f) / 0.58f), 0.6f) * 0.15f : 0;
                float h = max(max(l1, l2), 0.03f);
                float lean = 0.03f + 0.2f * u * u;
                float y0 = halfHeight(s) * 0.9f;
                float st = s + h * lean;
                float flutter = 0.012f * sin(phase * 1.3f - 9 * u);
                V3 a = world(0.5f - s, y0, lateral(s));
                V3 b = world(0.5f - st, y0 + h, lateral(st + 0.04f) + flutter);
                ray(buf, cam, a, b, lit);
            }

            // anal fin
            int na = rays(cam, 0.60f, 0.83f, -0.15f);
            for (int i = 0; i < na; i++)
            {
                float u = (float)i / (na - 1);
                float s = 0.60f + 0.23f * u;
                float h = 0.03f + 0.1f * pow(sin(PI * u), 0.6f);
                float y0 = -halfHeight(s) * 0.9f;
                float st = s + h * 0.45f;
                V3 a = world(0.5f - s, y0, lateral(s));
                V3 b = world(0.5f - st, y0 - h, lateral(st + 0.04f));
                ray(buf, cam, a, b, lit * 0.8f);
            }

            foreach (float side in Sides)
            {
                // pelvic fins
                const float ps = 0.37f;
                V3 pb = new V3(0.5f - ps, -halfHeight(ps) * 0.88f, side * halfWidth(ps) * 0.45f);
                for (int k = 0; k < 6; k++)
                {
                    float u = k / 5f;
                    float ang = 0.3f + 0.75f * u;
                    float len = 0.15f * (1 - 0.35f * abs(u - 0.45f) * 2);
                    V3 tip = pb + new V3(-sin(ang), -cos(ang), side * 0.28f) * len;
                    V3 a = world(pb.x, pb.y, pb.z + lateral(ps));
                    V3 b = world(tip.x, tip.y, tip.z + lateral(0.5f - tip.x));
                    ray(buf, cam, a, b, lit * 0.8f);
                }

                // pectoral fins beat like oars
                const float qs = 0.31f;
                V3 hinge = new V3(0.5f - qs, -0.22f * halfHeight(qs), side * halfWidth(qs) * 0.9f);
                float beat = pect + (side > 0 ? 0 : 2.2f);
                float open = 0.62f + 0.36f * sin(beat) - 0.25f * effort;
                V3 back = norm(new V3(-1, -0.18f, 0));
                V3 @out = norm(new V3(0, -0.25f, side));
                V3 axis = back * cos(open) + @out * sin(open);
                V3 upv = norm(new V3(0.2f, 1, 0));
                for (int k = 0; k < 10; k++)
                {
                    float a = k / 9f * 2 - 1;
                    float phi = 0.8f * a + 0.22f * sin(beat - 1.3f * a);
                    float len = 0.2f * (1 - 0.3f * a * a);
                    V3 dir = axis * cos(phi) + upv * sin(phi);
                    V3 tip = hinge + dir * len;
                    float lat = lateral(qs);
                    V3 p0 = world(hinge.x, hinge.y, hinge.z + lat);
                    V3 p1 = world(tip.x, tip.y, tip.z + lat);
                    ray(buf, cam, p0, p1, lit);
                }
            }

            // tail fin: a rounded fan that trails the wave of the body
            const int nc = 21;
            for (int k = 0; k < nc; k++)
            {
                float a = (float)k / (nc - 1) * 2 - 1;
                float phi = 0.82f * a;
                float len = 0.23f * (1 - 0.12f * a * a);
                float y0 = halfHeight(1) * 0.9f * a;
                float dx = len * cos(phi), dy = len * sin(phi);
                V3 p0 = world(-0.48f, y0, lateral(0.98f));
                V3 pm = world(-0.48f - dx * 0.5f, y0 + dy * 0.5f, lateral(0.98f + dx * 0.5f + 0.03f));
                V3 p1 = world(-0.48f - dx, y0 + dy, lateral(0.98f + dx + 0.08f));
                ray(buf, cam, p0, pm, p1, lit);
            }
        }
    }
}
