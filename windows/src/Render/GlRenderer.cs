// Draws a scene's character grid with OpenGL: one full-screen pass that lays the
// animation's backdrop and light behind the characters and looks each pixel up in
// the glyph atlas (from the ASCII Reef port), in the picture tube's colours. Where
// the driver can draw into textures, the picture tube (Crt.cs) does the rest.
using System;
using System.Drawing;
using System.Runtime.InteropServices;

namespace AsciiSS
{
    public sealed class GlRenderer : IDisposable
    {
        const string GridSource = @"#version 120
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
    vec3 l = texture2D(uLight, cf / uGrid).rgb;
    l = mix(l, l * l, uLightMode.x);
    col += l * uLightMode.y * mix(1.0, vig, uLightMode.z);

    vec2 ci = floor(cf);
    if (ci.x >= 0.0 && ci.y >= 0.0 && ci.x < uGrid.x && ci.y < uGrid.y) {
        vec4 c = texture2D(uCells, (ci + 0.5) / uGrid);
        float gi = floor(c.a * 255.0 + 0.5);
        if (gi > 0.0) {
            vec2 lp = floor((floor(px) - ci * uCell) * uAtlasCell / uCell);
            float a = texture2D(uAtlas, vec2((gi * uAtlasCell.x + lp.x + 0.5) / uAtlasW, (lp.y + 0.5) / uAtlasCell.y)).r;
            col = mix(col, c.rgb, a);
        }
    }

    if (uTint > 0.5) {
        float grey = clamp(dot(col, vec3(0.21, 0.72, 0.07)), 0.0, 1.0);
        vec3 lit = mix(uLit, col * uLit / max(grey, 0.0001), uChroma);
        col = mix(uDark, lit, grey);
    }
    gl_FragColor = vec4(col * uGain, 1.0);
}
";

        readonly IntPtr hdc;
        IntPtr ctx;
        readonly GlApi gl;
        readonly GlProgram grid;
        readonly uint[] tex = new uint[3]; // cells, atlas, light
        int cellsW, cellsH;
        GlyphAtlas atlasNow;
        /// <summary>The picture tube, or null where the driver cannot draw into textures.</summary>
        readonly Crt crt;
        float time;
        public readonly string Description;

