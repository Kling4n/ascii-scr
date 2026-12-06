// 1202 B1 (Romanesco) by metaglsl, 2026
// https://www.shadertoy.com/view/sf2cRK, forked from 1202 B (Broccoli)
// License: Creative Commons Attribution-NonCommercial-ShareAlike 4.0 (CC BY-NC-SA 4.0)
// Image: Buffer A on iChannel0, blurred toward the edges

void mainImage(out vec4 o, vec2 c) {
    vec2 R = iResolution.xy;
    vec2 q = abs(c / R * 2. - 1.);
    float edge = smoothstep(.45, 1., pow(dot(q * q, q * q), .25));
    float radius = 10. * edge * R.y / 500.;
    if (radius <= 0.) {
        o = vec4(texelFetch(iChannel0, ivec2(c), 0).rgb, 1);
        return;
    }

    vec3 sum = vec3(0);
    float total = 0.;
    for (int i = 0; i < 96; i++) {
        float f = (float(i) + .5) / 96.;
        float a = float(i) * 2.39996;
        float w = exp(-2. * f);
        vec2 p = c + radius * sqrt(f) * vec2(cos(a), sin(a));
        sum += w * texture(iChannel0, p / R).rgb;
        total += w;
    }
    o = vec4(sum / total, 1);
}
