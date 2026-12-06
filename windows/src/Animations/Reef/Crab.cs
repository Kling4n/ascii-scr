// Ported from Sources/AsciiReef/Crab.swift of https://github.com/a0s/ascii-reef (MIT).
using System.Collections.Generic;
using System.Text;
using static AsciiSS.Reef.M;

namespace AsciiSS.Reef
{
    /// <summary>Something that pushes the arms of the anemone aside as it moves.</summary>
    public interface IMover
    {
        V3 Pos { get; }
        V3 Vel { get; }
        V3? PushOut(V3 p, float margin);
    }

    /// <summary>Where the crab walks: the sand around the anemone, mostly behind it, and the crown its arms grow from.</summary>
    public sealed class CrabGround
    {
        public Seabed seabed;
        public float halfW;
        public V3 eye;
        public float zBack;
        public float zFront;
        public float home;
        public float homeZ;
        /// <summary>the feet of the sea fans</summary>
        public List<V3> posts = new List<V3>();
        /// <summary>set to keep the crab to a small patch around this place, for looking at it</summary>
        public V3? stage;

        public float spread(float x, float z) => seabed.spread(x, z);
        public float height(float x, float z) => seabed.height(x, z);

        /// <summary>How far to either side the whole crab is still in view at this depth.</summary>
        public float reach(float z) => max(halfW * (eye.z - z) / eye.z - 0.42f, 0.3f);
    }

    /// <summary>A Sally Lightfoot crab: a flat shell on eight stepping legs and two claws it feeds with.
    /// Local coordinates are (forward, up, side) in shell widths.</summary>
    public sealed class Crab : IMover
    {
        public const float W = 0.28f;
        public const ushort shellOid = 2;
        public const ushort eyeOid = 3;
        public const ushort limbOid = 10;
        public static readonly byte[] ramp = Encoding.ASCII.GetBytes(":=+x#%@");

        public static readonly V3 red = rgb(236, 62, 46);
        public static readonly V3 deep = rgb(150, 34, 48);
        public static readonly V3 orange = rgb(255, 136, 44);
        public static readonly V3 yellow = rgb(255, 218, 124);
        public static readonly V3 face = rgb(168, 204, 242);
        public static readonly V3 pale = rgb(255, 228, 216);
        public static readonly V3 eyeTint = rgb(255, 240, 190);
        public static readonly V3 pupil = rgb(74, 64, 124);

        const float stance = 0.33f;
        const float upperLeg = 0.50f;
        const float lowerLeg = 0.80f;
        const float upperArm = 0.30f;
        const float forearm = 0.32f;
        static readonly V3 shoulder = new V3(0.38f, -0.12f, 0.40f);
        static readonly V3 carry = new V3(0.60f, -0.10f, 0.46f);
        static readonly V3 carryAim = new V3(0.25f, -0.05f, -1);

        struct Leg
        {
            public float side;
            /// <summary>0 is the front leg of its side, 3 the rear one</summary>
            public int rank;
            /// <summary>each leg has its own way with a step, a little quicker or slower than the rest</summary>
            public float temper;
            public V3 hip;
            public V3 rest;
            public float stride;
            public float length;
            /// <summary>how far its knee leans forward, and how strongly it is bowed</summary>
            public float lean;
            public float bow;
            public V3 foot;
            public V3 from;
            public V3 nudge;
            public float swing;
            /// <summary>how high this step goes, and how long it takes next to the others</summary>
            public float lift;
            public float slow;
            /// <summary>how far the body gets ahead of this foot before it steps again, next to its usual stride</summary>
            public float patience;
        }

        struct Spring
        {
            public V3 x;
            public V3 v;

            public void pull(V3 to, float stiff, float damp, float dt)
            {
                v += ((to - x) * stiff - v * (2 * damp * sqrt(stiff))) * dt;
                x += v * dt;
            }
        }

        struct Bone
        {
            public V3 a, b;
            public float r;
            public Bone(V3 a, V3 b, float r) { this.a = a; this.b = b; this.r = r; }
        }

        enum Job { carry, reach, grip, lift, eat, wipe, clack }

        struct Claw
        {
            public float side;
            public Spring hand;
            public V3 aim;
            public float open;
            public Job job;
            public float left;
            public float total;
            public V3 spot;
            public V3 nook;
            /// <summary>how it holds the claw while it has nothing to do with it</summary>
            public V3 rest;
            public float slack;
            public int dabs;
            public float strokes;
            public float snap;
            /// <summary>how high and how far out it goes up when the crab is alarmed; not at all at 0</summary>
            public float up;
            public float wide;
            public float clackLeft;
        }

        struct Eye
        {
            public float side;
            public V3 look;
            public V3 want;
            /// <summary>how far the tip of its stalk leans, forward and to the side</summary>
            public Spring stalk;
            public float holdLeft;
            public bool tracking;
            public float blink;
            public float tuck;
        }

        /// <summary>What it has just done that moves the sand or can be heard: a claw digging in or coming out
        /// of it, a foot coming down, a claw snapping shut.</summary>
        public struct Stir
        {
            public enum Kind { dig, pull, step, snap }
            public Kind kind;
            public V3 at;
            public float force;
            public Stir(Kind kind, V3 at, float force) { this.kind = kind; this.at = at; this.force = force; }
        }

        readonly List<Stir> stirs = new List<Stir>();
        readonly List<Stir> taken = new List<Stir>();

        public List<Stir> takeStirs()
        {
            taken.Clear();
            taken.AddRange(stirs);
            stirs.Clear();
            return taken;
        }

        /// <summary>Legs drawn with an outline and a filling, like the claws, not as strokes.</summary>
        public bool outlinedLegs = true;
        /// <summary>Restless in fits: for a few seconds it shifts its weight and lifts a foot or two, then it is still again.</summary>
        public bool lively = true;
        float fit = 0;
        float fitLeft = 3;
        bool inFit = false;

        public V3 pos;
        public V3 vel = V3.zero;
        public V3 F = new V3(0, 0, 1), U = new V3(0, 1, 0), S = new V3(-1, 0, 0);
        public float yaw = PI / 2;
        float yawRate = 0;
        float speed = 0;
        V3 slope = new V3(0, 1, 0);
        readonly Leg[] legs = new Leg[8];
        readonly Claw[] claws = new Claw[2];
        readonly List<Bone> bones = new List<Bone>();
        readonly Eye[] eyes = new Eye[2];
        float nextBlink = 6;
        /// <summary>the shell rocking on its legs: nose down, up and down, the side it leans to</summary>
        Spring tilt;
        float bodyY = 0;
        float perk = 0;
        float perkNow = 0;
        float gape = 0;
        float chewPhase = 0;
        float munchLeft = 0;
        float mouthLeft = 5;

        V3 target;
        bool walking = false;
        bool foraging = true;
        bool inAnemone = false;
        float busyLeft = 6;
        float legTime = 0;
        float pace = 0.3f;
        float burstPace = 0.3f;
        float punt = 0;
        float puntRate = 2;
        float burstLeft = 1.5f;
        float pauseLeft = 0;
        float detour = 0;
        float dart = 0;
        float dartLeft = 0;
        float dartSpeed = 0.45f;
        float tiltUp = 0.3f;
        float threatRoll = 0;
        float swingTime = 0.4f;
        float fidgetLeft = 5;
        bool settled = false;
        float flat = 0;
        float tapLeft = 1;
        int tapsOwed = 0;
        bool stretch = false;
        int lastFidget = 5;
        float showLeft = 14;
        bool shuffling = false;
        float restYaw = PI / 2;
        public float rear = 0;
        float alarmLeft = 0;
        float calmFor = 0;
        bool chewing = false;
        float clock = 0;

        public V3 Pos => pos;
        public V3 Vel => vel;

