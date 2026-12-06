// The OpenGL that every pass needs: entry points, shader programs and textures to
// draw into. OpenGL 2.1 and GLSL 1.20, so that it runs on about any graphics driver.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;
namespace AsciiSS
{
    static class GL
    {
        const string Lib = "opengl32.dll";

        public const uint TEXTURE_2D = 0x0DE1, TEXTURE_MIN_FILTER = 0x2801, TEXTURE_MAG_FILTER = 0x2800;
        public const uint TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803;
        public const int NEAREST = 0x2600, LINEAR = 0x2601, CLAMP_TO_EDGE = 0x812F;
        public const uint RGBA = 0x1908, RGBA8 = 0x8058, RGBA16F = 0x881A, LUMINANCE = 0x1909, LUMINANCE8 = 0x8040, BGRA = 0x80E1;
        public const uint UNSIGNED_BYTE = 0x1401, UNPACK_ALIGNMENT = 0x0CF5, PACK_ALIGNMENT = 0x0D05;
        public const uint QUADS = 0x0007, COLOR_BUFFER_BIT = 0x4000, DEPTH_TEST = 0x0B71, BLEND = 0x0BE2, BACK = 0x0405;
        public const uint VENDOR = 0x1F00, RENDERER = 0x1F01, VERSION = 0x1F02;
        public const uint FRAGMENT_SHADER = 0x8B30, VERTEX_SHADER = 0x8B31;
        public const uint COMPILE_STATUS = 0x8B81, LINK_STATUS = 0x8B82, INFO_LOG_LENGTH = 0x8B84;
        public const uint TEXTURE0 = 0x84C0;
        public const uint FRAMEBUFFER = 0x8D40, COLOR_ATTACHMENT0 = 0x8CE0, FRAMEBUFFER_COMPLETE = 0x8CD5;

        [DllImport(Lib)] public static extern void glViewport(int x, int y, int w, int h);
        [DllImport(Lib)] public static extern void glClearColor(float r, float g, float b, float a);
        [DllImport(Lib)] public static extern void glClear(uint mask);
        [DllImport(Lib)] public static extern void glGenTextures(int n, uint[] textures);
        [DllImport(Lib)] public static extern void glDeleteTextures(int n, uint[] textures);
        [DllImport(Lib)] public static extern void glBindTexture(uint target, uint texture);
        [DllImport(Lib)] public static extern void glTexParameteri(uint target, uint pname, int param);
        [DllImport(Lib)] public static extern void glTexImage2D(uint target, int level, int internalFormat, int w, int h, int border, uint format, uint type, byte[] pixels);
        [DllImport(Lib, EntryPoint = "glTexImage2D")]
        public static extern void glTexImage2DEmpty(uint target, int level, int internalFormat, int w, int h, int border, uint format, uint type, IntPtr pixels);
        [DllImport(Lib)] public static extern void glTexSubImage2D(uint target, int level, int x, int y, int w, int h, uint format, uint type, byte[] pixels);
        [DllImport(Lib)] public static extern void glPixelStorei(uint pname, int param);
        [DllImport(Lib)] public static extern void glDisable(uint cap);
        [DllImport(Lib)] public static extern void glBegin(uint mode);
        [DllImport(Lib)] public static extern void glEnd();
        [DllImport(Lib)] public static extern void glVertex2f(float x, float y);
        [DllImport(Lib)] public static extern void glReadBuffer(uint mode);
        [DllImport(Lib)] public static extern void glReadPixels(int x, int y, int w, int h, uint format, uint type, byte[] pixels);
        [DllImport(Lib)] public static extern void glFinish();
        [DllImport(Lib)] public static extern uint glGetError();
        [DllImport(Lib)] public static extern IntPtr glGetString(uint name);

        [DllImport(Lib)] public static extern IntPtr wglCreateContext(IntPtr hdc);
        [DllImport(Lib)] public static extern bool wglMakeCurrent(IntPtr hdc, IntPtr hglrc);
        [DllImport(Lib)] public static extern bool wglDeleteContext(IntPtr hglrc);
        [DllImport(Lib, CharSet = CharSet.Ansi)] public static extern IntPtr wglGetProcAddress(string name);

