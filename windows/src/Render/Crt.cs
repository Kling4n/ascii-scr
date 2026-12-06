// The picture tube: what an old CRT screen does to a picture, on the graphics card.
// GlRenderer draws the character grid into a texture (in the tube's colours), and
// from there:
//
//   1. afterglow  the picture is kept, a little dimmer every frame, in a texture of its
//                 own (smaller at a lower quality), so light lingers where it has been
//   2. glow       the bright parts, halved in size five times and summed back up with
//                 a little blur at each step: a tight glow around every character and a
//                 faint, wide halo around a bright sky
//   3. the glass  into the window: the picture, shaken by a failing horizontal sync and
//                 by jitter, its colours a little apart, the afterglow, snow, a band of
//                 light rolling down, a scanline, pixel or sub-pixel pattern, the glow,
//                 light from the room on the glass, brightness with a flicker, and round
//                 it a margin and a frame that mirrors the screen's light
//
// These are the settings of cool-retro-term, without the curved screen. The code is
// written for this program; cool-retro-term is GPL and none of its code is used.
using System;
using System.Drawing;

namespace AsciiSS
{
    sealed class Crt : IDisposable
    {
        /// <summary>Glow levels, from half the size of the picture down to 1/32.</summary>
        const int Levels = 5;

        const string BurnSource = @"#version 120
uniform sampler2D uScreen;  // the picture this frame
uniform sampler2D uBefore;  // the afterglow so far
uniform vec2 uSize;         // this target, pixels
uniform float uKeep, uFade;
void main() {
    vec2 uv = gl_FragCoord.xy / uSize;
    vec2 o = 0.25 / uSize;
    vec3 now = 0.25 * (texture2D(uScreen, uv + o).rgb + texture2D(uScreen, uv - o).rgb
                     + texture2D(uScreen, uv + vec2(o.x, -o.y)).rgb + texture2D(uScreen, uv - vec2(o.x, -o.y)).rgb);
    vec3 before = texture2D(uBefore, uv).rgb;
    gl_FragColor = vec4(max(now, before * uKeep - vec3(uFade)), 1.0);
}
";

        const string DownSource = @"#version 120
uniform sampler2D uSource;
uniform sampler2D uBurn;
uniform vec2 uTexel;    // one texel of the source
uniform vec2 uSize;     // the target, pixels
uniform float uFirst;   // 1 on the first step: only what is bright glows, the afterglow with it
uniform float uBurnOn;
uniform float uQuarter; // 1 to go to a quarter of the size in one step
uniform vec3 uDark;     // the tube's dark, which does not glow

vec3 tap(vec2 uv) {
    vec3 c = texture2D(uSource, uv).rgb;
    if (uFirst > 0.5) {
        if (uBurnOn > 0.5) c = max(c, texture2D(uBurn, uv).rgb * 0.85);
        c = max(c - uDark, 0.0);
        c *= smoothstep(0.05, 0.42, max(c.r, max(c.g, c.b)));
    }
    return c;
}

void main() {
    vec2 uv = gl_FragCoord.xy / uSize;
    vec2 o = uTexel;
    vec3 c;
    if (uQuarter > 0.5) {
        // four taps between four texels each: a box of 4 x 4
        c = 0.25 * (tap(uv + o) + tap(uv - o) + tap(uv + vec2(o.x, -o.y)) + tap(uv - vec2(o.x, -o.y)));
    } else {
        c = 0.125 * (4.0 * tap(uv) + tap(uv + o) + tap(uv - o) + tap(uv + vec2(o.x, -o.y)) + tap(uv - vec2(o.x, -o.y)));
    }
    gl_FragColor = vec4(c, 1.0);
}
";

