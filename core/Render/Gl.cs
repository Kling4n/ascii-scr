// The OpenGL that every pass needs: entry points, shader programs and textures to
// draw into. Every entry point is looked up through the platform's loader (wgl, GLX
// or the OpenGL framework), so the same code runs on Windows, Linux and macOS. It
// draws in two kinds of context: a core profile of OpenGL 3.3 or later (macOS and
// Linux), and the old kind with OpenGL 2.1 and GLSL 1.20 that Windows gives, so that
// it runs on about any graphics driver there.
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Text;

namespace AsciiSS
{
    public static class GL
    {
        public const uint TEXTURE_2D = 0x0DE1, TEXTURE_MIN_FILTER = 0x2801, TEXTURE_MAG_FILTER = 0x2800;
        public const uint TEXTURE_WRAP_S = 0x2802, TEXTURE_WRAP_T = 0x2803;
        public const int NEAREST = 0x2600, LINEAR = 0x2601, CLAMP_TO_EDGE = 0x812F, REPEAT = 0x2901, LINEAR_MIPMAP_LINEAR = 0x2703;
        public const uint RGBA = 0x1908, RGBA8 = 0x8058, RGBA16F = 0x881A, RGBA32F = 0x8814, BGRA = 0x80E1;
        public const uint LUMINANCE = 0x1909, LUMINANCE8 = 0x8040, RED = 0x1903, R8 = 0x8229;
        public const uint UNSIGNED_BYTE = 0x1401, FLOAT = 0x1406, UNPACK_ALIGNMENT = 0x0CF5, PACK_ALIGNMENT = 0x0D05;
        public const uint TRIANGLE_STRIP = 0x0005, COLOR_BUFFER_BIT = 0x4000, DEPTH_TEST = 0x0B71, BLEND = 0x0BE2, BACK = 0x0405;
        public const uint VENDOR = 0x1F00, RENDERER = 0x1F01, VERSION = 0x1F02, SHADING_LANGUAGE_VERSION = 0x8B8C;
        public const uint FRAGMENT_SHADER = 0x8B30, VERTEX_SHADER = 0x8B31;
        public const uint COMPILE_STATUS = 0x8B81, LINK_STATUS = 0x8B82, INFO_LOG_LENGTH = 0x8B84;
        public const uint TEXTURE0 = 0x84C0;
        public const uint FRAMEBUFFER = 0x8D40, COLOR_ATTACHMENT0 = 0x8CE0, FRAMEBUFFER_COMPLETE = 0x8CD5;
        public const uint ARRAY_BUFFER = 0x8892, STATIC_DRAW = 0x88E4;
    }

    /// <summary>The entry points of one context, looked up while it is current.</summary>
    public sealed unsafe class GlApi
    {
        /// <summary>The context current on this thread that a renderer draws with, for the shader scenes.</summary>
        [ThreadStatic] public static GlApi Current;

        /// <summary>A core profile: no fixed pipeline, no luminance textures, and a vertex array object to draw.</summary>
        public readonly bool Core;
        public readonly int Major, Minor;
        public readonly string Version, Renderer;
        /// <summary>The framebuffer that stands for the window: 0, unless the platform draws with no
        /// window, into a texture of its own (on macOS, over ssh).</summary>
        public uint Screen;

