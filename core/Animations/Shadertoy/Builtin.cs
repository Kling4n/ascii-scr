// The shaders that come with the screen saver, in Shadertoy's form, so that they can be
// copied there and back. The first four are written for it (MIT, like the rest); the others
// are by other people on shadertoy.com, under their own licences, and lie as they were in
// Shaders\*.glsl, with their authors' own words at the top, or where they had none, who
// made them and under what licence.
using System.Collections.Generic;
using System.IO;

namespace AsciiSS.Shadertoy
{
    static class Builtin
    {
        public static readonly IReadOnlyList<Shader> All = new[]
        {
            One("former", "Shapes", "A thing that shifts between a ball, a box and a ring over a chequered floor, with shadows and reflections.", Shapes),
            One("tunnel", "Tunnel", "An endless chequered tunnel that winds about.", Tunnel),
            One("plasma", "Plasma", "The demoscene's classic plasma: waves running through each other in every color.", Plasma),
            One("hav", "Sea at sunset", "Waves rolling toward a setting sun.", Sea),
            Borrowed("universe-within", "The Universe Within", "Martijn Steinrucken (BigWings)", "lscczl", "CC BY-NC-SA 3.0",
                "A net of points and lines in layers that sparkle and drift toward you."),
            Borrowed("star-nest", "Star Nest", "Pablo Roman Andrioli (Kali)", "XlfGRj", "MIT",
                "A slow journey through a field of stars and nebulae."),
            Borrowed("big-bang", "The Big Bang", "", "MdXSzS", "CC BY-NC-SA 3.0, Shadertoy's default",
                "A small explosion somewhere in a vast galaxy of the universe."),
            Borrowed("romanesco", "1202 B1 (Romanesco)", "metaglsl", "sf2cRK", "CC BY-NC-SA 4.0",
                "A romanesco cauliflower zooming into itself without end, in the light of a flickering lamp.", bufferA: true),
        };

        static Shader One(string id, string name, string about, string code)
        {
            var s = new Shader { Id = id, Name = name, Description = about, Origin = "comes with the screen saver", BuiltIn = true };
            s.Passes.Add(new Pass { Kind = "image", Code = code });
            return s;
        }

        /// <summary>Someone else's shader from shadertoy.com, from the file of the same name in Shaders;
        /// with <paramref name="bufferA"/>, its Buffer A as well, from the file with -buffer-a after the
        /// name, which every pass reads on iChannel0.</summary>
        static Shader Borrowed(string file, string name, string author, string shadertoyId, string licence, string about, bool bufferA = false)
        {
            string image = Code(file);
            var s = bufferA ? Shader.FromCode(name, image, null, new[] { Code(file + "-buffer-a") }) : new Shader();
            if (!bufferA) s.Passes.Add(new Pass { Kind = "image", Code = image });
            s.Id = file;
            s.Name = name;
            s.Author = author;
            s.BuiltIn = true;
            s.Origin = "shadertoy.com/view/" + shadertoyId;
            s.Description = about + " License: " + licence + ".";
            return s;
        }

        static string Code(string file)
        {
            using (var stream = typeof(Builtin).Assembly.GetManifestResourceStream("shadertoy." + file + ".glsl"))
            using (var reader = new StreamReader(stream)) return reader.ReadToEnd();
        }