        // a small tent filter, for blurring a texture of half the size while it is scaled up
        const string Tent = @"
vec3 tent(sampler2D t, vec2 uv, vec2 texel) {
    vec2 h = texel * 0.5;
    vec3 c = texture2D(t, uv + vec2(-2.0 * h.x, 0.0)).rgb + texture2D(t, uv + vec2(2.0 * h.x, 0.0)).rgb
           + texture2D(t, uv + vec2(0.0, -2.0 * h.y)).rgb + texture2D(t, uv + vec2(0.0, 2.0 * h.y)).rgb;
    c += 2.0 * (texture2D(t, uv + h).rgb + texture2D(t, uv - h).rgb
              + texture2D(t, uv + vec2(h.x, -h.y)).rgb + texture2D(t, uv + vec2(-h.x, h.y)).rgb);
    return c / 12.0;
}
";

        const string UpSource = @"#version 120
uniform sampler2D uSame;    // this level, from the way down
uniform sampler2D uSmall;   // the level below it, already summed up
uniform vec2 uTexel;        // one texel of uSmall
uniform vec2 uSize;         // the target, pixels
uniform float uWide;        // how much of the wider glow below to bring along
" + Tent + @"
void main() {
    vec2 uv = gl_FragCoord.xy / uSize;
    gl_FragColor = vec4((texture2D(uSame, uv).rgb + uWide * tent(uSmall, uv, uTexel)) / (1.0 + uWide), 1.0);
}
";