        public Crab(V3 start, CrabGround g)
        {
            pos = new V3(start.x, g.height(start.x, start.z) + stance * W, start.z);
            bodyY = pos.y;
            target = pos;
            float[] fan = { 0.75f, 0.25f, -0.3f, -0.8f };
            float[] reach = { 0.56f, 0.80f, 0.86f, 0.62f };
            float[] length = { 0.74f, 1, 0.94f, 0.8f };
            float[] lean = { 0.3f, 0.1f, -0.12f, -0.32f };
            float[] bow = { 0.8f, 1.15f, 1, 1.25f };
            float[] hipF = { 0.30f, 0.10f, -0.10f, -0.30f };
            int n = 0, si = 0;
            foreach (float side in Sides)
            {
                for (int i = 0; i < 4; i++)
                {
                    legs[n++] = new Leg
                    {
                        side = side, rank = i, temper = 0.86f + 0.28f * hash01(i * 7 + 3, side > 0 ? 11 : 5),
                        hip = new V3(hipF[i], -0.04f, side * 0.44f),
                        rest = new V3(hipF[i] + reach[i] * sin(fan[i]), 0, side * (0.44f + reach[i] * cos(fan[i]))),
                        stride = 0.09f * (0.9f + 0.07f * i), length = length[i],
                        lean = lean[i], bow = bow[i] * (side > 0 ? 1 : 0.9f),
                        swing = 1, lift = 0.045f, slow = 1, patience = 1,
                    };
                }
                claws[si] = new Claw
                {
                    side = side, hand = new Spring { x = carry * new V3(1, 1, side) },
                    aim = carryAim * new V3(1, 1, side), left = side > 0 ? 0.4f : 1.5f,
                    open = 0.45f, job = Job.carry, total = 1, slack = 0.6f, strokes = 2, snap = 60,
                    up = 0.5f, wide = 0.8f, clackLeft = 0.6f,
                };
                V3 ahead = norm(new V3(1, 0.1f, 0.4f * side));
                eyes[si] = new Eye { side = side, look = ahead, want = ahead, holdLeft = side > 0 ? 1.2f : 2.1f };
                si++;
            }
            for (int i = 0; i < legs.Length; i++) legs[i].foot = home(legs[i], g);
        }

        V3 world(V3 l) => pos + (F * l.x + U * l.y + S * l.z) * W;

        V3 home(in Leg l, CrabGround g)
        {
            V3 f = new V3(cos(yaw), 0, sin(yaw)), s = new V3(-sin(yaw), 0, cos(yaw));
            // settled down, the feet stand further out from the hips
            V3 rest = l.hip + (l.rest - l.hip) * (1 + 0.3f * flat);
            V3 p = pos + (f * rest.x + s * rest.z) * W + vel * (swingTime * l.slow) + l.nudge;
            p.y = g.height(p.x, p.z);
            return p;
        }

        // MARK: what it is up to

        void pickErrand(RNG rng, CrabGround g)
        {
            walking = true;
            legTime = 0;
            detour = 0;
            pace = rng.range(0.24f, 0.38f);
            burstPace = pace;
            burstLeft = rng.range(0.8f, 2.4f);
            perk = 0;
            if (g.stage is V3 stage)
            {
                inAnemone = false;
                target = stage + new V3(rng.range(-0.15f, 0.15f), 0, rng.range(-0.12f, 0.12f));
                return;
            }
            float r = rng.uni();
            inAnemone = r < 0.1f;
            if (inAnemone)
            {
                // up onto the crown from behind, in among the arms
                float a = rng.range(PI + 0.2f, TAU - 0.2f), e = rng.range(0.5f, 0.9f);
                target = new V3(g.home * e * cos(a), 0, g.homeZ * e * sin(a));
                return;
            }
            for (int n = 0; n < 8; n++)
            {
                if (r < 0.25f)
                {
                    // out in front, right up to the glass if it likes
                    float z = rng.range(min(0.95f, g.zFront - 0.1f), g.zFront);
                    target = new V3(rng.range(-1, 1) * g.reach(z), 0, z);
                }
                else if (r < 0.47f)
                {
                    // beside the anemone, by the sea fans
                    float z = rng.range(-0.8f, 0.5f);
                    float side = rng.uni() < 0.5f ? -1 : 1;
                    target = new V3(side * rng.range(min(g.home * 1.4f, g.reach(z)), g.reach(z)), 0, z);
                }
                else
                {
                    // behind it: more often out on a flank, where it shows, than straight behind
                    float z = rng.range(g.zBack, -g.homeZ * 1.4f);
                    float far = g.reach(z);
                    float x = rng.uni() < 0.8f ? rng.range(min(g.home + 0.25f, far), far) : rng.range(0, g.home);
                    target = new V3(rng.uni() < 0.5f ? -x : x, 0, z);
                }
                V3 d = target - pos;
                if (d.x * d.x + d.z * d.z > 0.5f) break;
            }
        }

        void arrive(RNG rng, CrabGround g)
        {
            walking = false;
            perk = 0;
            // a foot or two is set down again once it has stopped
            tapsOwed = 1 + rng.@int(3);
            tapLeft = rng.range(0.2f, 0.6f);
            if (shuffling)
            {
                shuffling = false;
                return;
            }
            foraging = rng.uni() < 0.7f;
            settled = rng.uni() < 0.3f;
            busyLeft = inAnemone ? rng.range(15, 30) : rng.range(40, 90);
            if (g.stage != null) busyLeft = rng.range(8, 14);
            fidgetLeft = rng.range(4, 10);
            restYaw = rng.range(-PI, PI);
        }

        /// <summary>Staying where it is: it feeds, sits a while, turns, takes a few steps to fresh sand,
        /// wipes an eye, tries a claw, stands up tall to look about, or stretches a leg.</summary>
        void fidget(RNG rng, CrabGround g)
        {
            fidgetLeft = rng.range(4, 10);
            perk = 0;
            float r = rng.uni();
            // never the same little thing twice running
            int kind = r < 0.15f ? 0 : (r < 0.28f ? 1 : (r < 0.36f ? 2 : (r < 0.46f ? 3 : (r < 0.54f ? 4 : 5))));
            if (kind < 5 && kind == lastFidget) r = rng.range(0.54f, 1);
            lastFidget = kind;
            if (r < 0.15f && !inAnemone)
            {
                V3 side = new V3(-sin(yaw), 0, cos(yaw)) * (rng.uni() < 0.5f ? -1 : 1);
                V3 p = pos + side * rng.range(0.15f, 0.35f);
                if (!(abs(p.x) < g.reach(p.z) && p.z > g.zBack && p.z < g.zFront && g.spread(p.x, p.z) > 1.4f)) return;
                target = new V3(p.x, 0, p.z);
                walking = true;
                shuffling = true;
                legTime = 0;
                pace = rng.range(0.15f, 0.25f);
                burstLeft = 3;
                pauseLeft = 0;
            }
            else if (r < 0.28f)
            {
                give(rng.@int(2), Job.wipe, rng.range(1.3f, 2.3f), rng);
            }
            else if (r < 0.36f)
            {
                give(rng.@int(2), Job.clack, rng.range(0.9f, 1.6f), rng);
            }
            else if (r < 0.46f)
            {
                perk = rng.range(0.15f, 0.28f);
                settled = false;
            }
            else if (r < 0.54f)
            {
                stretch = true;
                tapsOwed += 1;
            }
            else
            {
                foraging = r < 0.87f;
                // now and then it settles low and wide for a while, then gets up again
                settled = rng.uni() < 0.4f;
                if (rng.uni() < 0.3f) restYaw = wrapAngle(yaw + rng.range(-1.2f, 1.2f));
            }
        }

        void give(int k, Job job, float time, RNG rng)
        {
            claws[k].job = job;
            claws[k].left = time;
            claws[k].total = time;
            claws[k].strokes = 2 + rng.@int(3);
        }