        const string Shapes = @"// Shapes: a shape between a ball, a box and a ring, over a chequered floor
float sdBox(vec3 p, vec3 b) { vec3 q = abs(p) - b; return length(max(q, 0.0)) + min(max(q.x, max(q.y, q.z)), 0.0); }
float sdTorus(vec3 p, vec2 t) { vec2 q = vec2(length(p.xz) - t.x, p.y); return length(q) - t.y; }
mat2 rot(float a) { float c = cos(a), s = sin(a); return mat2(c, -s, s, c); }

float shape(vec3 p) {
    float t = iTime * 0.5;
    p.y -= 1.1;
    p.xz *= rot(t * 0.7);
    p.xy *= rot(t * 0.4);
    float k = 0.5 + 0.5 * sin(t * 0.8);
    float a = mix(length(p) - 0.9, sdBox(p, vec3(0.68)) - 0.08, k);
    float m = 0.5 + 0.5 * sin(t * 0.53 + 1.0);
    return mix(a, sdTorus(p, vec2(0.8, 0.26)), m * m);
}

float map(vec3 p) { return min(shape(p), p.y); }

vec3 normal(vec3 p) {
    vec2 e = vec2(0.001, 0.0);
    return normalize(vec3(map(p + e.xyy) - map(p - e.xyy), map(p + e.yxy) - map(p - e.yxy), map(p + e.yyx) - map(p - e.yyx)));
}

float shadow(vec3 ro, vec3 rd) {
    float res = 1.0, t = 0.02;
    for (int i = 0; i < 48; i++) {
        float h = map(ro + rd * t);
        res = min(res, 8.0 * h / t);
        t += clamp(h, 0.02, 0.3);
        if (res < 0.005 || t > 12.0) break;
    }
    return clamp(res, 0.0, 1.0);
}

float occlusion(vec3 p, vec3 n) {
    float o = 0.0, s = 1.0;
    for (int i = 1; i <= 5; i++) { float h = 0.06 * float(i); o += (h - map(p + n * h)) * s; s *= 0.7; }
    return clamp(1.0 - 2.5 * o, 0.0, 1.0);
}

void mainImage(out vec4 fragColor, in vec2 fragCoord) {
    vec2 uv = (2.0 * fragCoord - iResolution.xy) / iResolution.y;
    float a = iTime * 0.2;
    vec3 ro = vec3(4.2 * cos(a), 2.3, 4.2 * sin(a));
    vec3 ta = vec3(0.0, 0.9, 0.0);
    vec3 ww = normalize(ta - ro), uu = normalize(cross(ww, vec3(0.0, 1.0, 0.0))), vv = cross(uu, ww);
    vec3 rd = normalize(uv.x * uu + uv.y * vv + 1.8 * ww);
    float t = 0.0;
    bool hit = false;
    for (int i = 0; i < 128; i++) {
        float h = map(ro + rd * t);
        if (h < 0.001) { hit = true; break; }
        t += h;
        if (t > 30.0) break;
    }
    vec3 sky = vec3(0.02, 0.03, 0.06) + vec3(0.03, 0.05, 0.09) * (1.0 - uv.y);
    vec3 col = sky;
    if (hit) {
        vec3 p = ro + rd * t, n = normal(p);
        vec3 l = normalize(vec3(0.6, 0.8, 0.4));
        float dif = max(dot(n, l), 0.0) * shadow(p + n * 0.002, l);
        float amb = 0.5 + 0.5 * n.y;
        float spe = pow(max(dot(reflect(rd, n), l), 0.0), 24.0) * dif;
        vec3 mat = p.y < 0.002
            ? mix(vec3(0.18), vec3(0.55), mod(floor(p.x) + floor(p.z), 2.0))
            : 0.55 + 0.45 * cos(vec3(0.0, 2.0, 4.0) + iTime * 0.3);
        col = mat * (1.1 * dif + 0.25 * amb * occlusion(p, n)) + 0.5 * spe;
        col = mix(col, sky, 1.0 - exp(-0.004 * t * t));
    }
    fragColor = vec4(pow(col, vec3(0.4545)), 1.0);
}
";

        const string Tunnel = @"// Tunnel: chequered walls rushing past
void mainImage(out vec4 fragColor, in vec2 fragCoord) {
    vec2 p = (2.0 * fragCoord - iResolution.xy) / iResolution.y;
    float t = iTime;
    p += 0.3 * vec2(sin(t * 0.5), cos(t * 0.37));
    float r = length(p), a = atan(p.y, p.x);
    float z = 0.5 / max(r, 1e-3) + t * 1.2;
    float u = a / 3.14159265 * 4.0 + t * 0.15 + 0.3 * sin(z * 0.2);
    float check = mod(floor(u * 2.0) + floor(z * 2.0), 2.0);
    float ring = smoothstep(0.40, 0.48, abs(fract(z) - 0.5));
    vec3 col = mix(vec3(0.05, 0.25, 0.75), vec3(0.95, 0.45, 0.1), check);
    col = mix(col, vec3(1.0, 0.95, 0.8), ring * 0.7);
    col *= smoothstep(0.0, 0.7, r) * 1.15;
    fragColor = vec4(col, 1.0);
}
";