        const string GlassSource = @"#version 120
uniform sampler2D uScreen;  // the picture, rows from the bottom
uniform sampler2D uGlow;    // its glow
uniform sampler2D uBurn;    // its afterglow
uniform vec2 uWindow;       // pixels
uniform vec4 uPicture;      // where the picture is in the window: left, top, width, height, pixels
uniform vec4 uOpening;      // the screen inside the frame, the same way
uniform float uRadius;      // of the screen's corners, pixels
uniform float uFramePx;     // how wide the frame is, 0 for none
uniform vec3 uFrameColor;
uniform float uShine;       // how much of the glow the frame mirrors
uniform float uAmbient;     // light from the room
uniform vec3 uLit, uDark;   // the tube's colours
uniform vec2 uGlowTexel;
uniform float uGlowGain;    // 0: no glow on the picture
uniform float uBurnOn, uBurnGain;
uniform float uShift;       // how far apart the colours are, pixels
uniform float uJitter;      // pixels
uniform vec2 uSync;         // the sideways jerk: how far (pixels) and how many waves down the picture
uniform float uTime, uSeed;
uniform float uNoise;       // snow
uniform float uLine;        // the band of light rolling down
uniform float uLinePos;     // where its lower edge is, 0...1 down the picture
uniform float uRaster;      // 0 none, 1 scanlines, 2 pixels, 3 sub-pixels
uniform vec4 uVirtual;      // a pixel of the old screen: width, height, and where one starts, window pixels
uniform float uGain;        // brightness, with the flicker
" + Tent + @"
// a hash without sine, after Dave Hoskins
float hash(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * 0.1031);
    q += dot(q, q.yzx + 33.33);
    return fract((q.x + q.y) * q.z);
}

// distance from a rectangle with rounded corners, < 0 inside, pixels
float box(vec2 p, vec4 r, float radius) {
    vec2 q = abs(p - (r.xy + r.zw * 0.5)) - r.zw * 0.5 + vec2(radius);
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - radius;
}

// the glow at a place in the picture (0...1 from the top left), dying away outside it
vec3 glowAt(vec2 q) {
    vec2 away = max(max(-q, q - 1.0), 0.0);
    return tent(uGlow, vec2(clamp(q.x, 0.0, 1.0), 1.0 - clamp(q.y, 0.0, 1.0)), uGlowTexel) * exp(-dot(away, away) * 300.0);
}

vec3 frame(vec2 p, float d) {
    if (uFramePx < 0.5) return vec3(0.0);
    vec2 n = (p - (uOpening.xy + uOpening.zw * 0.5)) / (uOpening.zw * 0.5 + vec2(uFramePx));
    // lit from above: the top face most, then the left, the right and the bottom
    float sides = smoothstep(-0.015, 0.015, abs(n.x) - abs(n.y));
    float shade = mix(n.y < 0.0 ? 1.0 : 0.42, n.x < 0.0 ? 0.78 : 0.6, sides);
    float depth = clamp(d / uFramePx, 0.0, 1.0);
    float bevel = mix(0.5, 1.0, smoothstep(0.0, 0.18, depth)) * mix(1.0, 0.85, smoothstep(0.85, 1.0, depth));
    vec3 c = uFrameColor * shade * bevel * (0.45 + 0.8 * uAmbient);
    // the screen's light, mirrored in the frame around the edge of the glass
    vec2 e = clamp(p, uOpening.xy, uOpening.xy + uOpening.zw);
    vec2 m = 2.0 * e - p;
    c += glowAt((m - uPicture.xy) / uPicture.zw) * uShine * 1.6 * exp(-d / max(uFramePx * 0.4, 1.0));
    c += vec3(hash(p) - 0.5) * 0.02;
    return c;
}

void main() {
    vec2 p = vec2(gl_FragCoord.x, uWindow.y - gl_FragCoord.y);   // pixels from the top left
    float d = box(p, uOpening, uRadius);

    // where this pixel shows the picture: shaken sideways by the sync, and by the jitter
    vec2 pp = p;
    if (uSync.x > 0.0) pp.x += uSync.x * sin(6.2831853 * ((p.y - uPicture.y) / uPicture.w * uSync.y + uTime * 1.3));
    if (uJitter > 0.0) {
        vec2 cell = floor(p * 0.5) + vec2(uSeed);
        pp += (vec2(hash(cell), hash(cell + 17.0)) - 0.5) * uJitter * vec2(1.0, 0.35);
    }
    vec2 q = (pp - uPicture.xy) / uPicture.zw;
    vec2 tc = vec2(q.x, 1.0 - q.y);
    vec2 inside = step(vec2(0.0), q) * step(q, vec2(1.0));

    float s = uShift / uPicture.z;
    vec3 col = vec3(texture2D(uScreen, tc + vec2(s, 0.0)).r, texture2D(uScreen, tc).g, texture2D(uScreen, tc - vec2(s, 0.0)).b);
    if (uBurnOn > 0.5) col = max(col, texture2D(uBurn, tc).rgb * uBurnGain);
    col = mix(uDark, col, inside.x * inside.y);

    // snow, most in the middle, and the band of light, both in the colour of what is lit
    if (uNoise > 0.0) col += uLit * hash(p + vec2(uSeed * 13.7, uSeed * 7.3)) * uNoise * 0.6 * max(1.0 - 1.3 * length(q - 0.5), 0.0);
    if (uLine > 0.0) {
        float r = q.y - uLinePos;
        col += uLit * (r < 0.0 ? smoothstep(-0.12, 0.0, r) : 1.0 - smoothstep(0.0, 0.006, r)) * uLine * 0.22;
    }

    // the pattern the screen is drawn in, wider where it is bright, as the beam is
    if (uRaster > 0.5) {
        vec2 f = fract((p - uVirtual.zw) / uVirtual.xy);
        float l = clamp(max(col.r, max(col.g, col.b)), 0.0, 1.0);
        float beamY = pow(max(0.5 - 0.5 * cos(6.2831853 * f.y), 0.0), mix(1.5, 0.45, l));
        if (uRaster < 1.5) {
            col *= mix(0.58, 1.0, beamY) * 1.21;
        } else if (uRaster < 2.5) {
            float beamX = pow(max(0.5 - 0.5 * cos(6.2831853 * f.x), 0.0), mix(1.2, 0.4, l));
            col *= mix(0.5, 1.0, beamY * beamX) * 1.33;
        } else {
            vec3 stripes = max(0.5 + 0.5 * cos(6.2831853 * (f.x - vec3(1.0 / 6.0, 0.5, 5.0 / 6.0))), 0.0);
            col *= mix(vec3(0.35), vec3(1.0), stripes) * mix(0.6, 1.0, beamY) * 1.7;
        }
    }

    // the glow lies on the glass, over the gaps in the pattern and out into the margin
    if (uGlowGain > 0.0) col += glowAt(q) * uGlowGain;

    // light from the room on the glass, most in the middle
    vec2 g = clamp((p - uOpening.xy) / uOpening.zw, 0.0, 1.0);
    col += vec3(0.9, 0.95, 1.0) * uAmbient * 0.12 * sqrt(16.0 * g.x * (1.0 - g.x) * g.y * (1.0 - g.y));
    col *= uGain;

    if (d > -1.0) col = mix(col, frame(p, d), clamp(d + 0.5, 0.0, 1.0));
    gl_FragColor = vec4(col, 1.0);
}
";