        /// <summary>No two frights look the same: how far it rears, which claws go up and how high, whether it bolts.</summary>
        void startle(RNG rng)
        {
            tiltUp = rng.range(0.2f, 0.36f);
            threatRoll = dart * rng.range(0, 0.12f);
            int low = rng.uni() < 0.25f ? rng.@int(2) : -1;
            for (int i = 0; i < claws.Length; i++)
            {
                claws[i].up = i == low ? 0 : rng.range(0.38f, 0.62f);
                claws[i].wide = rng.range(0.62f, 0.9f);
                claws[i].clackLeft = rng.range(0.3f, 1.2f);
            }
            dartLeft = rng.uni() < 0.3f ? 0 : rng.range(0.4f, 0.9f);
            dartSpeed = rng.range(0.3f, 0.55f);
        }

        /// <summary>A fish close by: claws up, a dart sideways away from it, then stock still.</summary>
        void watch(Fish fish, RNG rng, float dt, bool staged)
        {
            calmFor -= dt;
            bool near = false;
            V3 from = V3.zero;
            if (fish != null)
            {
                V3 half = fish.F * (0.45f * Fish.L);
                V3 p0 = fish.pos, p1 = fish.pos + half, p2 = fish.pos - half;
                if (length(p0 - pos) < 0.75f) { near = true; from = p0; }
                if (length(p1 - pos) < 0.75f) { near = true; from = p1; }
                if (length(p2 - pos) < 0.75f) { near = true; from = p2; }
            }
            if (alarmLeft > 0)
            {
                alarmLeft -= dt;
                if (!near && !staged) alarmLeft = min(alarmLeft, 0.8f);
            }
            else if (near && calmFor <= 0)
            {
                alarmLeft = rng.range(2.5f, 4);
                calmFor = alarmLeft + rng.range(12, 20);
                dart = dot(S, pos - from) >= 0 ? 1 : -1;
                startle(rng);
            }
            rear += ((alarmLeft > 0 ? 1 : 0) - rear) * min(1, dt * 4);
        }

        /// <summary>The way to go that keeps clear of the anemone: along its edge until the way is open.</summary>
        V3 around(V3 dir, CrabGround g)
        {
            V3 ahead = pos + dir * 0.4f;
            float here = g.spread(pos.x, pos.z);
            if (!(!inAnemone && (here < 1.5f || g.spread(ahead.x, ahead.z) < 1.5f)))
            {
                detour = 0;
                return dir;
            }
            V3 @out = norm(new V3(pos.x / (g.home * g.home), 0, pos.z / (g.homeZ * g.homeZ)), new V3(0, 0, -1));
            V3 tangent = new V3(-@out.z, 0, @out.x);
            if (detour == 0) detour = dot(tangent, dir) >= 0 ? 1 : -1;
            // the way is open again once it no longer leads inwards
            if (dot(dir, @out) > 0.15f && here > 1.35f) return dir;
            return norm(tangent * detour + @out * (1.45f - here) * 2);
        }

        public void update(float dt, float t, RNG rng, CrabGround g, Fish fish)
        {
            clock = t;
            V3 before = vel;
            watch(fish, rng, dt, g.stage != null);
            if (g.stage != null)
            {
                // nobody to be startled by here, so it shows its claws now and then anyway
                showLeft -= dt;
                if (showLeft <= 0)
                {
                    showLeft = rng.range(16, 24);
                    alarmLeft = 3;
                    dart = rng.uni() < 0.5f ? 1 : -1;
                    startle(rng);
                }
            }

            V3 to = new V3(target.x - pos.x, 0, target.z - pos.z);
            float dist = length(to);
            if (walking)
            {
                legTime += dt;
                if (dist < 0.06f || legTime > 90) arrive(rng, g);
            }
            else if (rear < 0.3f)
            {
                busyLeft -= dt;
                fidgetLeft -= dt;
                if (busyLeft <= 0)
                {
                    pickErrand(rng, g);
                }
                else if (fidgetLeft <= 0)
                {
                    fidget(rng, g);
                }
                to = new V3(target.x - pos.x, 0, target.z - pos.z);
                dist = length(to);
            }

            V3 dir = dist > 1e-4f ? to / dist : new V3(1, 0, 0);
            float wantYaw = restYaw;
            float wantSpeed = 0;
            if (walking && rear < 0.3f)
            {
                dir = around(dir, g);
                foreach (V3 post in g.posts)
                {
                    V3 off = new V3(pos.x - post.x, 0, pos.z - post.z);
                    float gap = length(off);
                    if (gap < 0.5f && gap > 1e-4f) dir = norm(dir + off * ((0.5f - gap) * 6 / gap), dir);
                }
                // side on to the way it is going, whichever way round is the smaller turn
                float a = atan2(dir.z, dir.x);
                float turnA = abs(wrapAngle(a + PI / 2 - yaw)), turnB = abs(wrapAngle(a - PI / 2 - yaw));
                wantYaw = turnA < turnB ? a + PI / 2 : a - PI / 2;
                // a run, then stock still for a moment, then another run: a hop or a long one, slow or fast
                if (pauseLeft > 0)
                {
                    pauseLeft -= dt;
                    if (pauseLeft <= 0) perk = 0;
                }
                else
                {
                    burstLeft -= dt;
                    if (burstLeft <= 0)
                    {
                        pauseLeft = rng.uni() < 0.25f ? rng.range(0.15f, 0.4f) : rng.range(0.5f, 2.6f);
                        burstLeft = rng.uni() < 0.3f ? rng.range(0.25f, 0.6f) : rng.range(0.8f, 2.4f);
                        burstPace = pace * rng.range(0.55f, 1.2f);
                        // it may stop up on its toes to look about, or ducked
                        float r = rng.uni();
                        perk = pauseLeft < 0.5f ? 0 : (r < 0.3f ? rng.range(0.1f, 0.25f) : (r < 0.45f ? -0.15f : 0));
                    }
                    wantSpeed = clampf(dist * 1.5f, 0.05f, burstPace);
                    if (wantSpeed > 0.2f)
                    {
                        // at a run under water it punts: a shove off the sand, then a glide
                        punt += dt * puntRate;
                        if (punt >= 1)
                        {
                            punt -= 1;
                            puntRate = 1 / rng.range(0.4f, 0.8f);
                            tilt.v.y += 0.3f;
                        }
                        wantSpeed *= 1 + 0.4f * cos(punt * TAU);
                    }
                }
            }
            float turning = walking ? 1.5f : 0.7f;
            float wantRate = clampf(wrapAngle(wantYaw - yaw) * 2.5f, -turning, turning);
            yawRate += (wantRate - yawRate) * min(1, dt * 5);
            yaw = wrapAngle(yaw + yawRate * dt);

            V3 flatS = new V3(-sin(yaw), 0, cos(yaw));
            // it only runs sideways: until it has turned, it stays put
            wantSpeed *= smooth(0.75f, 0.97f, abs(dot(flatS, dir)));
            speed += (wantSpeed - speed) * min(1, dt * 6);
            vel = dir * speed;
            if (dartLeft > 0)
            {
                dartLeft -= dt;
                V3 p = pos + flatS * (dart * 0.1f);
                if (abs(p.x) < g.reach(p.z) + 0.2f && p.z < g.zFront && p.z > g.zBack)
                {
                    vel = flatS * (dart * dartSpeed * smooth(0, 0.15f, dartLeft));
                }
            }
            pos += vel * dt;

            fitLeft -= dt;
            if (fitLeft <= 0)
            {
                inFit = !inFit;
                fitLeft = inFit ? rng.range(3, 8) : rng.range(9, 28);
            }
            fit += ((lively && inFit ? 1 : 0) - fit) * min(1, dt * 1.5f);
            if (fit > 0.01f && speed < 0.02f && rear < 0.3f)
            {
                pos += flatS * (0.04f * fit * (vnoise(t * 0.6f, 1.3f) - 0.5f) * dt);
                yaw += 0.1f * fit * (vnoise(t * 0.45f, 7.9f) - 0.5f) * dt;
            }
            stepLegs(dt, rng, g);

            // it sinks down slowly and is up at once
            bool low = !walking && rear < 0.3f && perk <= 0 && (settled || !foraging);
            flat += ((low ? 1 : 0) - flat) * min(1, dt * (low ? 1.2f : 4));
            perkNow += (perk - perkNow) * min(1, dt * 3);
            float floorY = 0;
            foreach (var l in legs) floorY += g.height(l.foot.x, l.foot.z);
            float wantY = floorY / legs.Length
                + stance * W * (1 + 0.22f * rear + perkNow) * (1 - 0.3f * flat);
            bodyY += (wantY - bodyY) * min(1, dt * 6);

            // the shell goes with what the claws are doing, and is thrown back when the legs start or stop
            V3 lean = new V3(0, 0, threatRoll * rear);
            foreach (var c in claws)
            {
                if (c.job == Job.reach || c.job == Job.grip) lean += new V3(0.11f, -0.05f, 0.12f * c.side);
                if (c.job == Job.wipe) lean += new V3(-0.04f, 0, -0.06f * c.side);
            }
            if (fit > 0.01f)
            {
                lean += new V3(0.13f * (vnoise(t * 0.5f, 2.7f) - 0.5f), 0.04f * (vnoise(t * 0.7f, 4.4f) - 0.5f),
                               0.13f * (vnoise(t * 0.45f, 6.1f) - 0.5f)) * fit;
            }
            V3 push = (vel - before) / W;
            tilt.v += new V3(dot(push, F), 0, -dot(push, S)) * 0.5f;
            tilt.pull(lean, 40, 0.45f, dt);
            tilt.x = clamp(tilt.x, -0.3f, 0.3f);
            pos.y = bodyY + tilt.x.y * W;

            const float e = 0.12f;
            V3 n = norm(new V3(g.height(pos.x - e, pos.z) - g.height(pos.x + e, pos.z), 2 * e,
                               g.height(pos.x, pos.z - e) - g.height(pos.x, pos.z + e)));
            slope += (n - slope) * min(1, dt * 3);
            V3 up = norm(slope);
            V3 yawDir = new V3(cos(yaw), 0, sin(yaw));
            V3 fwd = norm(yawDir - up * dot(yawDir, up), new V3(0, 0, 1));
            // rearing up lifts the front
            float tip = tiltUp * rear - tilt.x.x;
            F = fwd * cos(tip) + up * sin(tip);
            V3 level = up * cos(tip) - fwd * sin(tip);
            U = level * cos(tilt.x.z) + cross(F, level) * sin(tilt.x.z);
            S = cross(F, U);

            moveClaws(dt, rng, g);
            moveEyes(dt, rng, fish, new V3(dot(push, F), 0, dot(push, S)));
            layBones();

            // the plates over its mouth work while it eats and for a moment after, and now and then for nothing
            mouthLeft -= dt;
            if (mouthLeft <= 0)
            {
                mouthLeft = rng.range(4, 14);
                munchLeft = max(munchLeft, rng.range(0.3f, 0.9f));
            }
            munchLeft -= dt;
            float agape = 0;
            if (chewing || munchLeft > 0)
            {
                chewPhase += dt * (8 + 7 * vnoise(t * 0.8f, 9.1f));
                agape = (chewing ? 1 : 0.55f) * (0.5f + 0.5f * sin(chewPhase));
            }
            gape += (agape - gape) * min(1, dt * 20);
        }