        public GlApi(Func<string, IntPtr> proc, bool core)
        {
            void* P(string name) => (void*)proc(name);
            Core = core;

            viewport = (delegate* unmanaged[Stdcall]<int, int, int, int, void>)P("glViewport");
            clearColor = (delegate* unmanaged[Stdcall]<float, float, float, float, void>)P("glClearColor");
            clear = (delegate* unmanaged[Stdcall]<uint, void>)P("glClear");
            genTextures = (delegate* unmanaged[Stdcall]<int, uint*, void>)P("glGenTextures");
            deleteTextures = (delegate* unmanaged[Stdcall]<int, uint*, void>)P("glDeleteTextures");
            bindTexture = (delegate* unmanaged[Stdcall]<uint, uint, void>)P("glBindTexture");
            texParameteri = (delegate* unmanaged[Stdcall]<uint, uint, int, void>)P("glTexParameteri");
            texImage2D = (delegate* unmanaged[Stdcall]<uint, int, int, int, int, int, uint, uint, void*, void>)P("glTexImage2D");
            texSubImage2D = (delegate* unmanaged[Stdcall]<uint, int, int, int, int, int, uint, uint, void*, void>)P("glTexSubImage2D");
            pixelStorei = (delegate* unmanaged[Stdcall]<uint, int, void>)P("glPixelStorei");
            disable = (delegate* unmanaged[Stdcall]<uint, void>)P("glDisable");
            readBuffer = (delegate* unmanaged[Stdcall]<uint, void>)P("glReadBuffer");
            readPixels = (delegate* unmanaged[Stdcall]<int, int, int, int, uint, uint, void*, void>)P("glReadPixels");
            finish = (delegate* unmanaged[Stdcall]<void>)P("glFinish");
            getError = (delegate* unmanaged[Stdcall]<uint>)P("glGetError");
            getString = (delegate* unmanaged[Stdcall]<uint, byte*>)P("glGetString");
            drawArrays = (delegate* unmanaged[Stdcall]<uint, int, int, void>)P("glDrawArrays");

            createShader = (delegate* unmanaged[Stdcall]<uint, uint>)P("glCreateShader");
            shaderSource = (delegate* unmanaged[Stdcall]<uint, int, byte**, int*, void>)P("glShaderSource");
            compileShader = (delegate* unmanaged[Stdcall]<uint, void>)P("glCompileShader");
            getShaderiv = (delegate* unmanaged[Stdcall]<uint, uint, int*, void>)P("glGetShaderiv");
            getShaderInfoLog = (delegate* unmanaged[Stdcall]<uint, int, int*, byte*, void>)P("glGetShaderInfoLog");
            createProgram = (delegate* unmanaged[Stdcall]<uint>)P("glCreateProgram");
            attachShader = (delegate* unmanaged[Stdcall]<uint, uint, void>)P("glAttachShader");
            bindAttribLocation = (delegate* unmanaged[Stdcall]<uint, uint, byte*, void>)P("glBindAttribLocation");
            linkProgram = (delegate* unmanaged[Stdcall]<uint, void>)P("glLinkProgram");
            getProgramiv = (delegate* unmanaged[Stdcall]<uint, uint, int*, void>)P("glGetProgramiv");
            getProgramInfoLog = (delegate* unmanaged[Stdcall]<uint, int, int*, byte*, void>)P("glGetProgramInfoLog");
            useProgram = (delegate* unmanaged[Stdcall]<uint, void>)P("glUseProgram");
            getUniformLocation = (delegate* unmanaged[Stdcall]<uint, byte*, int>)P("glGetUniformLocation");
            uniform1i = (delegate* unmanaged[Stdcall]<int, int, void>)P("glUniform1i");
            uniform1f = (delegate* unmanaged[Stdcall]<int, float, void>)P("glUniform1f");
            uniform2f = (delegate* unmanaged[Stdcall]<int, float, float, void>)P("glUniform2f");
            uniform3f = (delegate* unmanaged[Stdcall]<int, float, float, float, void>)P("glUniform3f");
            uniform4f = (delegate* unmanaged[Stdcall]<int, float, float, float, float, void>)P("glUniform4f");
            uniform1fv = (delegate* unmanaged[Stdcall]<int, int, float*, void>)P("glUniform1fv");
            uniform3fv = (delegate* unmanaged[Stdcall]<int, int, float*, void>)P("glUniform3fv");
            deleteShader = (delegate* unmanaged[Stdcall]<uint, void>)P("glDeleteShader");
            deleteProgram = (delegate* unmanaged[Stdcall]<uint, void>)P("glDeleteProgram");
            activeTexture = (delegate* unmanaged[Stdcall]<uint, void>)P("glActiveTexture");

            genBuffers = (delegate* unmanaged[Stdcall]<int, uint*, void>)P("glGenBuffers");
            bindBuffer = (delegate* unmanaged[Stdcall]<uint, uint, void>)P("glBindBuffer");
            bufferData = (delegate* unmanaged[Stdcall]<uint, IntPtr, void*, uint, void>)P("glBufferData");
            vertexAttribPointer = (delegate* unmanaged[Stdcall]<uint, int, uint, byte, int, void*, void>)P("glVertexAttribPointer");
            enableVertexAttribArray = (delegate* unmanaged[Stdcall]<uint, void>)P("glEnableVertexAttribArray");
            genVertexArrays = (delegate* unmanaged[Stdcall]<int, uint*, void>)P("glGenVertexArrays");
            bindVertexArray = (delegate* unmanaged[Stdcall]<uint, void>)P("glBindVertexArray");
            generateMipmap = (delegate* unmanaged[Stdcall]<uint, void>)(P("glGenerateMipmap") != null ? P("glGenerateMipmap") : P("glGenerateMipmapEXT"));

            // drawing into textures: OpenGL 3.0, or the older extension; all from one family
            foreach (string suffix in new[] { "", "EXT" })
            {
                genFramebuffers = (delegate* unmanaged[Stdcall]<int, uint*, void>)P("glGenFramebuffers" + suffix);
                deleteFramebuffers = (delegate* unmanaged[Stdcall]<int, uint*, void>)P("glDeleteFramebuffers" + suffix);
                bindFramebuffer = (delegate* unmanaged[Stdcall]<uint, uint, void>)P("glBindFramebuffer" + suffix);
                framebufferTexture2D = (delegate* unmanaged[Stdcall]<uint, uint, uint, uint, int, void>)P("glFramebufferTexture2D" + suffix);
                checkFramebufferStatus = (delegate* unmanaged[Stdcall]<uint, uint>)P("glCheckFramebufferStatus" + suffix);
                if (HasFramebuffers) break;
            }

            Version = GetString(GL.VERSION);
            Renderer = GetString(GL.RENDERER);
            // "4.6.0 NVIDIA 551.23", "OpenGL ES 3.2 Mesa", "2.1 INTEL-..."
            foreach (string word in Version.Split(' '))
            {
                string[] parts = word.Split('.');
                if (parts.Length >= 2 && int.TryParse(parts[0], out int major) && int.TryParse(parts[1], out int minor))
                {
                    Major = major;
                    Minor = minor;
                    break;
                }
            }
        }