        GlRenderer(IntPtr hdc, IntPtr ctx, GlApi gl, GlProgram grid, Crt crt, string description)
        {
            this.hdc = hdc;
            this.ctx = ctx;
            this.gl = gl;
            this.grid = grid;
            this.crt = crt;
            Description = description;
            grid.Use();
            grid.Unit("uCells", 0);
            grid.Unit("uAtlas", 1);
            grid.Unit("uLight", 2);
            GL.glGenTextures(3, tex);
            for (int i = 0; i < 3; i++)
            {
                GL.glBindTexture(GL.TEXTURE_2D, tex[i]);
                int filter = i == 2 ? GL.LINEAR : GL.NEAREST;
                GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, filter);
                GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, filter);
                GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, GL.CLAMP_TO_EDGE);
                GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, GL.CLAMP_TO_EDGE);
            }
            GL.glPixelStorei(GL.UNPACK_ALIGNMENT, 1);
            GL.glPixelStorei(GL.PACK_ALIGNMENT, 1);
            GL.glDisable(GL.DEPTH_TEST);
            GL.glDisable(GL.BLEND);
        }

        /// <summary>Sets up OpenGL on the window's device context, on the calling thread. Returns
        /// null, with the reason, where there is no OpenGL with shaders to be had.</summary>
        public static GlRenderer TryCreate(IntPtr hdc, out string error)
        {
            error = null;
            var pfd = new Native.PIXELFORMATDESCRIPTOR
            {
                nSize = (ushort)Marshal.SizeOf(typeof(Native.PIXELFORMATDESCRIPTOR)),
                nVersion = 1,
                // composited by the desktop, for a window inside another one (the settings panel's preview)
                dwFlags = Native.PFD_DRAW_TO_WINDOW | Native.PFD_SUPPORT_OPENGL | Native.PFD_DOUBLEBUFFER | Native.PFD_SUPPORT_COMPOSITION,
                iPixelType = 0,
                cColorBits = 32,
                iLayerType = 0,
            };
            int pf = Native.ChoosePixelFormat(hdc, ref pfd);
            if (pf == 0) { error = "no pixel format"; return null; }
            var got = new Native.PIXELFORMATDESCRIPTOR();
            Native.DescribePixelFormat(hdc, pf, (uint)Marshal.SizeOf(typeof(Native.PIXELFORMATDESCRIPTOR)), ref got);
            if ((got.dwFlags & Native.PFD_GENERIC_FORMAT) != 0 && (got.dwFlags & Native.PFD_GENERIC_ACCELERATED) == 0)
            {
                error = "only the software OpenGL of Windows";
                return null;
            }
            if (!Native.SetPixelFormat(hdc, pf, ref pfd)) { error = "SetPixelFormat failed"; return null; }
            IntPtr ctx = GL.wglCreateContext(hdc);
            if (ctx == IntPtr.Zero) { error = "wglCreateContext failed"; return null; }
            if (!GL.wglMakeCurrent(hdc, ctx))
            {
                GL.wglDeleteContext(ctx);
                error = "wglMakeCurrent failed";
                return null;
            }
            try
            {
                string version = GL.GetString(GL.VERSION);
                string renderer = GL.GetString(GL.RENDERER);
                var gl = GlApi.Load();
                if (!gl.HasShaders) throw new Exception("OpenGL " + version + " has no shaders");
                var grid = GlProgram.Build(gl, "grid", GridSource);
                Crt crt = null;
                if (!gl.HasFramebuffers)
                {
                    Log.Write("no picture tube: OpenGL " + version + " cannot draw into textures");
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
                // in step with the display where the driver allows it
                GL.Proc<GL.SwapIntervalD>("wglSwapIntervalEXT")?.Invoke(1);
                return new GlRenderer(hdc, ctx, gl, grid, crt, "OpenGL " + version + ", " + renderer);
            }
            catch (Exception e)
            {
                GL.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
                GL.wglDeleteContext(ctx);
                error = e.Message;
                return null;
            }
        }

        /// <summary>Whether the picture tube can be drawn: then the picture goes inside its frame,
        /// at the texture quality, and the tube scales it up.</summary>
        public bool HasTube => crt != null && !crt.Broken;

        /// <summary>What the picture tube did on the last frame, for the log and the command line.</summary>
        public string TubeState => crt == null ? "no picture tube" : crt.State;

        /// <summary>Draws one frame of <paramref name="scene"/>, <paramref name="dt"/> seconds after the one before.
        /// <paramref name="L"/> is the grid in the picture's own pixels: the whole window without the tube, or
        /// <paramref name="picture"/> at the texture quality with it. <paramref name="fade"/> dims the
        /// picture while one animation gives way to the next.</summary>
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
                GL.glBindTexture(GL.TEXTURE_2D, tex[1]);
                GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.LUMINANCE8, atlas.Width, atlas.CellH, 0, GL.LUMINANCE, GL.UNSIGNED_BYTE, atlas.Alpha);
            }
            gl.ActiveTexture(GL.TEXTURE0);
            GL.glBindTexture(GL.TEXTURE_2D, tex[0]);
            bool fresh = cols != cellsW || rows != cellsH;
            if (fresh) GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, cols, rows, 0, GL.RGBA, GL.UNSIGNED_BYTE, scene.Cells);
            else GL.glTexSubImage2D(GL.TEXTURE_2D, 0, 0, 0, cols, rows, GL.RGBA, GL.UNSIGNED_BYTE, scene.Cells);
            gl.ActiveTexture(GL.TEXTURE0 + 1);
            GL.glBindTexture(GL.TEXTURE_2D, tex[1]);
            gl.ActiveTexture(GL.TEXTURE0 + 2);
            GL.glBindTexture(GL.TEXTURE_2D, tex[2]);
            if (fresh) GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, cols, rows, 0, GL.RGBA, GL.UNSIGNED_BYTE, scene.Light);
            else GL.glTexSubImage2D(GL.TEXTURE_2D, 0, 0, 0, cols, rows, GL.RGBA, GL.UNSIGNED_BYTE, scene.Light);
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
                if (gl.HasFramebuffers) gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
                GL.glViewport(0, 0, L.Width, L.Height);
            }
            GL.FullQuad();

            if (tube) crt.Finish(look, L, atlas, winW, winH, picture, time, dt, fade);
        }

        byte[] readBytes = new byte[0];

        /// <summary>The frame just drawn, before it is shown: 0xAARRGGBB, rows top to bottom; into
        /// <paramref name="pixels"/> if it is the right size.</summary>
        public int[] ReadBack(int w, int h, int[] pixels = null)
        {
            if (readBytes.Length != w * h * 4) readBytes = new byte[w * h * 4];
            var bytes = readBytes;
            GL.glFinish();
            GL.glReadBuffer(GL.BACK);
            GL.glReadPixels(0, 0, w, h, GL.BGRA, GL.UNSIGNED_BYTE, bytes);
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
            if (gl.HasFramebuffers) gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
            GL.glViewport(0, 0, w, h);
            GL.glClearColor(0, 0, 0, 1);
            GL.glClear(GL.COLOR_BUFFER_BIT);
        }

        public void Present() => Native.SwapBuffers(hdc);

        public void Dispose()
        {
            if (ctx == IntPtr.Zero) return;
            crt?.Dispose();
            GL.glDeleteTextures(3, tex);
            GL.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            GL.wglDeleteContext(ctx);
            ctx = IntPtr.Zero;
        }
    }
}