        /// <summary>Each eye looks about on its own; its stalk leans the way it looks and whips when the crab starts or stops.</summary>
        void moveEyes(float dt, RNG rng, Fish fish, V3 push)
        {
            V3? prey = null;
            if (fish != null && length(fish.pos - pos) < 1.5f)
            {
                V3 d = fish.pos - pos;
                prey = norm(new V3(dot(d, F), dot(d, U), dot(d, S)));
            }
            nextBlink -= dt;
            if (nextBlink <= 0)
            {
                nextBlink = rng.range(4, 11);
                eyes[rng.@int(2)].blink = 1;
            }
            float going = dot(vel, S);
            for (int i = 0; i < eyes.Length; i++)
            {
                Eye e = eyes[i];
                Job job = claws[i].job;
                e.blink = max(0, e.blink - dt * 1.6f);
                e.tuck += ((job == Job.wipe ? 0.45f : 0) - e.tuck) * min(1, dt * 6);
                e.holdLeft -= dt;
                if (alarmLeft > 0 && prey != null) e.tracking = true;
                if (e.holdLeft <= 0)
                {
                    e.holdLeft = rng.uni() < 0.3f ? rng.range(0.25f, 0.7f) : rng.range(0.8f, 3.5f);
                    e.tracking = prey != null && rng.uni() < 0.65f;
                    if (abs(going) > 0.05f && rng.uni() < 0.7f)
                    {
                        e.want = norm(new V3(rng.range(0, 0.6f), rng.range(-0.1f, 0.3f), going > 0 ? 1 : -1));
                    }
                    else if ((job == Job.reach || job == Job.grip) && rng.uni() < 0.6f)
                    {
                        e.want = norm(new V3(0.7f, -0.6f, 0.35f * e.side));
                    }
                    else
                    {
                        // mostly out to its own side, sometimes across
                        float a = rng.range(-0.5f, 2.0f) * e.side;
                        e.want = norm(new V3(cos(a), rng.range(-0.25f, 0.7f), sin(a)));
                    }
                }
                if (e.tracking && prey is V3 p) e.want = p;
                e.look = norm(e.look + (e.want - e.look) * min(1, dt * 10), e.want);
                V3 lean = new V3(0.07f * e.look.x, 0, 0.11f * e.look.z);
                if (job == Job.wipe) lean += new V3(-0.05f, 0, -0.05f * e.side);
                e.stalk.v -= push * 0.5f;
                e.stalk.pull(lean, 70, 0.3f, dt);
                e.stalk.x = clamp(e.stalk.x, -0.17f, 0.17f);
                eyes[i] = e;
            }
        }