        public bool AtLeast(int major, int minor) => Major > major || (Major == major && Minor >= minor);

        public bool HasShaders =>
            createShader != null && shaderSource != null && compileShader != null && getShaderiv != null && getShaderInfoLog != null
            && createProgram != null && attachShader != null && bindAttribLocation != null && linkProgram != null && getProgramiv != null
            && getProgramInfoLog != null && useProgram != null && getUniformLocation != null && uniform1i != null && uniform1f != null
            && uniform2f != null && uniform3f != null && uniform4f != null && activeTexture != null && deleteShader != null && deleteProgram != null
            && genBuffers != null && bindBuffer != null && bufferData != null && vertexAttribPointer != null && enableVertexAttribArray != null
            && drawArrays != null && (!Core || (genVertexArrays != null && bindVertexArray != null));

        public bool HasFramebuffers =>
            genFramebuffers != null && deleteFramebuffers != null && bindFramebuffer != null
            && framebufferTexture2D != null && checkFramebufferStatus != null;

        /// <summary>What a shader scene needs beyond the picture tube.</summary>
        public bool HasShadertoy => HasShaders && HasFramebuffers && uniform1fv != null && uniform3fv != null && generateMipmap != null && AtLeast(3, 3);

        // ---------------------------------------------------------------- the entry points

