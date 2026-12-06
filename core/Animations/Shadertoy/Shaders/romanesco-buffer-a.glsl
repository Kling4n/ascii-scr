// 1202 B1 (Romanesco) by metaglsl, 2026
// https://www.shadertoy.com/view/sf2cRK, forked from 1202 B (Broccoli)
// License: Creative Commons Attribution-NonCommercial-ShareAlike 4.0 (CC BY-NC-SA 4.0)
// Buffer A: the romanesco, lit by a flickering lamp

#define V vec3
#define PI 3.14159265

const mat2 M    = mat2(5, 8, 8, -5);
const mat2 Minv = M / 89.;

float h11(float n) { return fract(sin(n * 230.6) * 43758.5453); }
vec3  h32(vec2 p) {
    vec3 q = fract(vec3(p.xyx) * vec3(0.1031, 0.103, .0973));
    q += dot(q, q.yxz + 33.33);
    return fract((q.xxy + q.yzz) * q.zyx);
}
float vnoise(float x) {
    float i = floor(x), f = fract(x);
    f = f * f * f * (f * (f * 6. - 15.) + 10.);
    return mix(h11(i), h11(i + 1.), f) * 2. - 1.;
}

vec3 buds(vec2 uv, float N) {
    vec2 g = fract(uv) * N, i = floor(g), f = fract(g);
    float d1 = 8., d2 = 8., id = 0.;
    for (int y = -1; y <= 1; y++)
    for (int x = -1; x <= 1; x++) {
        vec2 o = vec2(x, y);
        vec3 r = h32(mod(i + o, N) + N);
        vec2 v = o + .15 + .7 * r.xy - f;
        float d = dot(v, v);
        if (d < d1) { d2 = d1; d1 = d; id = r.z; }
        else if (d < d2) d2 = d;
    }
    float dome = sqrt(max(1. - d1 * 1.9, 0.));
    float edge = smoothstep(0., .28, sqrt(d2) - sqrt(d1));
    return vec3(dome * (.65 + .35 * id) * (.4 + .6 * edge), edge, id);
}

struct Hit {
    float d;
    float T;
    vec2  uv;
    float size;
};

Hit shape(V P) {
    float j = fract(iTime * 1.2), S = exp(j * .24566), l, a;
    V x = V(P.x, -P.z, P.y) / S;
    a = j * .352988;
    x.xz *= mat2(cos(a), sin(a), -sin(a), cos(a));

    Hit h = Hit(1e3, 0., vec2(0), 1.);
    float G = -1e3, D = 1.;

    for (int s = 0; s < 3; s++) {
        l = length(x) + 1e-6;
        a = acos(clamp(-x.y / l, -1.0, 1.0)) - .45;
        if (s > 0) {
            G = max(G, (l - 1.35) * S);
            D *= mix(.5, 1.12, smoothstep(1.25, .25, l));
        }
        vec2 uv = M * vec2(atan(x.z, x.x) / (2. * PI), log(l) / 2.732969);

        float d = max(l * sin(min(a, 1.57)) * S, G);
        if (d < h.d) h = Hit(d, D, uv, l * S * .29);

        vec2 y = fract(uv) - .5;
        vec2 p = M * y / 9.434;
        a = a / .29 - 1.05;
        S *= l * .29;
        x = V(p.x, .88 * a - .47 * p.y, .47 * a + .88 * p.y);
    }
    return h;
}

Hit map(V P, float px) {
    Hit h = shape(P);
    float amp = h.size * .05;
    if (h.d < amp * 2.5) {
        float fade = smoothstep(1., 3., h.size / 5. / px);
        float b = buds(h.uv, 9.).x;
        float fine = fade > .5 ? buds(h.uv + .37, 23.).x : 0.;
        h.d -= amp * mix(.45, b + .2 * fine, fade);
    }
    return h;
}

V normalAt(V p, float e, float px) {
    V n = V(0);
    for (int i = 0; i < 4; i++) {
        V k = V((((i + 3) >> 1) & 1), ((i >> 1) & 1), (i & 1)) * 2. - 1.;
        n += k * map(p + k * e, px).d;
    }
    return normalize(n);
}

float march(V ro, V rd, float t, float tmax, int steps, float pix, out Hit h, out float glow) {
    glow = 0.;
    for (int i = 0; i < steps; i++) {
        float px = pix * t;
        h = map(ro + rd * t, px);
        if (h.d < px * .7) return t;
        glow += exp(-min(h.d * 500., 60.));
        t += h.d * .6;
        if (t > tmax) return -1.;
    }
    return h.d < pix * t * 4. ? t : -1.;
}

float shadow(V ro, V rd, float tmax, float px) {
    float t = .006, s = 1.;
    for (int i = 0; i < 40; i++) {
        float d = shape(ro + rd * t).d;
        s = min(s, 14. * d / t);
        t += clamp(d * .8, .003, .08);
        if (s < .005 || t > tmax) break;
    }
    s = clamp(s, 0., 1.);
    return s * s * (3. - 2. * s);
}

V lampPos(float t) {
    V p = V(vnoise(t * .31) + .45 * vnoise(t * .83 + 7.),
            vnoise(t * .27 + 19.) + .45 * vnoise(t * .71 + 3.),
            vnoise(t * .22 + 41.));
    p = V(0, -.17, -.27) + p * V(.34, .22, .07);

    p += V(vnoise(t * 7.3), vnoise(t * 8.9 + 5.), vnoise(t * 6.1 + 9.)) * .006;
    return p;
}
float flicker(float t) {
    return 1. + .12 * vnoise(t * 9.) + .07 * vnoise(t * 23. + 4.) + .08 * vnoise(t * 2.3 + 8.);
}