        /// <summary>Two sets of four take turns: a foot stays where it was put until the body has left it behind.</summary>
        void stepLegs(float dt, RNG rng, CrabGround g)
        {
            float pace = length(vel);
            tapLeft -= dt;
            bool anySwinging = false;
            foreach (var l in legs) if (l.swing < 1) { anySwinging = true; break; }
            if ((fit > 0.5f || tapsOwed > 0) && pace < 0.02f && tapLeft <= 0 && !anySwinging)
            {
                tapLeft = tapsOwed > 0 ? rng.range(0.2f, 0.7f) : rng.range(0.3f, 1.2f);
                tapsOwed = max(tapsOwed - 1, 0);
                int k = rng.@int(legs.Length);
                Leg l = legs[k];
                if (stretch)
                {
                    // one leg out to the side, held up, and slowly down again
                    stretch = false;
                    l.nudge = norm(new V3(l.foot.x - pos.x, 0, l.foot.z - pos.z)) * 0.04f;
                    l.lift = 0.11f;
                    l.slow = 2.4f;
                }
                else
                {
                    l.nudge = new V3(rng.range(-0.035f, 0.035f), 0, rng.range(-0.035f, 0.035f));
                    l.lift = rng.range(0.04f, 0.08f);
                    l.slow = rng.range(1, 1.5f);
                }
                l.from = l.foot;
                l.swing = 0;
                legs[k] = l;
            }
            float longer = 1 + 1.2f * min(pace / 0.4f, 1);
            swingTime = clampf(0.07f * longer / max(pace, 0.02f), 0.12f, 0.4f);
            // the legs on the side it is going to reach out and pull, those behind push it along
            float going = clampf(dot(vel, S) / 0.1f, -1, 1);
            int down = 0;
            int standing0 = 0, standing1 = 0;
            for (int i = 0; i < legs.Length; i++)
            {
                if (legs[i].swing >= 1)
                {
                    down++;
                    if (i < 4) standing0++; else standing1++;
                }
            }
            int[] standing = { standing0, standing1 };
            int fewest = pace > 0.2f ? 3 : (pace > 0.08f ? 4 : 5);
            for (int i = 0; i < legs.Length; i++)
            {
                Leg l = legs[i];
                float lead = going * l.side;
                // a foot goes no further from its hip than the leg is long
                V3 hip = world(l.hip);
                float most = (upperLeg + lowerLeg) * l.length * W;
                V3 h = home(l, g);
                V3 @out = new V3(h.x - hip.x, 0, h.z - hip.z);
                float far = length(@out);
                float room = sqrt(max(0.81f * most * most - (hip.y - h.y) * (hip.y - h.y), 0.0004f));
                if (far > room)
                {
                    h = new V3(hip.x + @out.x * room / far, 0, hip.z + @out.z * room / far);
                    h.y = g.height(h.x, h.z);
                }
                if (l.swing >= 1)
                {
                    float dx = h.x - l.foot.x, dz = h.z - l.foot.z;
                    float off = sqrt(dx * dx + dz * dz);
                    float stride = l.stride * longer * l.patience * (1 - 0.15f * lead);
                    // not while the leg next to it or its opposite number is in the air, or too few would be left standing
                    int block = i < 4 ? 0 : 4;
                    bool free = down > fewest && standing[i / 4] > (pace > 0.2f ? 1 : 2) && legs[(i + 4) % 8].swing >= 0.7f;
                    if (l.rank > 0 && legs[block + l.rank - 1].swing < 0.7f) free = false;
                    if (l.rank < 3 && legs[block + l.rank + 1].swing < 0.7f) free = false;
                    // a leg at full stretch has to step whatever the others are doing, as long as something holds that side up
                    bool taut = length(l.foot - hip) > 0.94f * most && off > 0.02f;
                    bool must = (taut || off > 2.2f * l.stride * longer) && down > 3 && standing[i / 4] > 1;
                    if ((off > stride && free) || must)
                    {
                        l.from = l.foot;
                        l.swing = 0;
                        down -= 1;
                        standing[i / 4] -= 1;
                        // no two steps alike: a leading leg is lifted high and reaches, a trailing one barely clears the sand
                        l.lift = rng.range(0.03f, 0.062f) * (1 + 0.45f * lead);
                        l.slow = rng.range(0.85f, 1.2f) * (1 + 0.25f * lead) * l.temper;
                        if (l.rank == 3 && lead < 0) l.lift *= 0.6f;
                        if (pace > 0.2f && rng.uni() < 0.22f)
                        {
                            // carried through the water for a beat while the others do the work
                            l.slow *= 1.6f;
                            l.lift *= 1.5f;
                        }
                        float loose = pace < 0.08f ? 0.03f : 0.012f;
                        l.nudge = new V3(rng.range(-loose, loose), 0, rng.range(-loose, loose))
                            + S * (l.side * 0.02f * max(lead, 0));
                        l.nudge.y = 0;
                    }
                }
                if (l.swing < 1)
                {
                    l.swing = min(1, l.swing + dt / (swingTime * l.slow));
                    l.foot = lerp(l.from, h, smooth(0, 1, l.swing)) + new V3(0, l.lift * sin(PI * l.swing), 0);
                    if (l.swing >= 1)
                    {
                        down += 1;
                        standing[i / 4] += 1;
                        // now and then a foot is not happy where it landed and is put down again at once
                        l.patience = pace > 0.05f && rng.uni() < 0.1f ? 0.3f : rng.range(0.8f, 1.3f);
                        // each foot that lands jolts the shell a little
                        float hard = min(1, 0.3f + pace / 0.15f);
                        tilt.v += new V3(rng.range(-0.3f, 0.3f), -0.08f, rng.range(-0.3f, 0.3f)) * hard;
                        stirs.Add(new Stir(Stir.Kind.step, l.foot, min(pace / 0.45f, 1)));
                    }
                }
                legs[i] = l;
            }
        }

        static bool feeds(Job j) => j == Job.reach || j == Job.grip || j == Job.lift || j == Job.eat;