        public static string GetString(uint name)
        {
            IntPtr p = glGetString(name);
            return p == IntPtr.Zero ? "" : Marshal.PtrToStringAnsi(p);
        }

        /// <summary>A quad over the whole of the current viewport.</summary>
        public static void FullQuad()
        {
            glBegin(QUADS);
            glVertex2f(-1, -1);
            glVertex2f(1, -1);
            glVertex2f(1, 1);
            glVertex2f(-1, 1);
            glEnd();
        }

        /// <summary>Drops any error left over, so that the next <see cref="glGetError"/> is about what follows.</summary>
        public static void ClearErrors()
        {
            for (int i = 0; i < 16 && glGetError() != 0; i++) { }
        }

        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate uint CreateShaderD(uint type);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate void ShaderSourceD(uint shader, int count, [MarshalAs(UnmanagedType.LPArray, ArraySubType = UnmanagedType.LPStr)] string[] src, int[] lengths);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void CompileShaderD(uint shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void GetivD(uint obj, uint pname, out int param);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public delegate void GetInfoLogD(uint obj, int max, out int length, StringBuilder log);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate uint CreateProgramD();
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void AttachShaderD(uint program, uint shader);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void UintD(uint value);
        [UnmanagedFunctionPointer(CallingConvention.StdCall, CharSet = CharSet.Ansi)]
        public delegate int GetUniformLocationD(uint program, string name);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void Uniform1iD(int loc, int v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void Uniform1fD(int loc, float v);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void Uniform2fD(int loc, float a, float b);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void Uniform3fD(int loc, float a, float b, float c);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void Uniform4fD(int loc, float a, float b, float c, float d);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate int SwapIntervalD(int interval);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void NamesD(int n, uint[] names);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate void BindFramebufferD(uint target, uint framebuffer);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        public delegate void FramebufferTexture2DD(uint target, uint attachment, uint textarget, uint texture, int level);
        [UnmanagedFunctionPointer(CallingConvention.StdCall)] public delegate uint CheckFramebufferStatusD(uint target);

        public static T Proc<T>(string name) where T : class
        {
            IntPtr p = wglGetProcAddress(name);
            long v = p.ToInt64();
            if (v == 0 || v == 1 || v == 2 || v == 3 || v == -1) return null;
            return Marshal.GetDelegateForFunctionPointer(p, typeof(T)) as T;
        }
    }

    /// <summary>The entry points past OpenGL 1.1, which Windows hands out per context.</summary>
    sealed class GlApi
    {
        public GL.CreateShaderD CreateShader;
        public GL.ShaderSourceD ShaderSource;
        public GL.CompileShaderD CompileShader;
        public GL.GetivD GetShaderiv, GetProgramiv;
        public GL.GetInfoLogD GetShaderInfoLog, GetProgramInfoLog;
        public GL.CreateProgramD CreateProgram;
        public GL.AttachShaderD AttachShader;
        public GL.UintD LinkProgram, UseProgram, ActiveTexture;
        public GL.GetUniformLocationD GetUniformLocation;
        public GL.Uniform1iD Uniform1i;
        public GL.Uniform1fD Uniform1f;
        public GL.Uniform2fD Uniform2f;
        public GL.Uniform3fD Uniform3f;
        public GL.Uniform4fD Uniform4f;

        // drawing into textures: OpenGL 3.0, or the older extension
        public GL.NamesD GenFramebuffers, DeleteFramebuffers;
        public GL.BindFramebufferD BindFramebuffer;
        public GL.FramebufferTexture2DD FramebufferTexture2D;
        public GL.CheckFramebufferStatusD CheckFramebufferStatus;

        public bool HasShaders =>
            CreateShader != null && ShaderSource != null && CompileShader != null && GetShaderiv != null
            && GetShaderInfoLog != null && CreateProgram != null && AttachShader != null && LinkProgram != null
            && GetProgramiv != null && GetProgramInfoLog != null && UseProgram != null && GetUniformLocation != null
            && Uniform1i != null && Uniform1f != null && Uniform2f != null && Uniform3f != null && Uniform4f != null && ActiveTexture != null;

        public bool HasFramebuffers =>
            GenFramebuffers != null && DeleteFramebuffers != null && BindFramebuffer != null
            && FramebufferTexture2D != null && CheckFramebufferStatus != null;

        /// <summary>Looks up the entry points of the context that is current on this thread.</summary>
        public static GlApi Load()
        {
            var a = new GlApi
            {
                CreateShader = GL.Proc<GL.CreateShaderD>("glCreateShader"),
                ShaderSource = GL.Proc<GL.ShaderSourceD>("glShaderSource"),
                CompileShader = GL.Proc<GL.CompileShaderD>("glCompileShader"),
                GetShaderiv = GL.Proc<GL.GetivD>("glGetShaderiv"),
                GetShaderInfoLog = GL.Proc<GL.GetInfoLogD>("glGetShaderInfoLog"),
                CreateProgram = GL.Proc<GL.CreateProgramD>("glCreateProgram"),
                AttachShader = GL.Proc<GL.AttachShaderD>("glAttachShader"),
                LinkProgram = GL.Proc<GL.UintD>("glLinkProgram"),
                GetProgramiv = GL.Proc<GL.GetivD>("glGetProgramiv"),
                GetProgramInfoLog = GL.Proc<GL.GetInfoLogD>("glGetProgramInfoLog"),
                UseProgram = GL.Proc<GL.UintD>("glUseProgram"),
                GetUniformLocation = GL.Proc<GL.GetUniformLocationD>("glGetUniformLocation"),
                Uniform1i = GL.Proc<GL.Uniform1iD>("glUniform1i"),
                Uniform1f = GL.Proc<GL.Uniform1fD>("glUniform1f"),
                Uniform2f = GL.Proc<GL.Uniform2fD>("glUniform2f"),
                Uniform3f = GL.Proc<GL.Uniform3fD>("glUniform3f"),
                Uniform4f = GL.Proc<GL.Uniform4fD>("glUniform4f"),
                ActiveTexture = GL.Proc<GL.UintD>("glActiveTexture"),
            };
            // all from one family, the core one where there is one
            foreach (string suffix in new[] { "", "EXT" })
            {
                a.GenFramebuffers = GL.Proc<GL.NamesD>("glGenFramebuffers" + suffix);
                a.DeleteFramebuffers = GL.Proc<GL.NamesD>("glDeleteFramebuffers" + suffix);
                a.BindFramebuffer = GL.Proc<GL.BindFramebufferD>("glBindFramebuffer" + suffix);
                a.FramebufferTexture2D = GL.Proc<GL.FramebufferTexture2DD>("glFramebufferTexture2D" + suffix);
                a.CheckFramebufferStatus = GL.Proc<GL.CheckFramebufferStatusD>("glCheckFramebufferStatus" + suffix);
                if (a.HasFramebuffers) break;
            }
            return a;
        }
    }

    /// <summary>A vertex and a fragment shader linked together, with its uniforms looked up by name.</summary>
    sealed class GlProgram
    {
        /// <summary>Every pass draws one quad over its whole target, given in clip space.</summary>
        const string VertexSource = "#version 120\nvoid main() { gl_Position = gl_Vertex; }\n";

        readonly GlApi gl;
        readonly uint id;
        readonly Dictionary<string, int> where = new Dictionary<string, int>();

        GlProgram(GlApi gl, uint id)
        {
            this.gl = gl;
            this.id = id;
        }

        public static GlProgram Build(GlApi gl, string name, string fragmentSource)
        {
            uint Compile(uint type, string src)
            {
                uint s = gl.CreateShader(type);
                gl.ShaderSource(s, 1, new[] { src }, null);
                gl.CompileShader(s);
                gl.GetShaderiv(s, GL.COMPILE_STATUS, out int ok);
                if (ok == 0)
                {
                    var log = new StringBuilder(4096);
                    gl.GetShaderInfoLog(s, log.Capacity, out _, log);
                    throw new Exception(name + " shader: " + log);
                }
                return s;
            }
            uint vs = Compile(GL.VERTEX_SHADER, VertexSource);
            uint fs = Compile(GL.FRAGMENT_SHADER, fragmentSource);
            uint prog = gl.CreateProgram();
            gl.AttachShader(prog, vs);
            gl.AttachShader(prog, fs);
            gl.LinkProgram(prog);
            gl.GetProgramiv(prog, GL.LINK_STATUS, out int linked);
            if (linked == 0)
            {
                var log = new StringBuilder(4096);
                gl.GetProgramInfoLog(prog, log.Capacity, out _, log);
                throw new Exception(name + " link: " + log);
            }
            return new GlProgram(gl, prog);
        }

        int At(string name)
        {
            if (!where.TryGetValue(name, out int loc)) where[name] = loc = gl.GetUniformLocation(id, name);
            return loc;
        }

        public GlProgram Use()
        {
            gl.UseProgram(id);
            return this;
        }

        public void Set(string name, float v) => gl.Uniform1f(At(name), v);
        public void Set(string name, float a, float b) => gl.Uniform2f(At(name), a, b);
        public void Set(string name, float a, float b, float c, float d) => gl.Uniform4f(At(name), a, b, c, d);
        public void Set(string name, Rgb c) => gl.Uniform3f(At(name), c.R, c.G, c.B);
        /// <summary>Which texture unit a sampler reads.</summary>
        public void Unit(string name, int unit) => gl.Uniform1i(At(name), unit);
    }

    /// <summary>A texture that passes draw into, filtered linearly and clamped at the edges.</summary>
    sealed class GlTarget
    {
        public readonly uint Texture, Framebuffer;
        public readonly int Width, Height;

        GlTarget(uint texture, uint framebuffer, int w, int h)
        {
            Texture = texture;
            Framebuffer = framebuffer;
            Width = w;
            Height = h;
        }

        /// <summary>Null where the driver cannot draw into a texture of this format.</summary>
        public static GlTarget Make(GlApi gl, int w, int h, uint format)
        {
            var t = new uint[1];
            var f = new uint[1];
            GL.ClearErrors();
            GL.glGenTextures(1, t);
            GL.glBindTexture(GL.TEXTURE_2D, t[0]);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, GL.LINEAR);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, GL.LINEAR);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, GL.CLAMP_TO_EDGE);
            GL.glTexParameteri(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, GL.CLAMP_TO_EDGE);
            GL.glTexImage2DEmpty(GL.TEXTURE_2D, 0, (int)format, w, h, 0, GL.RGBA, GL.UNSIGNED_BYTE, IntPtr.Zero);
            bool ok = GL.glGetError() == 0;
            if (ok)
            {
                gl.GenFramebuffers(1, f);
                gl.BindFramebuffer(GL.FRAMEBUFFER, f[0]);
                gl.FramebufferTexture2D(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, t[0], 0);
                ok = gl.CheckFramebufferStatus(GL.FRAMEBUFFER) == GL.FRAMEBUFFER_COMPLETE && GL.glGetError() == 0;
            }
            if (!ok)
            {
                gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
                if (f[0] != 0) gl.DeleteFramebuffers(1, f);
                GL.glDeleteTextures(1, t);
                GL.ClearErrors();
                return null;
            }
            // black to begin with, rather than whatever was in the memory
            GL.glViewport(0, 0, w, h);
            GL.glClearColor(0, 0, 0, 1);
            GL.glClear(GL.COLOR_BUFFER_BIT);
            gl.BindFramebuffer(GL.FRAMEBUFFER, 0);
            return new GlTarget(t[0], f[0], w, h);
        }

        /// <summary>Draw into this from now on.</summary>
        public void Bind(GlApi gl)
        {
            gl.BindFramebuffer(GL.FRAMEBUFFER, Framebuffer);
            GL.glViewport(0, 0, Width, Height);
        }

        public void Free(GlApi gl)
        {
            gl.DeleteFramebuffers(1, new[] { Framebuffer });
            GL.glDeleteTextures(1, new[] { Texture });
        }
    }
}