        readonly delegate* unmanaged[Stdcall]<int, int, int, int, void> viewport;
        readonly delegate* unmanaged[Stdcall]<float, float, float, float, void> clearColor;
        readonly delegate* unmanaged[Stdcall]<uint, void> clear;
        readonly delegate* unmanaged[Stdcall]<int, uint*, void> genTextures, deleteTextures;
        readonly delegate* unmanaged[Stdcall]<uint, uint, void> bindTexture;
        readonly delegate* unmanaged[Stdcall]<uint, uint, int, void> texParameteri;
        readonly delegate* unmanaged[Stdcall]<uint, int, int, int, int, int, uint, uint, void*, void> texImage2D;
        readonly delegate* unmanaged[Stdcall]<uint, int, int, int, int, int, uint, uint, void*, void> texSubImage2D;
        readonly delegate* unmanaged[Stdcall]<uint, int, void> pixelStorei;
        readonly delegate* unmanaged[Stdcall]<uint, void> disable, readBuffer;
        readonly delegate* unmanaged[Stdcall]<int, int, int, int, uint, uint, void*, void> readPixels;
        readonly delegate* unmanaged[Stdcall]<void> finish;
        readonly delegate* unmanaged[Stdcall]<uint> getError;
        readonly delegate* unmanaged[Stdcall]<uint, byte*> getString;
        readonly delegate* unmanaged[Stdcall]<uint, int, int, void> drawArrays;

        readonly delegate* unmanaged[Stdcall]<uint, uint> createShader;
        readonly delegate* unmanaged[Stdcall]<uint, int, byte**, int*, void> shaderSource;
        readonly delegate* unmanaged[Stdcall]<uint, void> compileShader, linkProgram, useProgram, deleteShader, deleteProgram, activeTexture;
        readonly delegate* unmanaged[Stdcall]<uint, uint, int*, void> getShaderiv, getProgramiv;
        readonly delegate* unmanaged[Stdcall]<uint, int, int*, byte*, void> getShaderInfoLog, getProgramInfoLog;
        readonly delegate* unmanaged[Stdcall]<uint> createProgram;
        readonly delegate* unmanaged[Stdcall]<uint, uint, void> attachShader;
        readonly delegate* unmanaged[Stdcall]<uint, uint, byte*, void> bindAttribLocation;
        readonly delegate* unmanaged[Stdcall]<uint, byte*, int> getUniformLocation;
        readonly delegate* unmanaged[Stdcall]<int, int, void> uniform1i;
        readonly delegate* unmanaged[Stdcall]<int, float, void> uniform1f;
        readonly delegate* unmanaged[Stdcall]<int, float, float, void> uniform2f;
        readonly delegate* unmanaged[Stdcall]<int, float, float, float, void> uniform3f;
        readonly delegate* unmanaged[Stdcall]<int, float, float, float, float, void> uniform4f;
        readonly delegate* unmanaged[Stdcall]<int, int, float*, void> uniform1fv, uniform3fv;

        readonly delegate* unmanaged[Stdcall]<int, uint*, void> genBuffers, genVertexArrays;
        readonly delegate* unmanaged[Stdcall]<uint, uint, void> bindBuffer;
        readonly delegate* unmanaged[Stdcall]<uint, IntPtr, void*, uint, void> bufferData;
        readonly delegate* unmanaged[Stdcall]<uint, int, uint, byte, int, void*, void> vertexAttribPointer;
        readonly delegate* unmanaged[Stdcall]<uint, void> enableVertexAttribArray, bindVertexArray, generateMipmap;

        readonly delegate* unmanaged[Stdcall]<int, uint*, void> genFramebuffers, deleteFramebuffers;
        readonly delegate* unmanaged[Stdcall]<uint, uint, void> bindFramebuffer;
        readonly delegate* unmanaged[Stdcall]<uint, uint, uint, uint, int, void> framebufferTexture2D;
        readonly delegate* unmanaged[Stdcall]<uint, uint> checkFramebufferStatus;