        void moveClaws(float dt, RNG rng, CrabGround g)
        {
            // it picks at the sand whenever it stands still for long enough
            bool feeding = rear < 0.3f && perk <= 0.05f && (walking ? pauseLeft > 0.9f : foraging);
            chewing = false;
            for (int i = 0; i < claws.Length; i++)
            {
                Claw c = claws[i];
                Job other = claws[1 - i].job;
                V3 hand = carry + c.rest;
                V3 aim = carryAim;
                float open = c.slack;
                float stiff = 35;
                c.left -= dt;

                float sand()
                {
                    V3 at = world(new V3(c.spot.x, 0, c.spot.z * c.side));
                    return max((g.height(at.x, at.z) - pos.y) / W + 0.27f, -0.2f);
                }
                V3 tip()
                {
                    V3 dir = norm(F * c.aim.x + U * c.aim.y + S * c.aim.z, F);
                    V3 p = world(c.hand.x) + dir * (0.36f * W);
                    p.y = g.height(p.x, p.z);
                    return p;
                }
                // back to carrying it, a little differently every time, for a moment or for a good while
                void drop()
                {
                    c.job = Job.carry;
                    c.rest = new V3(rng.range(-0.05f, 0.05f), rng.range(-0.04f, 0.05f), rng.range(-0.06f, 0.06f));
                    c.slack = rng.range(0.3f, 0.75f);
                    float r = rng.uni();
                    c.left = r < 0.55f ? rng.range(0.05f, 0.7f) : (r < 0.88f ? rng.range(0.7f, 2.5f) : rng.range(2.5f, 6));
                }
                if (c.job != Job.carry && (rear > 0.3f || (walking && !feeding))) drop();
                if (!feeding && feeds(c.job)) drop();

                if (rear > 0.3f)
                {
                    // claws up and snapping, each in its own time
                    c.clackLeft -= dt;
                    if (c.clackLeft <= -0.11f && c.clackLeft + dt > -0.11f)
                    {
                        stirs.Add(new Stir(Stir.Kind.snap, world(c.hand.x), 1));
                    }
                    if (c.clackLeft <= -0.22f) c.clackLeft = rng.range(0.3f, 1.4f);
                    float shut = c.clackLeft < 0 ? sin(PI * -c.clackLeft / 0.22f) : 0;
                    if (c.up > 0)
                    {
                        float wave = vnoise(clock * 1.6f, 3 + c.side) - 0.5f;
                        hand = new V3(0.30f + 0.1f * wave, c.up + 0.08f * wave, c.wide);
                        aim = new V3(0.15f, 1, 0.25f);
                        open = 1 - 0.8f * shut;
                    }
                    else
                    {
                        hand = new V3(0.68f, 0, 0.34f);
                        aim = new V3(1, 0.25f, -0.25f);
                        open = 0.85f - 0.6f * shut;
                    }
                    stiff = 90;
                }
                else
                {
                    switch (c.job)
                    {
                        case Job.carry:
                            if (feeding && c.left <= 0 && other != Job.lift && other != Job.eat)
                            {
                                c.job = Job.reach;
                                c.left = rng.range(0.3f, 0.6f);
                                c.total = c.left;
                                c.spot = new V3(rng.range(0.66f, 0.95f), 0, rng.range(0.3f, 0.68f));
                                c.snap = rng.range(45, 110);
                                float r = rng.uni();
                                c.dabs = r < 0.6f ? 0 : (r < 0.9f ? 1 : 2);
                            }
                            break;
                        case Job.reach:
                            // down onto the sand from above
                            hand = new V3(c.spot.x, sand() + 0.12f * smooth(0.3f, 1, c.left / c.total), c.spot.z);
                            aim = new V3(0.45f, -0.8f, -0.35f);
                            open = 0.9f;
                            stiff = c.snap;
                            if (c.left <= 0)
                            {
                                c.job = Job.grip;
                                c.left = rng.range(0.12f, 0.4f);
                                stirs.Add(new Stir(Stir.Kind.dig, tip(), 1));
                            }
                            break;
                        case Job.grip:
                            hand = new V3(c.spot.x - 0.04f, sand(), c.spot.z);
                            aim = new V3(0.45f, -0.8f, -0.35f);
                            open = 0.1f;
                            stiff = c.snap;
                            if (c.left <= 0)
                            {
                                if (c.dabs > 0)
                                {
                                    // not that: another go next to it
                                    c.dabs -= 1;
                                    c.spot += new V3(rng.range(-0.08f, 0.08f), 0, rng.range(-0.08f, 0.08f));
                                    c.job = Job.reach;
                                    c.left = rng.range(0.18f, 0.35f);
                                    c.total = c.left;
                                }
                                else if (rng.uni() < 0.2f)
                                {
                                    drop();
                                }
                                else
                                {
                                    stirs.Add(new Stir(Stir.Kind.pull, tip(), 0.6f));
                                    c.job = Job.lift;
                                    c.left = rng.range(0.22f, 0.42f);
                                    c.nook = new V3(rng.range(-0.03f, 0.03f), rng.range(-0.03f, 0.02f), rng.range(-0.03f, 0.03f));
                                }
                            }
                            break;
                        case Job.lift:
                        case Job.eat:
                            hand = new V3(0.62f, -0.10f, 0.42f) + c.nook;
                            aim = new V3(0.1f, 0.05f, -1);
                            open = 0.12f;
                            stiff = 60;
                            if (c.job == Job.eat) chewing = true;
                            if (c.left <= 0)
                            {
                                if (c.job == Job.lift)
                                {
                                    c.job = Job.eat;
                                    c.left = rng.range(0.35f, 1.1f);
                                }
                                else
                                {
                                    munchLeft = rng.range(0.4f, 1.6f);
                                    drop();
                                }
                            }
                            break;
                        case Job.wipe:
                        {
                            // up to the eye on its side and over it a few times
                            float phase = 1 - c.left / c.total;
                            float rub = sin(phase * TAU * c.strokes) * smooth(0, 0.2f, phase) * smooth(1, 0.8f, phase);
                            hand = new V3(0.57f, 0.30f + 0.06f * rub, 0.56f);
                            aim = new V3(-0.35f, 0.5f, -0.75f);
                            open = 0.25f;
                            stiff = 55;
                            if (c.left <= 0) drop();
                            break;
                        }
                        case Job.clack:
                        {
                            // held out in front and tried a few times
                            float phase = 1 - c.left / c.total;
                            float shuts = floor(phase * c.strokes);
                            if (shuts > 0 && shuts > floor((phase - dt / c.total) * c.strokes))
                            {
                                stirs.Add(new Stir(Stir.Kind.snap, world(c.hand.x), 0.7f));
                            }
                            hand = new V3(0.74f, 0.04f, 0.5f);
                            aim = new V3(1, 0.2f, -0.2f);
                            open = 0.15f + 0.85f * abs(sin(phase * PI * c.strokes));
                            stiff = 55;
                            if (c.left <= 0) drop();
                            break;
                        }
                    }
                }
                hand.z *= c.side;
                aim.z *= c.side;
                c.hand.pull(hand, stiff, 0.55f, dt);
                c.aim += (aim - c.aim) * min(1, dt * 7);
                c.open += (open - c.open) * min(1, dt * 12);
                claws[i] = c;
            }
        }

        (V3 hip, V3 knee, V3 shin, V3 foot) joints(in Leg l)
        {
            V3 hip = world(l.hip);
            float upper = upperLeg * l.length * W, lower = lowerLeg * l.length * W;
            // over an edge the foot hangs where the leg ends
            V3 span = l.foot - hip;
            V3 foot = hip + span * min(1, (upper + lower) * 0.98f / max(length(span), 1e-4f));
            V3 knee = joint(hip, foot, upper, lower, U + S * (0.25f * l.side) + F * l.lean);
            return (hip, knee, lerp(knee, foot, 0.55f) + S * (0.03f * W * l.side), foot);
        }

        (V3 shoulder, V3 elbow, V3 wrist, V3 hand, V3 dir) joints(in Claw c)
        {
            V3 sh = world(shoulder * new V3(1, 1, c.side));
            V3 hand = world(c.hand.x);
            V3 dir = norm(F * c.aim.x + U * c.aim.y + S * c.aim.z, F);
            V3 wrist = hand - dir * (0.17f * W);
            V3 elbow = joint(sh, wrist, upperArm * W, forearm * W, S * c.side - F * 0.3f + U * 0.2f);
            return (sh, elbow, wrist, hand, dir);
        }

        /// <summary>The legs and claws as rods, for whatever has to make room for them.</summary>
        void layBones()
        {
            bones.Clear();
            foreach (var l in legs)
            {
                var j = joints(l);
                bones.Add(new Bone(j.hip, j.knee, 0.1f * W));
                bones.Add(new Bone(j.knee, j.foot, 0.07f * W));
            }
            foreach (var c in claws)
            {
                var j = joints(c);
                bones.Add(new Bone(j.shoulder, j.elbow, 0.07f * W));
                bones.Add(new Bone(j.elbow, j.wrist, 0.07f * W));
                bones.Add(new Bone(j.wrist, j.hand + j.dir * (0.4f * W), 0.13f * W));
            }
        }

        public V3? PushOut(V3 p, float margin)
        {
            V3 d = p - pos;
            float far = 1.7f * W + margin;
            if (length2(d) > far * far) return null;
            float lx = dot(d, F), ly = dot(d, U), lz = dot(d, S);
            float a = 0.45f * W + margin, b = 0.32f * W + margin, c = 0.52f * W + margin;
            float q = (lx * lx) / (a * a) + (ly * ly) / (b * b) + (lz * lz) / (c * c);
            if (q < 1 && q > 1e-6f)
            {
                float k = 1 / sqrt(q);
                return pos + F * (lx * k) + U * (ly * k) + S * (lz * k);
            }
            for (int n = 0; n < bones.Count; n++)
            {
                Bone bone = bones[n];
                V3 ab = bone.b - bone.a;
                float t = clamp01(dot(p - bone.a, ab) / max(length2(ab), 1e-8f));
                V3 nearest = bone.a + ab * t;
                V3 off = p - nearest;
                float len = length(off), reach = bone.r + margin;
                if (len < reach && len > 1e-5f) return nearest + off * (reach / len);
            }
            return null;
        }

        // MARK: drawing

        /// <summary>Colour of the shell at a local point, or of an eye. `mark` is 2 on a pupil.</summary>
        public (V3 color, int mark) skin(V3 p, bool eye)
        {
            if (eye) return p.x > 0.82f ? (pupil, 2) : (eyeTint, 0);
            if (p.x > 0.12f && p.y < 0.09f) return (face, 0);
            if (p.y < -0.02f) return (lerp(deep, orange, 0.45f), 0);
            float mottle = vnoise(p.x * 9 + 3, p.z * 9);
            return (lerp(lerp(deep, red, smooth(-0.05f, 0.16f, p.y)), orange, 0.5f * smooth(0.55f, 0.8f, mottle)), 0);
        }