V flame(V ro, V rd, float tmax, V L, float I) {
    float t = dot(L - ro, rd);
    if (t < 0. || (tmax > 0. && t > tmax)) return V(0);
    V q = ro + rd * t - L;
    q.y *= q.y > 0. ? .55 : 1.;
    float d = length(q);
    return I * (V(1., .78, .42) * 5. * exp(-d * d / 5e-5)
              + V(1., .42, .09) * .22 * exp(-d / .018)
              + V(1., .35, .06) * .018 / (1. + d * d * 90.));
}

V shade(V p, V rd, V n, Hit h, V L, float I, float px) {
    vec3 b = buds(h.uv, 9.), f = buds(h.uv + .37, 23.);
    float fade = smoothstep(1., 3., h.size / 5. / px);
    float bud  = mix(.5, b.x, fade);
    float edge = mix(.7, b.y, fade);
    float tip  = smoothstep(.2, 1.15, h.T);

    V alb = mix(V(.045, .095, .006), V(.36, .50, .045), tip);
    alb = mix(alb, V(.66, .74, .22), smoothstep(.7, 1.22, h.T) * (.55 + .45 * bud));
    alb *= .86 + .28 * b.z * fade + .14 * (1. - fade);
    alb = mix(alb, V(.62, .70, .30), fade * smoothstep(.6, 1., f.z) * .22);
    alb *= mix(.62, 1., edge) * (.9 + .18 * f.x * fade);

    float ao = clamp(h.T * .9, .12, 1.) * mix(.45, 1., bud);

    V toL = L - p;
    float r = length(toL);
    V l = toL / r, v = -rd, hv = normalize(l + v);
    V lamp = V(1., .76, .48) * I * .31 / (.04 + r * r);
    float sh = shadow(p + n * .003, l, r, px);

    float ndl = dot(n, l), ndv = max(dot(n, v), 0.), ndh = max(dot(n, hv), 0.);
    float diff = max((ndl + .25) / 1.25, 0.);
    float fres = .035 + .965 * pow(clamp(1. - dot(hv, v), 0., 1.0), 5.);

    float wet  = .5 + .9 * step(.72, f.z) * fade;
    float spec = (pow(ndh, 28.) * 1.1 + pow(ndh, 260.) * 11. * wet)
               * fres * 4. * max(ndl, 0.);

    V col = alb * diff * lamp * sh * 2.4;
    col += lamp * spec * sh * mix(.5, 1., edge);

    col += alb * V(1.2, 1.15, .45) * lamp * pow(clamp(dot(rd, l) * .5 + .5, 0., 1.), 3.) * bud * .6 * (.3 + .7 * sh);

    col += alb * ao * (V(.13, .17, .22) * (.55 - .45 * n.y) + V(.17, .12, .05) * (.5 - .5 * n.z));
    col += V(.07, .10, .12) * pow(clamp(1. - ndv, 0., 1.), 4.) * ao * .35;
    return col;
}

void mainImage(out vec4 o, vec2 c) {
    vec2 R = iResolution.xy, u = (c - .5 * R) / R.y;
    float t = iTime, w = t * 1.2;

    V ro = V(sin(w * .3) * .28, cos(w * .4) * .14 - .62, -.9),
      f  = normalize(V(0, -.075, .06) - ro),
      s  = normalize(cross(f, V(0, 1, 0))),
      rd = normalize(u.x * s + u.y * cross(s, f) + f * 3.2);

    V L = lampPos(t);
    float I = flicker(t), pix = 1. / (R.y * 3.2);

    V bg = V(.006, .0045, .004) * (1. - dot(u, u) * .6);
    V col = bg;
    Hit h; float glow;
    float dith = h32(c).x * .01;
    float d = march(ro, rd, .35 + dith, 3.5, 130, pix, h, glow);

    if (d > 0.) {
        V p = ro + rd * d;
        float px = pix * d;
        V n = normalAt(p, max(px * .6, 2e-4), px);
        col = shade(p, rd, n, h, L, I, px);

        V rr = reflect(rd, n);
        float F = .025 + .45 * pow(clamp(1. + dot(n, rd), 0., 1.), 5.);
        Hit h2; float g2;
        V q = p + n * .004;
        float d2 = march(q, rr, .004, 1.2, 45, pix * 4., h2, g2);
        V refl = bg;
        if (d2 > 0.) {
            V p2 = q + rr * d2;
            float px2 = pix * (d + d2) * 3.;
            refl = shade(p2, rr, normalAt(p2, max(px2, 6e-4), px2), h2, L, I, px2);
        }
        refl += flame(q, rr, d2, L, I);
        col += refl * F * clamp(h.T, 0., 1.);
        col = mix(bg, col, exp(-max(d - 1., 0.) * 1.4));
    }

    col += V(.20, .24, .05) * glow * .0006 * I;

    col *= 1.25 * (1. - .35 * dot(u, u));
    col = clamp((col * (2.51 * col + .03)) / (col * (2.43 * col + .59) + .14), 0., 1.);
    col = pow(col, V(1. / 2.2));
    o = vec4(col + (h32(c + fract(t) * 91.).x - .5) / 255., 1);
}