        // ---------------------------------------------------------------- calls

        public void Viewport(int x, int y, int w, int h) => viewport(x, y, w, h);
        public void ClearColor(float r, float g, float b, float a) => clearColor(r, g, b, a);
        public void Clear(uint mask) => clear(mask);
        public void BindTexture(uint target, uint texture) => bindTexture(target, texture);
        public void TexParameter(uint target, uint name, int value) => texParameteri(target, name, value);
        public void PixelStore(uint name, int value) => pixelStorei(name, value);
        public void Disable(uint cap) => disable(cap);
        public void ReadBuffer(uint mode) => readBuffer(mode);
        public void Finish() => finish();
        public uint GetError() => getError();
        public void ActiveTexture(uint unit) => activeTexture(unit);
        public void UseProgram(uint program) => useProgram(program);
        public void DeleteProgram(uint program) => deleteProgram(program);
        public void Uniform1i(int loc, int v) => uniform1i(loc, v);
        public void Uniform1f(int loc, float v) => uniform1f(loc, v);
        public void Uniform2f(int loc, float a, float b) => uniform2f(loc, a, b);
        public void Uniform3f(int loc, float a, float b, float c) => uniform3f(loc, a, b, c);
        public void Uniform4f(int loc, float a, float b, float c, float d) => uniform4f(loc, a, b, c, d);
        public void GenerateMipmap(uint target) => generateMipmap(target);
        public void BindFramebuffer(uint target, uint framebuffer) => bindFramebuffer(target, framebuffer);

        public void Uniform1fv(int loc, float[] v)
        {
            fixed (float* p = v) uniform1fv(loc, v.Length, p);
        }

        public void Uniform3fv(int loc, float[] v)
        {
            fixed (float* p = v) uniform3fv(loc, v.Length / 3, p);
        }

        public string GetString(uint name)
        {
            if (getString == null) return "";
            byte* p = getString(name);
            return p == null ? "" : Marshal.PtrToStringAnsi((IntPtr)p);
        }

        public uint GenTexture()
        {
            uint t;
            genTextures(1, &t);
            return t;
        }

        public void DeleteTexture(uint t) => deleteTextures(1, &t);

        public void TexImage2D(uint target, int level, uint internalFormat, int w, int h, uint format, uint type, byte[] pixels)
        {
            fixed (byte* p = pixels) texImage2D(target, level, (int)internalFormat, w, h, 0, format, type, p);
        }

        public void TexSubImage2D(uint target, int x, int y, int w, int h, uint format, uint type, byte[] pixels)
        {
            fixed (byte* p = pixels) texSubImage2D(target, 0, x, y, w, h, format, type, p);
        }

        public void ReadPixels(int x, int y, int w, int h, uint format, uint type, byte[] pixels)
        {
            fixed (byte* p = pixels) readPixels(x, y, w, h, format, type, p);
        }

        /// <summary>Drops any error left over, so that the next <see cref="GetError"/> is about what follows.</summary>
        public void ClearErrors()
        {
            for (int i = 0; i < 16 && getError() != 0; i++) { }
        }

        static byte[] Z(string s) => Encoding.UTF8.GetBytes(s + "\0");

        public uint CompileShader(uint type, string source, out string log)
        {
            uint sh = createShader(type);
            byte[] src = Z(source);
            fixed (byte* p = src)
            {
                byte* ps = p;
                shaderSource(sh, 1, &ps, null);
            }
            compileShader(sh);
            int ok;
            getShaderiv(sh, GL.COMPILE_STATUS, &ok);
            if (ok != 0)
            {
                log = null;
                return sh;
            }
            int length;
            getShaderiv(sh, GL.INFO_LOG_LENGTH, &length);
            log = InfoLog(sh, Math.Max(length, 1), getShaderInfoLog);
            deleteShader(sh);
            return 0;
        }

