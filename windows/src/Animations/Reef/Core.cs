// Ported from Sources/AsciiReef/Core.swift of https://github.com/a0s/ascii-reef (MIT).
using System;
using System.Runtime.CompilerServices;

namespace AsciiSS.Reef
{
    /// <summary>A small float vector, the counterpart of SIMD3&lt;Float&gt;.</summary>
    public struct V3
    {
        public float x, y, z;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public V3(float x, float y, float z) { this.x = x; this.y = y; this.z = z; }

        public static readonly V3 zero = new V3(0, 0, 0);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator +(V3 a, V3 b) => new V3(a.x + b.x, a.y + b.y, a.z + b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator -(V3 a, V3 b) => new V3(a.x - b.x, a.y - b.y, a.z - b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator -(V3 a) => new V3(-a.x, -a.y, -a.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator *(V3 a, float k) => new V3(a.x * k, a.y * k, a.z * k);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator *(float k, V3 a) => new V3(a.x * k, a.y * k, a.z * k);
        /// <summary>Element by element, as with simd.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator *(V3 a, V3 b) => new V3(a.x * b.x, a.y * b.y, a.z * b.z);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 operator /(V3 a, float k) { float r = 1 / k; return new V3(a.x * r, a.y * r, a.z * r); }

        public override string ToString() => $"({x:0.00}, {y:0.00}, {z:0.00})";
    }

    /// <summary>The math the Swift code gets from Foundation and simd, in float.</summary>
    public static class M
    {
        public const float PI = (float)Math.PI;
        public const float TAU = 2 * PI;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float sin(float x) => (float)Math.Sin(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float cos(float x) => (float)Math.Cos(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float exp(float x) => (float)Math.Exp(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float log(float x) => (float)Math.Log(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float pow(float x, float y) => (float)Math.Pow(x, y);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float sqrt(float x) => (float)Math.Sqrt(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float atan2(float y, float x) => (float)Math.Atan2(y, x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float abs(float x) => x < 0 ? -x : x;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int abs(int x) => x < 0 ? -x : x;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float floor(float x) => (float)Math.Floor(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float ceil(float x) => (float)Math.Ceiling(x);
        /// <summary>Swift's default rounding: halves away from zero.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float round(float x) => (float)Math.Round(x, MidpointRounding.AwayFromZero);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float min(float a, float b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float max(float a, float b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float max(float a, float b, float c) => max(max(a, b), c);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int min(int a, int b) => a < b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static int max(int a, int b) => a > b ? a : b;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static bool finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float clamp01(float x) => min(max(x, 0), 1);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float clampf(float x, float a, float b) => min(max(x, a), b);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float lerp(float a, float b, float t) => a + (b - a) * t;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static V3 lerp(V3 a, V3 b, float t) => a + (b - a) * t;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float smooth(float e0, float e1, float x)
        {
            float t = clamp01((x - e0) / (e1 - e0));
            return t * t * (3 - 2 * t);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static V3 rgb(float r, float g, float b) => new V3(r, g, b) / 255;

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float dot(V3 a, V3 b) => a.x * b.x + a.y * b.y + a.z * b.z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 cross(V3 a, V3 b) => new V3(a.y * b.z - a.z * b.y, a.z * b.x - a.x * b.z, a.x * b.y - a.y * b.x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float length2(V3 v) => v.x * v.x + v.y * v.y + v.z * v.z;
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float length(V3 v) => sqrt(length2(v));
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 clamp(V3 v, float lo, float hi) => new V3(clampf(v.x, lo, hi), clampf(v.y, lo, hi), clampf(v.z, lo, hi));

        static readonly V3 up = new V3(0, 1, 0);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 norm(V3 v) => norm(v, up);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static V3 norm(V3 v, V3 fallback)
        {
            float l2 = length2(v);
            return l2 > 1e-12f ? v / sqrt(l2) : fallback;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float wrapAngle(float a)
        {
            float x = a;
            while (x > PI) x -= TAU;
            while (x < -PI) x += TAU;
            return x;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static byte ch(char c) => (byte)c;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static float hash01(int x, int y)
        {
            unchecked
            {
                uint h = (uint)x * 0x85EBCA6Bu;
                h ^= (uint)y * 0xC2B2AE35u;
                h ^= h >> 15;
                h *= 0x2C1B3C6Du;
                h ^= h >> 12;
                h *= 0x297A2D39u;
                h ^= h >> 15;
                return (h >> 8) / 16777216f;
            }
        }

        /// <summary>Value noise in [0, 1].</summary>
        public static float vnoise(float x, float y)
        {
            float xi = floor(x), yi = floor(y);
            float fx = x - xi, fy = y - yi;
            int ix = (int)xi, iy = (int)yi;
            float u = fx * fx * (3 - 2 * fx);
            float v = fy * fy * (3 - 2 * fy);
            float a = lerp(hash01(ix, iy), hash01(ix + 1, iy), u);
            float b = lerp(hash01(ix, iy + 1), hash01(ix + 1, iy + 1), u);
            return lerp(a, b, v);
        }

        /// <summary>Things further from the eye sink into the dark water.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float fog(float z) => clampf(1 - (z - 4.7f) * 0.3f, 0.3f, 1);
        [MethodImpl(MethodImplOptions.AggressiveInlining)] public static float armFog(float z) => clampf(1.04f - (z - 4.9f) * 0.36f, 0.36f, 1);

        public static readonly V3 lightDir = norm(new V3(-0.3f, 0.9f, 0.35f));
        /// <summary>The light the anemone's arms are shaded with comes more from the side,
        /// so that each arm is round rather than flat.</summary>
        public static readonly V3 sideLight = norm(new V3(-0.75f, 0.5f, 0.45f));

        public static readonly float[] Sides = { -1f, 1f };
    }

    /// <summary>Small deterministic generator (xorshift64*).</summary>
    public sealed class RNG
    {
        ulong s;

        public RNG(ulong seed)
        {
            unchecked { s = (seed + 0x9E3779B97F4A7C15UL) | 1; }
            for (int i = 0; i < 8; i++) next();
        }

        public ulong next()
        {
            unchecked
            {
                s ^= s >> 12;
                s ^= s << 25;
                s ^= s >> 27;
                return s * 2685821657736338717UL;
            }
        }

        public float uni() => (next() >> 40) / 16777216f;
        public float range(float a, float b) => a + (b - a) * uni();
        public int @int(int n) => (int)((next() >> 33) % (ulong)Math.Max(n, 1));

        public float normal()
        {
            float u = M.max(uni(), 1e-6f);
            float v = uni();
            return M.sqrt(-2 * M.log(u)) * M.cos(M.TAU * v);
        }
    }

    /// <summary>The eye of the scene. Screen space is the character grid: x in columns,
    /// y in rows (down), z is the distance along the view axis.</summary>
    public sealed class Camera
    {
        public V3 pos = new V3(0, 0.45f, 5.6f);
        public V3 right = new V3(1, 0, 0);
        public V3 up = new V3(0, 1, 0);
        public V3 fwd = new V3(0, 0, -1);
        public float focal = 100;  // rows per world unit at distance 1
        public float aspect = 2;   // cell height / cell width
        public float cx = 0;
        public float cy = 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public V3 project(V3 p)
        {
            V3 d = p - pos;
            float z = M.max(M.dot(d, fwd), 0.05f);
            float k = focal / z;
            return new V3(cx + M.dot(d, right) * k * aspect, cy - M.dot(d, up) * k, z);
        }
    }
}
