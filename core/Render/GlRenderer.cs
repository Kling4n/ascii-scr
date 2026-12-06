// Draws a scene's character grid with OpenGL: one full-screen pass that lays the
// animation's backdrop and light behind the characters and looks each pixel up in
// the glyph atlas (from the ASCII Reef port), in the picture tube's colours. Where
// the driver can draw into textures, the picture tube (Crt.cs) does the rest. The
// context is the platform's: made current on this thread before Create, and shown
// by the platform after each Draw.
using System;
using System.Drawing;

namespace AsciiSS
{
    public sealed class GlRenderer : IDisposable
    {
        const string GridSource = @"
uniform vec2 uOrigin;     // top-left corner of the grid, pixels
uniform vec2 uCell;       // cell size, pixels
uniform vec2 uGrid;       // grid size, cells
uniform vec2 uTarget;     // target size, pixels
uniform vec2 uAtlasCell;  // a cell of the atlas, which may have fewer pixels than a cell on the screen
uniform float uAtlasW;
uniform sampler2D uCells;
uniform sampler2D uAtlas;
uniform sampler2D uLight;
uniform vec3 uTop, uBottom;   // the backdrop, from the top down to nine tenths of the way
uniform vec3 uVignette;       // how much darker the edge is, and the middle of that
uniform vec3 uLightMode;      // light kept as its square root (1 or 0), its gain, darkened with the edge (1 or 0)
uniform vec3 uLit, uDark;     // the tube's colours for lit and dark
uniform float uChroma;        // how much of the animation's own colour comes through
uniform float uTint;          // 0: the colours as they are
uniform float uGain;

void main() {
    vec2 frag = vec2(gl_FragCoord.x, uTarget.y - gl_FragCoord.y);
    vec2 uv = frag / uTarget;
    vec2 v = uv - uVignette.yz;
    float vig = 1.0 - uVignette.x * dot(v, v);
    vec3 col = mix(uTop, uBottom, smoothstep(0.0, 0.9, uv.y)) * vig;

    vec2 px = frag - uOrigin;
    vec2 cf = px / uCell;
    vec3 l = TEX(uLight, cf / uGrid).rgb;
    l = mix(l, l * l, uLightMode.x);
    col += l * uLightMode.y * mix(1.0, vig, uLightMode.z);

    vec2 ci = floor(cf);
    if (ci.x >= 0.0 && ci.y >= 0.0 && ci.x < uGrid.x && ci.y < uGrid.y) {
        vec4 c = TEX(uCells, (ci + 0.5) / uGrid);
        float gi = floor(c.a * 255.0 + 0.5);
        if (gi > 0.0) {
            vec2 lp = floor((floor(px) - ci * uCell) * uAtlasCell / uCell);
            float a = TEX(uAtlas, vec2((gi * uAtlasCell.x + lp.x + 0.5) / uAtlasW, (lp.y + 0.5) / uAtlasCell.y)).r;
            col = mix(col, c.rgb, a);
        }
    }

    if (uTint > 0.5) {
        float grey = clamp(dot(col, vec3(0.21, 0.72, 0.07)), 0.0, 1.0);
        vec3 lit = mix(uLit, col * uLit / max(grey, 0.0001), uChroma);
        col = mix(uDark, lit, grey);
    }
    OUT = vec4(col * uGain, 1.0);
}
";

        readonly GlApi gl;
        readonly GlProgram grid;
        readonly uint[] tex = new uint[3]; // cells, atlas, light
        int cellsW, cellsH;
        GlyphAtlas atlasNow;
        /// <summary>The picture tube, or null where the driver cannot draw into textures.</summary>
        readonly Crt crt;
        float time;
        bool disposed;
        public readonly string Description;
        public GlApi Api => gl;