        readonly GlApi gl;
        readonly GlProgram burn, down, up, glass;
        GlTarget screen;
        readonly GlTarget[] burns = new GlTarget[2];
        /// <summary>[1] is half the size of the picture, [Levels] 1/32; [0] is not used.</summary>
        readonly GlTarget[] downs = new GlTarget[Levels + 1];
        /// <summary>[i] is the sum of downs[i] and all the levels below it; [0] is not used.</summary>
        readonly GlTarget[] ups = new GlTarget[Levels];
        int width, height, burnW, burnH, now;
        uint wideFormat = GL.RGBA16F;
        readonly Random random = new Random();
        int frame;

        public bool Broken { get; private set; }
        public string State { get; private set; } = "picture tube not used yet";

        /// <summary>The texture the grid is drawn into.</summary>
        public GlTarget Screen => screen;

        public Crt(GlApi gl)
        {
            this.gl = gl;
            burn = GlProgram.Build(gl, "burn", BurnSource);
            down = GlProgram.Build(gl, "down", DownSource);
            up = GlProgram.Build(gl, "up", UpSource);
            glass = GlProgram.Build(gl, "glass", GlassSource);
            burn.Use().Unit("uScreen", 0);
            burn.Unit("uBefore", 1);
            down.Use().Unit("uSource", 0);
            down.Unit("uBurn", 1);
            up.Use().Unit("uSame", 0);
            up.Unit("uSmall", 1);
            glass.Use().Unit("uScreen", 0);
            glass.Unit("uGlow", 1);
            glass.Unit("uBurn", 2);
        }

        /// <summary>How much of the afterglow is left after <paramref name="dt"/> seconds, for an
        /// afterglow from 0 (none) to 1 (long).</summary>
        static void Afterglow(float amount, float dt, out float keep, out float fade)
        {
            // seconds for the glow to fall to a third
            float tau = 0.05f + 0.75f * (float)Math.Pow(amount, 1.5);
            keep = (float)Math.Exp(-dt / tau);
            // and a little off the top as well, so that the last of it cannot get stuck
            fade = Math.Max(0.6f / 255, 0.03f * dt / tau);
        }

        /// <summary>Gets the textures ready for a picture of this size. False if the driver cannot do it,
        /// and then from now on.</summary>
        public bool Begin(int w, int h, TubeLook look)
        {
            if (Broken) return false;
            int bw = Math.Max((int)Math.Round(w * look.BurnInQuality), 1), bh = Math.Max((int)Math.Round(h * look.BurnInQuality), 1);
            if (w != width || h != height || bw != burnW || bh != burnH || screen == null)
            {
                Free();
                if (!Make(w, h, bw, bh))
                {
                    Free();
                    Broken = true;
                    State = "no picture tube: the driver cannot draw into textures of " + w + "x" + h;
                    Log.Write(State);
                    return false;
                }
            }
            return true;
        }

        bool Make(int w, int h, int bw, int bh)
        {
            width = w;
            height = h;
            burnW = bw;
            burnH = bh;
            screen = GlTarget.Make(gl, w, h, GL.RGBA8);
            if (screen == null) return false;
            // half floats keep the glow's faint edges smooth and let the afterglow fade all the way;
            // 8 bits will do where there are none
            while (true)
            {
                bool ok = true;
                for (int i = 0; i < 2 && ok; i++) ok = (burns[i] = GlTarget.Make(gl, bw, bh, wideFormat)) != null;
                for (int i = 1; i <= Levels && ok; i++)
                {
                    int lw = Math.Max(w >> i, 1), lh = Math.Max(h >> i, 1);
                    ok = (downs[i] = GlTarget.Make(gl, lw, lh, wideFormat)) != null
                        && (i == Levels || (ups[i] = GlTarget.Make(gl, lw, lh, wideFormat)) != null);
                }
                if (ok) break;
                FreeWide();
                if (wideFormat == GL.RGBA8) return false;
                wideFormat = GL.RGBA8;
            }
            State = "picture tube, glow in " + (wideFormat == GL.RGBA16F ? "half floats" : "8 bits");
            return true;
        }