        /// <summary>Colour along a limb: 0...1 runs down a leg to its toe, 2...3 along a claw to the tips of its
        /// fingers, 4...5 down a plate of its mouth.</summary>
        public static V3 limbColor(float tone)
        {
            if (tone >= 4) return lerp(face, pale, 0.3f + 0.5f * (tone - 4));
            if (tone >= 2) return lerp(red, pale, smooth(2.15f, 2.75f, tone));
            // red thigh, orange shin, a pale last joint with a dark tip, and a light band at each joint
            V3 c = tone < 0.45f ? lerp(red, orange, tone / 0.45f * 0.5f) : lerp(orange, yellow, (tone - 0.45f) / 0.55f);
            c = lerp(c, pale, 0.55f * smooth(0.06f, 0.01f, abs(tone - 0.4f)));
            c = lerp(c, pale, 0.55f * smooth(0.06f, 0.01f, abs(tone - 0.8f)));
            return lerp(c, deep, smooth(0.93f, 1, tone));
        }

        static float sgnpow(float x, float e) => x < 0 ? -pow(-x, e) : pow(x, e);

        /// <summary>The joint of a limb of two bones from `a` to `b`, bent towards `bend`.</summary>
        static V3 joint(V3 a, V3 b, float la, float lb, V3 bend)
        {
            V3 ab = b - a;
            float d = clampf(length(ab), abs(la - lb) + 1e-3f, la + lb - 1e-3f);
            V3 dir = norm(ab, new V3(1, 0, 0));
            float along = (la * la + d * d - lb * lb) / (2 * d);
            float @out = sqrt(max(la * la - along * along, 0));
            return a + dir * along + norm(bend - dir * dot(bend, dir)) * @out;
        }

        static float shade(V3 p, V3 n, Camera cam, float time)
        {
            float head = max(0, dot(n, norm(cam.pos - p)));
            float l = 0.32f + 0.5f * max(0, dot(n, lightDir)) + 0.3f * head * head;
            l *= 0.84f + 0.32f * vnoise(p.x * 3.1f + time * 0.9f, p.y * 2.2f + p.z * 3.1f - time * 0.6f);
            return min(l, 1);
        }

        Vtx[] surfaceV = new Vtx[0];

        /// <summary>A closed surface from rings of points, the first and the last ring being its two ends.</summary>
        void surface(CellBuffer buf, Camera cam, V3[] P, V3[] LP, int rings, int around, V3 centre, ushort oid, float time)
        {
            if (surfaceV.Length < rings * around) surfaceV = new Vtx[rings * around];
            Vtx[] V = surfaceV;
            for (int i = 0; i < rings; i++)
            {
                int ia = max(i - 1, 0), ib = min(i + 1, rings - 1);
                for (int j = 0; j < around; j++)
                {
                    int k = i * around + j;
                    int ja = (j + around - 1) % around, jb = (j + 1) % around;
                    V3 @out = norm(P[k] - centre);
                    V3 n = norm(cross(P[i * around + jb] - P[i * around + ja], P[ib * around + j] - P[ia * around + j]), @out);
                    if (dot(n, @out) < 0) n = -n;
                    if (i == 0 || i == rings - 1) n = @out;
                    V3 sp = cam.project(P[k]);
                    V[k] = new Vtx(sp, shade(P[k], n, cam, time) * (0.5f + 0.5f * fog(sp.z)), LP[k]);
                }
            }
            for (int i = 0; i < rings - 1; i++)
            {
                for (int j = 0; j < around; j++)
                {
                    int jb = (j + 1) % around;
                    buf.tri(V[i * around + j], V[(i + 1) * around + j], V[i * around + jb], Mat.shell, oid);
                    buf.tri(V[i * around + jb], V[(i + 1) * around + j], V[(i + 1) * around + jb], Mat.shell, oid);
                }
            }
        }

        const int NA = 10, NTS = 20;
        readonly V3[] shellP = new V3[NA * NTS];
        readonly V3[] shellLP = new V3[NA * NTS];
        const int ER = 6, EK = 8;
        readonly V3[] eyeQ = new V3[ER * EK];
        readonly V3[] eyeLQ = new V3[ER * EK];
        static readonly float[] stalkSteps = { 0, 0.35f, 0.7f, 1 };
        readonly V3[] stalk = new V3[4];

        public void draw(CellBuffer buf, Camera cam, float time)
        {
            // the shell: flat, squarish, higher above than below
            for (int i = 0; i < NA; i++)
            {
                float a = (float)i / (NA - 1) * PI;
                float r = pow(sin(a), 0.55f), ca = cos(a);
                float u = ca >= 0 ? 0.30f * pow(ca, 0.8f) : 0.22f * ca;
                for (int j = 0; j < NTS; j++)
                {
                    float phi = (float)j / NTS * TAU;
                    V3 lp = new V3(0.43f * r * sgnpow(sin(phi), 0.7f), u, 0.5f * r * sgnpow(cos(phi), 0.7f));
                    shellLP[i * NTS + j] = lp;
                    shellP[i * NTS + j] = world(lp);
                }
            }
            surface(buf, cam, shellP, shellLP, NA, NTS, pos, shellOid, time);

            // two plates hang over its mouth, hinged at the top; they part when it chews
            for (int i = 0; i < 2; i++)
            {
                float side = Sides[i];
                float g = gape * (i == 0 ? 1 : 0.6f + 0.4f * sin(chewPhase * 0.37f));
                tube(buf, cam,
                     new[] { world(new V3(0.42f, 0.0f, side * 0.045f)), world(new V3(0.455f, -0.06f, side * (0.05f + 0.03f * g))),
                             world(new V3(0.43f + 0.03f * g, -0.125f, side * (0.04f + 0.07f * g))) },
                     new[] { 0.04f * W, 0.05f * W, 0.035f * W }, new[] { 4.0f, 4.3f, 4.8f }, (ushort)(limbOid + 40 + i), 1, time);
            }

            // eyes on stalks at the front corners: the stalks bend the way the eyes look, and now and then one folds down
            for (int i = 0; i < eyes.Length; i++)
            {
                Eye e = eyes[i];
                float side = e.side;
                float fold = max(smooth(0, 0.5f, e.blink) * smooth(1, 0.5f, e.blink), e.tuck);
                V3 off = e.stalk.x;
                V3 foot = new V3(0.38f, 0.2f, side * 0.27f);
                V3 top = new V3(0.44f + off.x, 0.3f + 0.25f * (1 - 0.8f * fold) - 1.3f * (off.x * off.x + off.z * off.z),
                                side * (0.29f - 0.16f * fold) + off.z);
                for (int k = 0; k < 4; k++)
                {
                    float s = stalkSteps[k];
                    float bend = pow(s, 1.7f);
                    stalk[k] = world(new V3(lerp(foot.x, top.x, bend), lerp(foot.y, top.y, s), lerp(foot.z, top.z, bend)));
                }
                V3 eye = stalk[3];
                tube(buf, cam, stalk, new[] { 0.05f * W, 0.045f * W, 0.042f * W, 0.04f * W }, new[] { 0.5f, 0.5f, 0.5f, 0.5f },
                     (ushort)(limbOid + 30 + i), 1, time);
                V3 gaze = norm(F * e.look.x + U * e.look.y + S * e.look.z, F);
                V3 over = norm(U - gaze * dot(U, gaze), F);
                V3 across = cross(gaze, over);
                for (int r = 0; r < ER; r++)
                {
                    float a = (float)r / (ER - 1) * PI;
                    for (int k = 0; k < EK; k++)
                    {
                        float ang = (float)k / EK * TAU;
                        V3 lp = new V3(sin(a) * cos(ang), cos(a), sin(a) * sin(ang));
                        eyeLQ[r * EK + k] = lp;
                        eyeQ[r * EK + k] = eye + (gaze * lp.x + over * lp.y + across * lp.z) * (0.095f * W);
                    }
                }
                surface(buf, cam, eyeQ, eyeLQ, ER, EK, eye, (ushort)(eyeOid + i), time);
            }

            for (int i = 0; i < legs.Length; i++)
            {
                Leg l = legs[i];
                var j = joints(l);
                // legs on the far side stand in the shade of the shell
                // and each leg is lit a little differently from the next, so they do not merge
                float lit = (dot(j.foot - pos, cam.pos - pos) > 0 ? 1 : 0.7f) * (i % 2 == 0 ? 1 : 0.8f);
                var curve = legCurve(j.hip, j.knee, j.foot, l);
                tube(buf, cam, curve.pts, curve.rad, curve.tone, (ushort)(limbOid + i), lit, time);
            }

            for (int i = 0; i < claws.Length; i++)
            {
                Claw c = claws[i];
                int n = i;
                var j = joints(c);
                V3 hand = j.hand, dir = j.dir;
                tube(buf, cam, new[] { j.shoulder, j.elbow, j.wrist }, new[] { 0.07f * W, 0.065f * W, 0.06f * W },
                     new[] { 0.05f, 0.15f, 0.25f }, (ushort)(limbOid + 10 + n), 1, time);

                // raised claws open towards each other, lowered ones upwards
                V3 wide = lerp(U, S * -c.side, rear);
                V3 across = norm(wide - dir * dot(wide, dir), U);
                V3 at(float along, float off) => hand + (dir * along + across * off) * W;

                // the palm runs into the finger that does not move
                tube(buf, cam, new[] { at(-0.17f, 0), at(-0.05f, 0.01f), at(0.09f, -0.02f), at(0.23f, -0.1f), at(0.4f, -0.09f) },
                     new[] { 0.07f * W, 0.13f * W, 0.115f * W, 0.06f * W, 0.018f * W }, new[] { 2.0f, 2.1f, 2.3f, 2.7f, 3.0f },
                     (ushort)(limbOid + 12 + n), 1, time);

                V3 hinge = at(0.09f, 0.07f);
                V3 alongV = dir * cos(c.open) + across * sin(c.open);
                V3 outV = across * cos(c.open) - dir * sin(c.open);
                tube(buf, cam, new[] { hinge, hinge + (alongV * 0.15f + outV * 0.035f) * W, hinge + alongV * (0.32f * W) },
                     new[] { 0.065f * W, 0.05f * W, 0.014f * W }, new[] { 2.4f, 2.7f, 3.0f }, (ushort)(limbOid + 14 + n), 1, time);
            }
        }