        /// <summary>Links the shaders into a program, with "aPos" as attribute 0; 0 and the driver's words if it will not.</summary>
        public uint LinkProgram(uint vertex, uint fragment, out string log)
        {
            uint prog = createProgram();
            attachShader(prog, vertex);
            attachShader(prog, fragment);
            byte[] name = Z("aPos");
            fixed (byte* n = name) bindAttribLocation(prog, 0, n);
            linkProgram(prog);
            deleteShader(vertex);
            deleteShader(fragment);
            int ok;
            getProgramiv(prog, GL.LINK_STATUS, &ok);
            if (ok != 0)
            {
                log = null;
                return prog;
            }
            int length;
            getProgramiv(prog, GL.INFO_LOG_LENGTH, &length);
            log = InfoLog(prog, Math.Max(length, 1), getProgramInfoLog);
            deleteProgram(prog);
            return 0;
        }

        static string InfoLog(uint obj, int size, delegate* unmanaged[Stdcall]<uint, int, int*, byte*, void> get)
        {
            var buf = new byte[size + 1];
            int got;
            fixed (byte* b = buf) get(obj, buf.Length, &got, b);
            return Encoding.UTF8.GetString(buf, 0, Math.Max(0, Math.Min(got, size))).TrimEnd('\0');
        }

        public int GetUniformLocation(uint program, string name)
        {
            byte[] n = Z(name);
            fixed (byte* p = n) return getUniformLocation(program, p);
        }

        // ---------------------------------------------------------------- framebuffers

        public uint GenFramebuffer()
        {
            uint f;
            genFramebuffers(1, &f);
            return f;
        }

        public void DeleteFramebuffer(uint f) => deleteFramebuffers(1, &f);
        public void FramebufferTexture2D(uint target, uint attachment, uint texTarget, uint texture, int level) =>
            framebufferTexture2D(target, attachment, texTarget, texture, level);
        public uint CheckFramebufferStatus(uint target) => checkFramebufferStatus(target);

        // ---------------------------------------------------------------- the quad

        uint vao, vbo;

        /// <summary>A quad over the whole of the current viewport, as attribute 0 in clip space.</summary>
        public void Quad()
        {
            if (vbo == 0)
            {
                uint id;
                if (Core)
                {
                    genVertexArrays(1, &id);
                    vao = id;
                    bindVertexArray(vao);
                }
                genBuffers(1, &id);
                vbo = id;
                bindBuffer(GL.ARRAY_BUFFER, vbo);
                float* corners = stackalloc float[] { -1, -1, 1, -1, -1, 1, 1, 1 };
                bufferData(GL.ARRAY_BUFFER, (IntPtr)(8 * sizeof(float)), corners, GL.STATIC_DRAW);
            }
            if (Core) bindVertexArray(vao);
            bindBuffer(GL.ARRAY_BUFFER, vbo);
            vertexAttribPointer(0, 2, GL.FLOAT, 0, 0, null);
            enableVertexAttribArray(0);
            drawArrays(GL.TRIANGLE_STRIP, 0, 4);
        }

        /// <summary>The start of a fragment shader for this kind of context: TEX(sampler, uv) reads a
        /// texture, and OUT is what the shader writes.</summary>
        public string FragmentHeader => Core
            ? "#version 330 core\n#define TEX texture\nout vec4 asciiss_color;\n#define OUT asciiss_color\n"
            : "#version 120\n#define TEX texture2D\n#define OUT gl_FragColor\n";

        /// <summary>A vertex shader that passes the quad on.</summary>
        public string VertexSource => Core
            ? "#version 330 core\nin vec2 aPos;\nvoid main() { gl_Position = vec4(aPos, 0.0, 1.0); }\n"
            : "#version 120\nattribute vec2 aPos;\nvoid main() { gl_Position = vec4(aPos, 0.0, 1.0); }\n";