        /// <summary>The afterglow, the glow, and then the glass into the window.</summary>
        public void Finish(TubeLook look, GridLayout L, GlyphAtlas atlas, int winW, int winH, Rectangle picture,
                           float time, float dt, float fade)
        {
            frame++;
            float px = winH / 1080f;

            // 1. the afterglow
            bool burnOn = look.BurnIn > 0;
            if (burnOn)
            {
                now ^= 1;
                Afterglow(look.BurnIn, dt, out float keep, out float lose);
                burn.Use();
                burns[now].Bind(gl);
                gl.ActiveTexture(GL.TEXTURE0);
                GL.glBindTexture(GL.TEXTURE_2D, screen.Texture);
                gl.ActiveTexture(GL.TEXTURE0 + 1);
                GL.glBindTexture(GL.TEXTURE_2D, burns[now ^ 1].Texture);
                burn.Set("uSize", burnW, burnH);
                burn.Set("uKeep", keep);
                burn.Set("uFade", lose);
                GL.FullQuad();
            }

            // 2. the glow, which the frame mirrors as well
            bool glowOn = look.Bloom > 0 || (look.FrameSize > 0 && look.FrameShininess > 0);
            int first = look.BloomQuality < 0.5f ? 2 : 1;
            if (glowOn)
            {
                down.Use();
                down.Set("uDark", look.Dark);
                down.Set("uBurnOn", burnOn ? 1 : 0);
                gl.ActiveTexture(GL.TEXTURE0 + 1);
                GL.glBindTexture(GL.TEXTURE_2D, burns[now].Texture);
                gl.ActiveTexture(GL.TEXTURE0);
                for (int i = first; i <= Levels; i++)
                {
                    GlTarget src = i == first ? screen : downs[i - 1], dst = downs[i];
                    dst.Bind(gl);
                    GL.glBindTexture(GL.TEXTURE_2D, src.Texture);
                    down.Set("uTexel", 1f / src.Width, 1f / src.Height);
                    down.Set("uSize", dst.Width, dst.Height);
                    down.Set("uFirst", i == first ? 1 : 0);
                    down.Set("uQuarter", i == first && first == 2 ? 1 : 0);
                    GL.FullQuad();
                }
                up.Use();
                up.Set("uWide", 1.5f);
                for (int i = Levels - 1; i >= first; i--)
                {
                    GlTarget small = i == Levels - 1 ? downs[Levels] : ups[i + 1];
                    ups[i].Bind(gl);
                    gl.ActiveTexture(GL.TEXTURE0);
                    GL.glBindTexture(GL.TEXTURE_2D, downs[i].Texture);
                    gl.ActiveTexture(GL.TEXTURE0 + 1);
                    GL.glBindTexture(GL.TEXTURE_2D, small.Texture);
                    up.Set("uTexel", 1f / small.Width, 1f / small.Height);
                    up.Set("uSize", ups[i].Width, ups[i].Height);
                    GL.FullQuad();
                }
            }

            // 3. the glass
            gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
            GL.glViewport(0, 0, winW, winH);
            glass.Use();
            gl.ActiveTexture(GL.TEXTURE0);
            GL.glBindTexture(GL.TEXTURE_2D, screen.Texture);
            gl.ActiveTexture(GL.TEXTURE0 + 1);
            GL.glBindTexture(GL.TEXTURE_2D, ups[first].Texture);
            gl.ActiveTexture(GL.TEXTURE0 + 2);
            GL.glBindTexture(GL.TEXTURE_2D, burns[now].Texture);

            glass.Set("uWindow", winW, winH);
            glass.Set("uPicture", picture.X, picture.Y, picture.Width, picture.Height);
            int fp = look.FramePixels(winH);
            glass.Set("uOpening", fp, fp, winW - 2 * fp, winH - 2 * fp);
            glass.Set("uRadius", Math.Min(look.RadiusPixels(winH), Math.Min(winW, winH) / 2f - fp - 1));
            glass.Set("uFramePx", fp);
            glass.Set("uFrameColor", look.FrameColor);
            glass.Set("uShine", glowOn ? look.FrameShininess : 0);
            glass.Set("uAmbient", look.AmbientLight);
            glass.Set("uLit", look.Lit);
            glass.Set("uDark", look.Dark);
            glass.Set("uGlowTexel", 1f / ups[first].Width, 1f / ups[first].Height);
            glass.Set("uGlowGain", look.Bloom * 2.2f);
            glass.Set("uBurnOn", burnOn ? 1 : 0);
            glass.Set("uBurnGain", 0.85f);
            glass.Set("uShift", look.RgbShift * 4 * px);
            glass.Set("uJitter", look.Jitter * 6 * px);
            glass.Set("uTime", time);
            glass.Set("uSeed", frame % 911);
            glass.Set("uNoise", look.StaticNoise);
            glass.Set("uLine", look.GlowLine);
            // the band takes seven seconds from above the top to below the bottom
            glass.Set("uLinePos", (time / 7f) % 1f * 1.24f - 0.12f);

            // the horizontal sync lets go now and then, more often and further the worse it is
            float hs = look.HorizontalSync;
            if (hs > 0 && random.NextDouble() < 0.03 + 0.3 * hs)
            {
                glass.Set("uSync", (float)(hs * hs * 0.06 * picture.Width * random.NextDouble() + hs * 1.5 * px),
                          (float)(4 + 36 * random.NextDouble()));
            }
            else
            {
                glass.Set("uSync", 0, 0);
            }

            // a pixel of the old screen: a whole number of them to a row of characters, about one for
            // every three pixels at 1080 lines, or the letters' own dots where they are crisp and big enough
            float sx = picture.Width / (float)L.Width, sy = picture.Height / (float)L.Height;
            float cellW = L.CellW * sx, cellH = L.CellH * sy;
            int rows = Math.Max(1, (int)Math.Round(cellH / Math.Max(2.6f, winH / 360f)));
            if (look.PixelFont && cellH / atlas.CellH >= 2.6f) rows = atlas.CellH;
            float vy = cellH / rows;
            int cols = look.PixelFont && cellW / atlas.CellW >= 2.6f ? atlas.CellW : Math.Max(1, (int)Math.Round(cellW / vy));
            glass.Set("uRaster", (float)look.Raster);
            glass.Set("uVirtual", cellW / cols, vy, picture.X + L.OriginX * sx, picture.Y + L.OriginY * sy);

            float flicker = 1 + (float)(random.NextDouble() - 0.5) * look.Flickering;
            glass.Set("uGain", look.Gain * flicker * fade);

            GL.FullQuad();
            for (int i = 2; i >= 0; i--)
            {
                gl.ActiveTexture(GL.TEXTURE0 + (uint)i);
                GL.glBindTexture(GL.TEXTURE_2D, 0);
            }
        }

        void FreeWide()
        {
            for (int i = 0; i < burns.Length; i++)
            {
                burns[i]?.Free(gl);
                burns[i] = null;
            }
            for (int i = 0; i < downs.Length; i++)
            {
                downs[i]?.Free(gl);
                downs[i] = null;
            }
            for (int i = 0; i < ups.Length; i++)
            {
                ups[i]?.Free(gl);
                ups[i] = null;
            }
        }

        void Free()
        {
            FreeWide();
            screen?.Free(gl);
            screen = null;
            width = height = burnW = burnH = 0;
        }

        public void Dispose() => Free();
    }
}
