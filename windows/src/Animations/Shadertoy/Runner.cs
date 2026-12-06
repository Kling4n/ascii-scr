// Runs a Shadertoy shader with OpenGL: each pass compiled with the uniforms Shadertoy
// gives it (iResolution, iTime, iFrame, iChannel0 to 3 ...), the buffers drawn into
// float textures in Shadertoy's order (A, B, C, D, then Image), each reading the
// others as they stand at that moment, and the Image pass read back for the
// characters. The OpenGL is the screen saver's own where it draws with OpenGL, or a
// hidden context of the scene's own where it draws on the CPU.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace AsciiSS.Shadertoy
{
    /// <summary>The entry points a shader needs beyond those of the picture tube.</summary>
    sealed class Ext
    {
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void UniformFvD(int loc, int count, float[] v);

        public UniformFvD Uniform1fv, Uniform3fv;
        public GL.UintD GenerateMipmap, DeleteProgram, DeleteShader;

        public bool Complete => Uniform1fv != null && Uniform3fv != null && GenerateMipmap != null && DeleteProgram != null && DeleteShader != null;

        public static Ext Load() => new Ext
        {
            Uniform1fv = GL.Proc<UniformFvD>("glUniform1fv"),
            Uniform3fv = GL.Proc<UniformFvD>("glUniform3fv"),
            GenerateMipmap = GL.Proc<GL.UintD>("glGenerateMipmap") ?? GL.Proc<GL.UintD>("glGenerateMipmapEXT"),
            DeleteProgram = GL.Proc<GL.UintD>("glDeleteProgram"),
            DeleteShader = GL.Proc<GL.UintD>("glDeleteShader"),
        };
    }

    /// <summary>OpenGL for a shader scene on the calling thread: the context already current there,
    /// or a hidden one of its own.</summary>
    sealed class Gpu : IDisposable
    {
        [DllImport("opengl32.dll")] static extern IntPtr wglGetCurrentContext();
        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        static extern IntPtr CreateWindowEx(int exStyle, string cls, string name, int style, int x, int y, int w, int h,
                                            IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr hwnd);

        readonly IntPtr wnd, dc, ctx;
        public readonly GlApi Api;
        public readonly Ext X;
        public readonly string Version;

        Gpu(IntPtr wnd, IntPtr dc, IntPtr ctx)
        {
            this.wnd = wnd;
            this.dc = dc;
            this.ctx = ctx;
            Api = GlApi.Load();
            X = Ext.Load();
            Version = GL.GetString(GL.VERSION) + ", " + GL.GetString(GL.RENDERER);
        }

        public static Gpu Get(out string error)
        {
            error = null;
            Gpu g;
            if (wglGetCurrentContext() != IntPtr.Zero)
            {
                g = new Gpu(IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            }
            else
            {
                IntPtr wnd = CreateWindowEx(0, "STATIC", "AsciiSS shader", Native.WS_POPUP, 0, 0, 16, 16, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
                if (wnd == IntPtr.Zero)
                {
                    error = "no window for OpenGL";
                    return null;
                }
                IntPtr dc = Native.GetDC(wnd);
                var pfd = new Native.PIXELFORMATDESCRIPTOR
                {
                    nSize = (ushort)Marshal.SizeOf(typeof(Native.PIXELFORMATDESCRIPTOR)),
                    nVersion = 1,
                    dwFlags = Native.PFD_DRAW_TO_WINDOW | Native.PFD_SUPPORT_OPENGL | Native.PFD_DOUBLEBUFFER,
                    cColorBits = 32,
                };
                int pf = Native.ChoosePixelFormat(dc, ref pfd);
                var got = new Native.PIXELFORMATDESCRIPTOR();
                if (pf != 0) Native.DescribePixelFormat(dc, pf, (uint)Marshal.SizeOf(typeof(Native.PIXELFORMATDESCRIPTOR)), ref got);
                IntPtr ctx = IntPtr.Zero;
                if (pf == 0 || ((got.dwFlags & Native.PFD_GENERIC_FORMAT) != 0 && (got.dwFlags & Native.PFD_GENERIC_ACCELERATED) == 0)
                    || !Native.SetPixelFormat(dc, pf, ref pfd) || (ctx = GL.wglCreateContext(dc)) == IntPtr.Zero || !GL.wglMakeCurrent(dc, ctx))
                {
                    if (ctx != IntPtr.Zero) GL.wglDeleteContext(ctx);
                    Native.ReleaseDC(wnd, dc);
                    DestroyWindow(wnd);
                    error = "no OpenGL from the graphics card";
                    return null;
                }
                g = new Gpu(wnd, dc, ctx);
            }
            if (!g.Api.HasShaders || !g.Api.HasFramebuffers || !g.X.Complete)
            {
                error = "OpenGL " + g.Version + " is too old for shaders";
                g.Dispose();
                return null;
            }
            return g;
        }

        public void Dispose()
        {
            if (ctx == IntPtr.Zero) return;
            GL.wglMakeCurrent(IntPtr.Zero, IntPtr.Zero);
            GL.wglDeleteContext(ctx);
            Native.ReleaseDC(wnd, dc);
            DestroyWindow(wnd);
        }
    }

    /// <summary>A shader that would not compile, with what the driver said.</summary>
    sealed class ShaderError : Exception
    {
        public ShaderError(string message) : base(message) { }
    }

    sealed class Runner : IDisposable
    {
        const uint FLOAT = 0x1406, RGBA32F = 0x8814, REPEAT = 0x2901, LINEAR_MIPMAP_LINEAR = 0x2703;
        const string Vertex = "#version 330 compatibility\nvoid main() { gl_Position = gl_Vertex; }\n";

        sealed class Prog
        {
            public Pass Pass;
            public uint Id;
            public readonly Dictionary<string, int> Where = new Dictionary<string, int>();
        }

        /// <summary>A buffer: two textures, one read while the other is drawn.</summary>
        sealed class Buffer
        {
            public readonly GlTarget[] T = new GlTarget[2];
            public int Front;
            public bool Mipmaps;
            public GlTarget Current => T[Front];
        }

        sealed class Texture
        {
            public uint Id;
            public int W, H;
        }

        readonly Gpu gpu;
        GlApi gl => gpu.Api;
        public readonly int W, H;
        readonly List<Prog> passes = new List<Prog>();
        readonly Dictionary<string, Buffer> buffers = new Dictionary<string, Buffer>(StringComparer.Ordinal);
        readonly Dictionary<string, Texture> textures = new Dictionary<string, Texture>(StringComparer.Ordinal);
        GlTarget image;
        Texture black;
        byte[] pixels;
        int frame;
        float time;
        readonly float[] channelTime = new float[4], channelRes = new float[12];

        Runner(Gpu gpu, int w, int h)
        {
            this.gpu = gpu;
            W = w;
            H = h;
        }

        public static Runner Build(Gpu gpu, Shader s, int w, int h)
        {
            var r = new Runner(gpu, w, h);
            try
            {
                r.Setup(s);
            }
            catch
            {
                r.Dispose();
                throw;
            }
            finally
            {
                r.gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
                r.gl.UseProgram(0);
                r.gl.ActiveTexture(GL.TEXTURE0);
            }
            return r;
        }

        void Setup(Shader s)
        {
            string common = s.Common;
            var order = s.Buffers.Concat(new[] { s.Image }).ToList();
            foreach (var pass in order)
            {
                var p = new Prog { Pass = pass, Id = Compile(pass, common, pass.Kind == "buffer" ? "Buffer " + pass.Target : "Image") };
                passes.Add(p);
            }
            // buffers drawn or read, with mipmaps where something reads them that way
            var letters = order.Where(p => p.Kind == "buffer").Select(p => p.Target)
                .Concat(order.SelectMany(p => p.Inputs).Where(i => i.Type == "buffer").Select(i => i.Source))
                .Distinct().ToList();
            foreach (string l in letters)
            {
                var b = new Buffer { Mipmaps = order.SelectMany(p => p.Inputs).Any(i => i.Type == "buffer" && i.Source == l && i.Filter == "mipmap") };
                for (int k = 0; k < 2; k++)
                {
                    b.T[k] = GlTarget.Make(gl, W, H, RGBA32F) ?? GlTarget.Make(gl, W, H, GL.RGBA16F)
                        ?? throw new ShaderError("Grafikkortet kan inte rita i flyttalstexturer, som buffertarna behöver.");
                    b.T[k].Bind(gl);
                    GL.glClearColor(0, 0, 0, 0);
                    GL.glClear(GL.COLOR_BUFFER_BIT);
                }
                buffers[l] = b;
            }
            image = GlTarget.Make(gl, W, H, GL.RGBA8) ?? throw new ShaderError("Grafikkortet kan inte rita i en textur.");
            pixels = new byte[W * H * 4];
            black = Upload(1, 1, new byte[] { 0, 0, 0, 255 }, false);
        }

        // ---------------------------------------------------------------- compiling

        static string Sampler(Pass pass, int ch)
        {
            var i = pass.Inputs.FirstOrDefault(x => x.Channel == ch);
            if (i == null) return "sampler2D";
            switch (i.Type)
            {
                case "cubemap": return "samplerCube";
                case "volume": return "sampler3D";
                default: return "sampler2D";
            }
        }

        uint Compile(Pass pass, string common, string name)
        {
            var src = new StringBuilder();
            src.Append("#version 330 compatibility\n#define HW_PERFORMANCE 1\nprecision highp float;\nprecision highp int;\n");
            src.Append("uniform vec3 iResolution;\nuniform float iTime;\nuniform float iTimeDelta;\nuniform float iFrameRate;\nuniform int iFrame;\n");
            src.Append("uniform float iChannelTime[4];\nuniform vec3 iChannelResolution[4];\nuniform vec4 iMouse;\nuniform vec4 iDate;\nuniform float iSampleRate;\n");
            for (int c = 0; c < 4; c++) src.Append("uniform " + Sampler(pass, c) + " iChannel" + c + ";\n");
            src.Append("out vec4 asciiss_out;\n");
            if (common.Length > 0) src.Append("#line 1 1\n").Append(common).Append('\n');
            src.Append("#line 1 2\n").Append(pass.Code).Append('\n');
            src.Append("#line 1 3\nvoid main() { vec4 c = vec4(0.0, 0.0, 0.0, 1.0); mainImage(c, gl_FragCoord.xy); asciiss_out = c; }\n");

            uint Stage(uint type, string code, string what)
            {
                uint sh = gl.CreateShader(type);
                gl.ShaderSource(sh, 1, new[] { code }, null);
                gl.CompileShader(sh);
                gl.GetShaderiv(sh, GL.COMPILE_STATUS, out int ok);
                if (ok != 0) return sh;
                var log = new StringBuilder(16384);
                gl.GetShaderInfoLog(sh, log.Capacity, out _, log);
                gpu.X.DeleteShader(sh);
                throw new ShaderError(what + ":\n" + Tidy(log.ToString()));
            }
            uint vs = Stage(GL.VERTEX_SHADER, Vertex, "Hörnshadern");
            uint fs = Stage(GL.FRAGMENT_SHADER, src.ToString(), name);
            uint prog = gl.CreateProgram();
            gl.AttachShader(prog, vs);
            gl.AttachShader(prog, fs);
            gl.LinkProgram(prog);
            gpu.X.DeleteShader(vs);
            gpu.X.DeleteShader(fs);
            gl.GetProgramiv(prog, GL.LINK_STATUS, out int linked);
            if (linked == 0)
            {
                var log = new StringBuilder(16384);
                gl.GetProgramInfoLog(prog, log.Capacity, out _, log);
                gpu.X.DeleteProgram(prog);
                throw new ShaderError(name + " gick inte att länka:\n" + Tidy(log.ToString()));
            }
            return prog;
        }

        /// <summary>The driver's messages, with the source strings named: 1 is Common, 2 the pass's own code.</summary>
        static string Tidy(string log)
        {
            // AMD writes "ERROR: 2:15: ...", NVIDIA "2(15) : error ..."
            var lines = log.Replace("\r", "").Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0).Take(12)
                .Select(l => System.Text.RegularExpressions.Regex.Replace(l, @"\b([0-3])[:(](\d+)\)?",
                    m => (m.Groups[1].Value == "1" ? "Common, rad " : "rad ") + m.Groups[2].Value));
            return string.Join("\n", lines);
        }

        int At(Prog p, string name)
        {
            if (!p.Where.TryGetValue(name, out int loc)) p.Where[name] = loc = gl.GetUniformLocation(p.Id, name);
            return loc;
        }

        // ---------------------------------------------------------------- textures

        Texture Upload(int w, int h, byte[] rgba, bool mipmaps)
        {
            var ids = new uint[1];
            GL.glGenTextures(1, ids);
            GL.glBindTexture(GL.TEXTURE_2D, ids[0]);
            GL.glTexImage2D(GL.TEXTURE_2D, 0, (int)GL.RGBA8, w, h, 0, GL.RGBA, GL.UNSIGNED_BYTE, rgba);
            if (mipmaps) gpu.X.GenerateMipmap(GL.TEXTURE_2D);
            return new Texture { Id = ids[0], W = w, H = h };
        }

        /// <summary>Noise in all four channels, the same every time for the same name: in place of
        /// Shadertoy's noise textures, and of any texture that is not in the library.</summary>
        static byte[] Noise(int size, string name)
        {
            var bytes = new byte[size * size * 4];
            ulong s = 1469598103934665603UL;
            foreach (char c in name) s = (s ^ c) * 1099511628211UL;
            for (int i = 0; i < bytes.Length; i++)
            {
                // splitmix64
                s += 0x9E3779B97F4A7C15UL;
                ulong z = s;
                z = (z ^ (z >> 30)) * 0xBF58476D1CE4E5B9UL;
                z = (z ^ (z >> 27)) * 0x94D049BB133111EBUL;
                bytes[i] = (byte)((z ^ (z >> 31)) >> 56);
            }
            return bytes;
        }

        Texture TextureFor(Input i)
        {
            string key = i.Source + (i.Flip ? "|flip" : "");
            if (textures.TryGetValue(key, out Texture t)) return t;
            string file = Library.MediaFile(i.Source);
            if (file != null)
            {
                try
                {
                    using (var bmp = new Bitmap(file))
                    {
                        int w = bmp.Width, h = bmp.Height;
                        var data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                        var row = new byte[w * 4];
                        var rgba = new byte[w * h * 4];
                        try
                        {
                            for (int y = 0; y < h; y++)
                            {
                                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, row.Length);
                                // OpenGL's first row is the bottom of the picture as Shadertoy samples it, with vflip
                                int o = (i.Flip ? h - 1 - y : y) * w * 4;
                                for (int x = 0; x < w; x++)
                                {
                                    rgba[o + x * 4] = row[x * 4 + 2];
                                    rgba[o + x * 4 + 1] = row[x * 4 + 1];
                                    rgba[o + x * 4 + 2] = row[x * 4];
                                    rgba[o + x * 4 + 3] = row[x * 4 + 3];
                                }
                            }
                        }
                        finally
                        {
                            bmp.UnlockBits(data);
                        }
                        t = Upload(w, h, rgba, true);
                    }
                }
                catch (Exception e)
                {
                    Log.Write("shader texture " + file + ": " + e.Message);
                }
            }
            if (t == null) t = Upload(256, 256, Noise(256, i.Source), true);
            textures[key] = t;
            return t;
        }

        void Sample(Input i, bool mipmaps)
        {
            int min = i.Filter == "nearest" ? GL.NEAREST : i.Filter == "mipmap" && mipmaps ? (int)LINEAR_MIPMAP_LINEAR : GL.LINEAR;
            int mag = i.Filter == "nearest" ? GL.NEAREST : GL.LINEAR;
            int wrap = i.Wrap == "repeat" ? (int)REPEAT : GL.CLAMP_TO_EDGE;
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, min);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, mag);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, wrap);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, wrap);
        }

        // ---------------------------------------------------------------- drawing

        /// <summary>Draws a frame at <paramref name="t"/> seconds, <paramref name="dt"/> after the last, and
        /// returns the Image pass: RGBA, rows from the bottom.</summary>
        public byte[] Draw(float t, float dt)
        {
            time = t;
            var now = DateTime.Now;
            float date = (float)now.TimeOfDay.TotalSeconds;
            try
            {
                foreach (var p in passes)
                {
                    GlTarget target;
                    Buffer writing = null;
                    if (p.Pass.Kind == "buffer")
                    {
                        writing = buffers[p.Pass.Target];
                        target = writing.T[1 - writing.Front];
                    }
                    else target = image;
                    target.Bind(gl);
                    gl.UseProgram(p.Id);

                    for (int c = 0; c < 4; c++)
                    {
                        gl.ActiveTexture(GL.TEXTURE0 + (uint)c);
                        var input = p.Pass.Inputs.FirstOrDefault(x => x.Channel == c);
                        int w = 0, h = 0;
                        if (input == null || input.Type == "cubemap" || input.Type == "volume")
                        {
                            GL.glBindTexture(GL.TEXTURE_2D, black.Id);
                        }
                        else if (input.Type == "buffer" && buffers.TryGetValue(input.Source, out Buffer b))
                        {
                            GL.glBindTexture(GL.TEXTURE_2D, b.Current.Texture);
                            Sample(input, b.Mipmaps);
                            w = W;
                            h = H;
                        }
                        else if (input.Type == "texture")
                        {
                            var tex = TextureFor(input);
                            GL.glBindTexture(GL.TEXTURE_2D, tex.Id);
                            Sample(input, true);
                            w = tex.W;
                            h = tex.H;
                        }
                        else
                        {
                            // the keyboard, sound, a camera: nothing here
                            GL.glBindTexture(GL.TEXTURE_2D, black.Id);
                        }
                        gl.Uniform1i(At(p, "iChannel" + c), c);
                        channelRes[c * 3] = w;
                        channelRes[c * 3 + 1] = h;
                        channelRes[c * 3 + 2] = 1;
                        channelTime[c] = t;
                    }

                    gl.Uniform3f(At(p, "iResolution"), W, H, 1);
                    gl.Uniform1f(At(p, "iTime"), t);
                    gl.Uniform1f(At(p, "iTimeDelta"), dt);
                    gl.Uniform1f(At(p, "iFrameRate"), dt > 0 ? 1 / dt : 30);
                    gl.Uniform1i(At(p, "iFrame"), frame);
                    gl.Uniform4f(At(p, "iMouse"), 0, 0, 0, 0);
                    gl.Uniform4f(At(p, "iDate"), now.Year, now.Month - 1, now.Day, date);
                    gl.Uniform1f(At(p, "iSampleRate"), 44100);
                    int loc = At(p, "iChannelTime");
                    if (loc >= 0) gpu.X.Uniform1fv(loc, 4, channelTime);
                    loc = At(p, "iChannelResolution");
                    if (loc >= 0) gpu.X.Uniform3fv(loc, 4, channelRes);
                    GL.FullQuad();

                    if (writing != null)
                    {
                        writing.Front = 1 - writing.Front;
                        if (writing.Mipmaps)
                        {
                            gl.ActiveTexture(GL.TEXTURE0);
                            GL.glBindTexture(GL.TEXTURE_2D, writing.Current.Texture);
                            gpu.X.GenerateMipmap(GL.TEXTURE_2D);
                        }
                    }
                }
                image.Bind(gl);
                GL.glReadPixels(0, 0, W, H, GL.RGBA, GL.UNSIGNED_BYTE, pixels);
                frame++;
                return pixels;
            }
            finally
            {
                gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
                gl.UseProgram(0);
                gl.ActiveTexture(GL.TEXTURE0);
            }
        }

        public void Dispose()
        {
            foreach (var p in passes) gpu.X.DeleteProgram(p.Id);
            passes.Clear();
            foreach (var b in buffers.Values)
            {
                foreach (var t in b.T) t?.Free(gl);
            }
            buffers.Clear();
            image?.Free(gl);
            image = null;
            var ids = textures.Values.Select(t => t.Id).Concat(black != null ? new[] { black.Id } : new uint[0]).ToArray();
            if (ids.Length > 0) GL.glDeleteTextures(ids.Length, ids);
            textures.Clear();
            black = null;
        }
    }
}