        const string Plasma = @"// Plasma: waves through each other, in every colour
void mainImage(out vec4 fragColor, in vec2 fragCoord) {
    vec2 uv = (fragCoord - 0.5 * iResolution.xy) / iResolution.y;
    float t = iTime * 0.6;
    float v = sin(uv.x * 6.0 + t)
            + sin((uv.y * 5.0 + t) * 1.3)
            + sin(uv.x * 4.0 + uv.y * 6.0 + t * 1.7)
            + sin(length(uv * 8.0 + vec2(sin(t * 0.7), cos(t * 0.5)) * 3.0) - t * 2.0);
    v *= 0.25;
    vec3 col = 0.5 + 0.5 * cos(6.2831 * (v * 0.9 + vec3(0.0, 0.33, 0.67)) + t * 0.3);
    col *= 0.45 + 0.55 * smoothstep(-0.3, 0.6, sin(v * 9.0));
    fragColor = vec4(col, 1.0);
}
";

        const string Sea = @"// Sea at sunset: waves rolling toward a setting sun
float wave(vec2 p) {
    float h = 0.0, a = 0.5, f = 0.35, t = iTime * 0.8;
    for (int i = 0; i < 5; i++) {
        vec2 d = vec2(cos(float(i) * 1.7), sin(float(i) * 1.7));
        h += a * sin(dot(d, p) * f + t * (1.0 + float(i) * 0.35));
        a *= 0.5;
        f *= 1.9;
    }
    return h * 0.6;
}

vec3 skyAt(vec3 rd, vec3 sun) {
    vec3 c = mix(vec3(0.95, 0.42, 0.18), vec3(0.06, 0.1, 0.3), smoothstep(-0.02, 0.55, rd.y));
    float s = max(dot(rd, sun), 0.0);
    return c + vec3(1.0, 0.75, 0.4) * pow(s, 300.0) * 3.0 + vec3(1.0, 0.5, 0.2) * pow(s, 8.0) * 0.45;
}

void mainImage(out vec4 fragColor, in vec2 fragCoord) {
    vec2 uv = (2.0 * fragCoord - iResolution.xy) / iResolution.y;
    vec3 ro = vec3(0.0, 2.0, iTime * 1.5);
    vec3 rd = normalize(vec3(uv.x, uv.y - 0.22, 1.6));
    vec3 sun = normalize(vec3(0.0, 0.1, 1.0));
    vec3 col = skyAt(rd, sun);
    if (rd.y < 0.0) {
        float t = -ro.y / rd.y;
        vec3 p = ro + rd * t;
        vec2 e = vec2(0.06, 0.0);
        float h = wave(p.xz);
        vec3 n = normalize(vec3(wave(p.xz - e.xy) - wave(p.xz + e.xy), 2.0 * e.x, wave(p.xz - e.yx) - wave(p.xz + e.yx)));
        vec3 r = reflect(rd, n);
        r.y = abs(r.y);
        float fres = pow(1.0 - max(dot(n, -rd), 0.0), 3.0);
        vec3 water = vec3(0.02, 0.05, 0.09) + vec3(0.04, 0.1, 0.1) * max(h + 0.3, 0.0);
        col = mix(water, skyAt(r, sun), 0.2 + 0.8 * fres);
        col = mix(col, skyAt(vec3(rd.x, 0.0, rd.z), sun), 1.0 - exp(-0.0006 * t * t));
    }
    fragColor = vec4(col, 1.0);
}
";
    }
}