        static readonly float[] thick = { 0.09f, 0.105f, 0.1f, 0.088f, 0.066f, 0.08f, 0.076f, 0.06f, 0.044f, 0.046f, 0.016f };
        readonly V3[] ctl = new V3[6];

        /// <summary>A leg as it is drawn: the thigh arched, the knee rounded, the shin bowed outwards and the
        /// last joint hooked down, each part thicker in its middle than at its joints.</summary>
        (V3[] pts, float[] rad, float[] tone) legCurve(V3 hip, V3 knee, V3 foot, in Leg l)
        {
            V3 @out = norm(new V3(foot.x - hip.x, 0, foot.z - hip.z), S * l.side);
            ctl[0] = hip;
            ctl[1] = lerp(hip, knee, 0.5f) + U * (0.04f * l.bow * W);
            ctl[2] = knee - U * (0.02f * W);
            ctl[3] = lerp(knee, foot, 0.5f) + @out * (0.06f * l.bow * W) + U * (0.02f * W);
            ctl[4] = lerp(knee, foot, 0.82f) + @out * (0.04f * l.bow * W);
            ctl[5] = foot;
            // how thick it is at each of those, and half way between them
            int spans = ctl.Length - 1;
            var pts = new V3[spans * 2 + 1];
            var rad = new float[spans * 2 + 1];
            var tone = new float[spans * 2 + 1];
            int m = 0;
            for (int k = 0; k < spans; k++)
            {
                V3 p0 = ctl[max(k - 1, 0)], p1 = ctl[k], p2 = ctl[k + 1], p3 = ctl[min(k + 2, spans)];
                for (int step = 0; step < 2; step++)
                {
                    float t = step / 2f, t2 = t * t, t3 = t2 * t;
                    pts[m] = ((p1 * 2) + (p2 - p0) * t + (p0 * 2 - p1 * 5 + p2 * 4 - p3) * t2
                        + (p1 * 3 - p0 - p2 * 3 + p3) * t3) * 0.5f;
                    rad[m] = thick[k * 2 + step] * W;
                    tone[m] = (float)(k * 2 + step) / (spans * 2);
                    m++;
                }
            }
            pts[m] = foot;
            rad[m] = thick[spans * 2] * W;
            tone[m] = 1;
            return (pts, rad, tone);
        }

        const int TK = 8;
        V3[] tubeS = new V3[0];
        float[] tubeL = new float[0];
        V3[] tubeSc = new V3[0];
        float[] tubeMid = new float[0];

        /// <summary>A round limb through `pts`, as thick as `rad` at each of them; `tone` picks the colour along it.</summary>
        void tube(CellBuffer buf, Camera cam, V3[] pts, float[] rad, float[] tone, ushort oid, float lit, float time)
        {
            int n = pts.Length;
            if (tubeSc.Length < n)
            {
                tubeS = new V3[n * TK];
                tubeL = new float[n * TK];
                tubeSc = new V3[n];
                tubeMid = new float[n];
            }
            V3[] sc = tubeSc;
            float[] mid = tubeMid;
            for (int k = 0; k < n; k++) sc[k] = cam.project(pts[k]);
            for (int k = 0; k < n; k++)
            {
                V3 T = norm(pts[min(k + 1, n - 1)] - pts[max(k - 1, 0)]);
                V3 e1 = norm(cross(T, norm(cam.pos - pts[k])), new V3(1, 0, 0));
                V3 e2 = cross(e1, T);
                float dim = lit * (0.5f + 0.5f * fog(sc[k].z));
                mid[k] = shade(pts[k], e2, cam, time) * dim;
                for (int j = 0; j < TK; j++)
                {
                    float ang = (float)j / TK * TAU;
                    V3 nrm = e1 * cos(ang) + e2 * sin(ang);
                    V3 p = pts[k] + nrm * rad[k];
                    tubeS[k * TK + j] = cam.project(p);
                    tubeL[k * TK + j] = shade(p, nrm, cam, time) * dim;
                }
            }
            for (int k = 0; k < n - 1; k++)
            {
                // which way this stretch runs on the grid, for the strokes it is drawn with
                float ax = sc[k + 1].x - sc[k].x, ay = sc[k + 1].y - sc[k].y;
                float al = max(sqrt(ax * ax + ay * ay), 1e-4f);
                V3 pa = new V3(tone[k], ax / al, ay / al), pb = new V3(tone[k + 1], ax / al, ay / al);
                for (int j = 0; j < TK; j++)
                {
                    int jb = (j + 1) % TK;
                    var v0 = new Vtx(tubeS[k * TK + j], tubeL[k * TK + j], pa);
                    var v1 = new Vtx(tubeS[(k + 1) * TK + j], tubeL[(k + 1) * TK + j], pb);
                    var v2 = new Vtx(tubeS[k * TK + jb], tubeL[k * TK + jb], pa);
                    var v3 = new Vtx(tubeS[(k + 1) * TK + jb], tubeL[(k + 1) * TK + jb], pb);
                    buf.tri(v0, v1, v2, Mat.limb, oid);
                    buf.tri(v2, v1, v3, Mat.limb, oid);
                }
                // the centre line keeps a limb thinner than a cell from breaking up
                V3 p0 = sc[k], p1 = sc[k + 1];
                p0.z += 0.01f;
                p1.z += 0.01f;
                buf.thread(p0, p1, Mat.limb, oid, mid[k], mid[k + 1], (pa + pb) / 2);
            }
        }
    }
}