        GlRenderer(GlApi gl, GlProgram grid, Crt crt, string description)
        {
            this.gl = gl;
            this.grid = grid;
            this.crt = crt;
            Description = description;
            grid.Use();
            grid.Unit("uCells", 0);
            grid.Unit("uAtlas", 1);
            grid.Unit("uLight", 2);
            for (int i = 0; i < 3; i++)
            {
                tex[i] = gl.GenTexture();
                gl.BindTexture(GL.TEXTURE_2D, tex[i]);
                int filter = i == 2 ? GL.LINEAR : GL.NEAREST;
                gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, filter);
                gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, filter);
                gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, GL.CLAMP_TO_EDGE);
                gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, GL.CLAMP_TO_EDGE);
            }
            gl.PixelStore(GL.UNPACK_ALIGNMENT, 1);
            gl.PixelStore(GL.PACK_ALIGNMENT, 1);
            gl.Disable(GL.DEPTH_TEST);
            gl.Disable(GL.BLEND);
        }

        /// <summary>Sets up drawing in the context current on the calling thread. Returns null, with the
        /// reason, where it has no shaders.</summary>
        public static GlRenderer Create(GlApi gl, out string error)
        {
            error = null;
            try
            {
                if (!gl.HasShaders) throw new Exception("OpenGL " + gl.Version + " has no shaders");
                var grid = GlProgram.Build(gl, "grid", GridSource);
                Crt crt = null;
                if (!gl.HasFramebuffers)
                {
                    Log.Write("no picture tube: OpenGL " + gl.Version + " cannot draw into textures");
                }
                else
                {
                    try
                    {
                        crt = new Crt(gl);
                    }
                    catch (Exception e)
                    {
                        Log.Write("no picture tube: " + e.Message);
                    }
                }
                GlApi.Current = gl;
                return new GlRenderer(gl, grid, crt, "OpenGL " + gl.Version + (gl.Core ? " core" : "") + ", " + gl.Renderer);
            }
            catch (Exception e)
            {
                error = e.Message;
                return null;
            }
        }

        /// <summary>Whether the picture tube can be drawn: then the picture goes inside its frame,
        /// at the texture quality, and the tube scales it up.</summary>
        public bool HasTube => crt != null && !crt.Broken;

        /// <summary>What the picture tube did on the last frame, for the log and the command line.</summary>
        public string TubeState => crt == null ? "no picture tube" : crt.State;

        /// <summary>Draws one frame of <paramref name="scene"/>, <paramref name="dt"/> seconds after the one before,
        /// into framebuffer 0. <paramref name="L"/> is the grid in the picture's own pixels: the whole window
        /// without the tube, or <paramref name="picture"/> at the texture quality with it. <paramref name="fade"/>
        /// dims the picture while one animation gives way to the next.</summary>
        public void Draw(IScene scene, Backdrop bd, GridLayout L, GlyphAtlas atlas, TubeLook look,
                         int winW, int winH, Rectangle picture, float dt, float fade)
        {
            int cols = L.Cols, rows = L.Rows;
            if (scene.Cols != cols || scene.Rows != rows) return;
            time += dt;
            bool tube = HasTube && crt.Begin(L.Width, L.Height, look);

            grid.Use();
            if (atlas != atlasNow)
            {
                atlasNow = atlas;
                gl.ActiveTexture(GL.TEXTURE0 + 1);
                gl.BindTexture(GL.TEXTURE_2D, tex[1]);
                gl.TexImage2D(GL.TEXTURE_2D, 0, gl.OneByteInternal, atlas.Width, atlas.CellH, gl.OneByteFormat, GL.UNSIGNED_BYTE, atlas.Alpha);
            }
            gl.ActiveTexture(GL.TEXTURE0);
            gl.BindTexture(GL.TEXTURE_2D, tex[0]);
            bool fresh = cols != cellsW || rows != cellsH;
            if (fresh) gl.TexImage2D(GL.TEXTURE_2D, 0, GL.RGBA8, cols, rows, GL.RGBA, GL.UNSIGNED_BYTE, scene.Cells);
            else gl.TexSubImage2D(GL.TEXTURE_2D, 0, 0, cols, rows, GL.RGBA, GL.UNSIGNED_BYTE, scene.Cells);
            gl.ActiveTexture(GL.TEXTURE0 + 1);
            gl.BindTexture(GL.TEXTURE_2D, tex[1]);
            gl.ActiveTexture(GL.TEXTURE0 + 2);
            gl.BindTexture(GL.TEXTURE_2D, tex[2]);
            if (fresh) gl.TexImage2D(GL.TEXTURE_2D, 0, GL.RGBA8, cols, rows, GL.RGBA, GL.UNSIGNED_BYTE, scene.Light);
            else gl.TexSubImage2D(GL.TEXTURE_2D, 0, 0, cols, rows, GL.RGBA, GL.UNSIGNED_BYTE, scene.Light);
            cellsW = cols;
            cellsH = rows;
            gl.ActiveTexture(GL.TEXTURE0);

            grid.Set("uOrigin", L.OriginX, L.OriginY);
            grid.Set("uCell", L.CellW, L.CellH);
            grid.Set("uGrid", cols, rows);
            grid.Set("uTarget", L.Width, L.Height);
            grid.Set("uAtlasCell", atlas.CellW, atlas.CellH);
            grid.Set("uAtlasW", atlas.Width);
            grid.Set("uTop", bd.Top);
            grid.Set("uBottom", bd.Bottom);
            grid.Set("uVignette", new Rgb(bd.Vignette, bd.CenterX, bd.CenterY));
            grid.Set("uLightMode", new Rgb(bd.SquareLight ? 1 : 0, bd.LightGain, bd.LightVignetted ? 1 : 0));
            grid.Set("uLit", look.Lit);
            grid.Set("uDark", look.Dark);
            grid.Set("uChroma", look.Chroma);
            grid.Set("uTint", look.TrueColour ? 0 : 1);

            if (tube)
            {
                // the tube takes care of the brightness
                grid.Set("uGain", 1);
                crt.Screen.Bind(gl);
            }
            else
            {
                grid.Set("uGain", look.Gain * fade);
                if (gl.HasFramebuffers) gl.BindFramebuffer(GL.FRAMEBUFFER, gl.Screen);
                // the picture fills the window, from its bottom left
                gl.Viewport(0, winH - L.Height, L.Width, L.Height);
            }
            gl.Quad();

            if (tube) crt.Finish(look, L, atlas, winW, winH, picture, time, dt, fade);
        }

        byte[] readBytes = new byte[0];

        /// <summary>The frame just drawn, before it is shown: 0xAARRGGBB, rows top to bottom; into
        /// <paramref name="pixels"/> if it is the right size.</summary>
        public int[] ReadBack(int w, int h, int[] pixels = null)
        {
            if (readBytes.Length != w * h * 4) readBytes = new byte[w * h * 4];
            var bytes = readBytes;
            gl.Finish();
            if (gl.Screen != 0) gl.BindFramebuffer(GL.FRAMEBUFFER, gl.Screen);
            gl.ReadBuffer(gl.Screen != 0 ? GL.COLOR_ATTACHMENT0 : GL.BACK);
            gl.ReadPixels(0, 0, w, h, GL.BGRA, GL.UNSIGNED_BYTE, bytes);
            if (pixels == null || pixels.Length != w * h) pixels = new int[w * h];
            for (int y = 0; y < h; y++)
            {
                Buffer.BlockCopy(bytes, (h - 1 - y) * w * 4, pixels, y * w * 4, w * 4);
            }
            for (int i = 0; i < pixels.Length; i++) pixels[i] |= unchecked((int)0xFF000000);
            return pixels;
        }

        /// <summary>Black over the whole window, for while there is no picture yet.</summary>
        public void Clear(int w, int h)
        {
            if (gl.HasFramebuffers) gl.BindFramebuffer(GL.FRAMEBUFFER, gl.Screen);
            gl.Viewport(0, 0, w, h);
            gl.ClearColor(0, 0, 0, 1);
            gl.Clear(GL.COLOR_BUFFER_BIT);
        }

        /// <summary>Lets go of what it holds on the graphics card; the context stays.</summary>
        public void Dispose()
        {
            if (disposed) return;
            disposed = true;
            crt?.Dispose();
            foreach (uint t in tex) gl.DeleteTexture(t);
            grid.Free();
            if (GlApi.Current == gl) GlApi.Current = null;
        }
    }
}