        /// <summary>The format and internal format of a texture with one byte per pixel.</summary>
        public uint OneByteFormat => Core ? GL.RED : GL.LUMINANCE;
        public uint OneByteInternal => Core ? GL.R8 : GL.LUMINANCE8;
    }

    /// <summary>A vertex and a fragment shader linked together, with its uniforms looked up by name.</summary>
    public sealed class GlProgram
    {
        readonly GlApi gl;
        readonly uint id;
        readonly Dictionary<string, int> where = new Dictionary<string, int>();

        GlProgram(GlApi gl, uint id)
        {
            this.gl = gl;
            this.id = id;
        }

        /// <summary>A program from the body of a fragment shader written with TEX and OUT (see
        /// <see cref="GlApi.FragmentHeader"/>), drawn over the quad.</summary>
        public static GlProgram Build(GlApi gl, string name, string fragmentBody)
        {
            uint vs = gl.CompileShader(GL.VERTEX_SHADER, gl.VertexSource, out string log);
            if (vs == 0) throw new Exception(name + " vertex shader: " + log);
            uint fs = gl.CompileShader(GL.FRAGMENT_SHADER, gl.FragmentHeader + fragmentBody, out log);
            if (fs == 0) throw new Exception(name + " shader: " + log);
            uint prog = gl.LinkProgram(vs, fs, out log);
            if (prog == 0) throw new Exception(name + " link: " + log);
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

        public void Free() => gl.DeleteProgram(id);
    }

    /// <summary>A texture that passes draw into, filtered linearly and clamped at the edges.</summary>
    public sealed class GlTarget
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
            gl.ClearErrors();
            uint t = gl.GenTexture(), f = 0;
            gl.BindTexture(GL.TEXTURE_2D, t);
            gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_MIN_FILTER, GL.LINEAR);
            gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_MAG_FILTER, GL.LINEAR);
            gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_WRAP_S, GL.CLAMP_TO_EDGE);
            gl.TexParameter(GL.TEXTURE_2D, GL.TEXTURE_WRAP_T, GL.CLAMP_TO_EDGE);
            gl.TexImage2D(GL.TEXTURE_2D, 0, format, w, h, GL.RGBA, GL.UNSIGNED_BYTE, null);
            bool ok = gl.GetError() == 0;
            if (ok)
            {
                f = gl.GenFramebuffer();
                gl.BindFramebuffer(GL.FRAMEBUFFER, f);
                gl.FramebufferTexture2D(GL.FRAMEBUFFER, GL.COLOR_ATTACHMENT0, GL.TEXTURE_2D, t, 0);
                ok = gl.CheckFramebufferStatus(GL.FRAMEBUFFER) == GL.FRAMEBUFFER_COMPLETE && gl.GetError() == 0;
            }
            if (!ok)
            {
                gl.BindFramebuffer(GL.FRAMEBUFFER, gl.Screen);
                if (f != 0) gl.DeleteFramebuffer(f);
                gl.DeleteTexture(t);
                gl.ClearErrors();
                return null;
            }
            // black to begin with, rather than whatever was in the memory
            gl.Viewport(0, 0, w, h);
            gl.ClearColor(0, 0, 0, 1);
            gl.Clear(GL.COLOR_BUFFER_BIT);
            gl.BindFramebuffer(GL.FRAMEBUFFER, gl.Screen);
            return new GlTarget(t, f, w, h);
        }

        /// <summary>Draw into this from now on.</summary>
        public void Bind(GlApi gl)
        {
            gl.BindFramebuffer(GL.FRAMEBUFFER, Framebuffer);
            gl.Viewport(0, 0, Width, Height);
        }

        public void Free(GlApi gl)
        {
            gl.DeleteFramebuffer(Framebuffer);
            gl.DeleteTexture(Texture);
        }
    }
}
