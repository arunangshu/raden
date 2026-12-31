#include "common.hlsli"
static float gT = 1e4; // ray distance, so the floor knows what stands in front of it
struct V2 { float4 p : SV_Position; float2 uv : TEXCOORD; };
#ifndef WORLD
#define WORLD 0
#endif

float3 disc(float3 rd, out float2 q, out float r) { float3 z = SunDir.xyz, x = normalize(cross(float3(0, 1, 0), z)), y = cross(z, x); float d = dot(rd, z); q = float2(dot(rd, x), dot(rd, y)) / max(d, .001) / SunDir.w; r = d > 0 ? length(q) : 99; return z; }

// Spectrum corona: fine gold needles, mirrored left/right, long where the band is loud.
float3 corona(float2 q, float r, float3 col) { float a = atan2(q.x, q.y), s = abs(a) / PI; const float N = 90; float id = floor(s * N), f = frac(s * N) - .5; float v = Spec((id + .5) / N * .86 + .02); float len = .05 + pow(v, .85) * (.95 + .35 * Beat.z); float w = .5 * smoothstep(.34, .20, abs(f)); float e = saturate((r - 1.055) * 30) * smoothstep(1.06 + len, 1.03 + len, r); float dots = exp(-pow((r - 1.085 - len) * 60, 2)) * smoothstep(.3, .1, abs(f)); return col * (w * e * (.45 + 1.7 * v) + dots * 1.8 * (.3 + v)) * (1 - .55 * Show.y); }

float3 stars(float2 s, float dens) { float3 c = 0; float2 sc = float2(cos(min(s.y, 1.2)), 1); static const float G[3] = { 36, 88, 210 }; [unroll] for (int k = 0; k < 3; k++) { float2 g = float2(s.x * sc.x, s.y) * G[k], i = floor(g), f = frac(g) - .5, r = h22(i + k * 17.3); float d = length(f - (r - .5) * .7), px = 2 * CamF.w * Res.w * G[k]; float mag = r.y * r.y * r.y; float w = max(G[k] * .00034 * (1 + 1.6 * mag), px * .55), e = saturate(G[k] * .0005 / max(px * .55, 1e-4)); float on = step(1 - (k == 0 ? .13 : k == 1 ? .16 + .12 * dens : .10 + .62 * dens), h21(i + 3.1 + k * 9)); c += on * exp(-d * d / (w * w)) * (.72 + .28 * sin(T.x * (.6 + 2.2 * r.x) + r.y * 40)) * lerp(float3(.70, .84, 1), float3(1, .82, .60), r.x * r.x) * (k == 2 ? .16 + .5 * mag : .30 + 2.6 * mag) * lerp(.5, 1, e); } return c; }
float3 aurora(float3 rd, float3 lo, float3 hi) { float az = atan2(rd.x, -rd.z), swell = .65 + .55 * Lv1.z; float3 c = 0;
    [unroll] for (int k = 0; k < 3; k++) { float x = az * (1.1 + .25 * k) + k * 2.3; float bend = fbm(float2(x * .8 + T.x * .016, k * 7.1 + T.x * .010)); float y0 = .27 + .11 * k + .34 * (bend - .45) + .04 * sin(x * 2.1 + T.x * .11); float d = rd.y - y0; float fold = fbm(float2(x * 2.4 - T.x * .03, k + 3.3)); float ray = .45 + .75 * pow(vnoise(float2(x * 21 + fold * 9, T.x * .22 + k * 5)), 1.4); float cur = smoothstep(-.028, .018, d) * exp(-max(d, 0) * (4.6 + 2.2 * k)) * ray * smoothstep(.16, .52, fold); c += lerp(lo, hi, saturate(d * 3.2)) * cur * (1.0 - .2 * k) * swell; } return c; }

#if WORLD != 2
#if WORLD == 0
#define SKYW 4096.0
#else
#define SKYW 8192.0
#endif
// ---------- photographed skies and landscapes built from real elevation data
float pixAng() { return 2 * CamF.w * Res.w; }
float3 cubic(Texture2D t, float2 uv, float2 dim, float lod) { if (lod > .01) return t.SampleLevel(Pan, uv, lod).rgb; float2 p = uv * dim, c = floor(p - .5) + .5, f = p - c; float2 w0 = f * (-.5 + f * (1 - .5 * f)), w1 = 1 + f * f * (-2.5 + 1.5 * f), w2 = f * (.5 + f * (2 - 1.5 * f)), w3 = f * f * (-.5 + .5 * f), w12 = w1 + w2; float2 a = (c - 1) / dim, b = (c + w2 / w12) / dim, d = (c + 2) / dim; float4 s = float4(t.SampleLevel(Pan, float2(b.x, a.y), 0).rgb, 1) * w12.x * w0.y + float4(t.SampleLevel(Pan, float2(a.x, b.y), 0).rgb, 1) * w0.x * w12.y + float4(t.SampleLevel(Pan, b, 0).rgb, 1) * w12.x * w12.y + float4(t.SampleLevel(Pan, float2(d.x, b.y), 0).rgb, 1) * w3.x * w12.y + float4(t.SampleLevel(Pan, float2(b.x, d.y), 0).rgb, 1) * w12.x * w3.y; return max(s.rgb / s.a, 0); }
float3 skyTex(float az, float el, float lod) { float2 uv = float2(az / TAU + .5, 1 - el / (PI / 2)); return cubic(SkyT, uv, float2(SKYW, SKYW / 4), lod); }
// clouds drift: two copies slide and fade into each other, so they move for ever without the sun moving with them
float3 skyMove(float az, float el, float lod, float amt, float per) { float p = T.x / per, a = frac(p), b = frac(p + .5), w = abs(a * 2 - 1); float2 d = float2(1, -.10) * amt * smoothstep(0, .22, el); float3 A = skyTex(az + (a - .5) * d.x, el + (a - .5) * d.y, lod), B = skyTex(az + (b - .5) * d.x, el + (b - .5) * d.y, lod); return lerp(A, B, w); }
#if WORLD == 0
static const float FOGL = 34000; static const float3 LIT = float3(.52, .52, .52), LAMP = float3(1, .62, .30);
float3 grade(float3 t, float az, float el, float lod) { float l = dot(t, float3(.3, .5, .2)) / .135; float3 tint = lerp(float3(.55, .74, 1.10), t / max(dot(t, float3(.3, .5, .2)), 1e-3), .45); float3 c = tint * (pow(max(l - .55, 0), 1.9) * .046); c += lerp(float3(.017, .040, .068), float3(.0025, .0065, .019), smoothstep(-.02, .75, sqrt(saturate(el)))); return c; }
float3 skyAt(float az, float el, float lod) { return grade(skyTex(az, el, lod), az, el, lod); }
#elif WORLD == 1
static const float FOGL = 30000; static const float3 LIT = float3(.42, .27, .27), LAMP = float3(1, .55, .22);
float3 grade(float3 t, float az, float el, float lod) { float l = dot(t, float3(.3, .55, .15)); float cl = smoothstep(.72, 1.25, t.r / max(t.b, 1e-3)); float s = exp(-(az * az * 2.6 + (el - .15) * (el - .15) * 26)); float up = sqrt(saturate(el / 1.1)); float3 sk = lerp(lerp(float3(.30, .060, .060), float3(.95, .26, .060), s), float3(.022, .014, .060), smoothstep(.12, .72, up)); float3 co = lerp(float3(.21, .026, .058), float3(1.10, .27, .060), saturate(s * 1.25 + .05 * l)); float lc = l / (1 + .22 * l); float3 c = lerp(sk * (.45 + .45 * min(l, 1.5)), co * pow(lc, 1.35) * .92, cl * smoothstep(.0, .10, el + .05)); return c * .50; }
float3 skyAt(float az, float el, float lod) { return grade(skyMove(az, el, lod, .030, 50), az, el, lod); }
#elif WORLD == 3
static const float FOGL = 8500; static const float3 LIT = float3(.30, .38, .46), LAMP = float3(1, .7, .4);
float3 grade(float3 t, float az, float el, float lod) { float l = dot(t, float3(.3, .55, .15)) / 1.45; float3 c = lerp(float3(.020, .036, .052), float3(.105, .150, .180), pow(saturate(l * .72), 2.0)); float gap = exp(-(az * az * 3.5 + (el - .26) * (el - .26) * 16)); c += float3(.34, .30, .20) * gap * pow(l, 2.2) * .62; return c; }
float3 skyAt(float az, float el, float lod) { return grade(skyMove(az, el, lod, .16, 26), az, el, lod); }
#elif WORLD == 5
static const float FOGL = 15000; static const float3 LIT = float3(.46, .44, .44), LAMP = float3(1, .52, .18);
float3 grade(float3 t, float az, float el, float lod) { float l = dot(t, float3(.21, .72, .07)); float s = exp(-(az * az * 1.0 + (el - .10) * (el - .10) * 7)), up = sqrt(saturate(el / 1.2)); float3 h = lerp(lerp(float3(.66, .22, .17), float3(1.30, .56, .15), s), float3(.105, .080, .245), smoothstep(.30, .86, up)); h = lerp(h, float3(1.25, .30, .10), exp(-el * 11) * .45); float lc = l / (1 + .42 * l); return h * pow(lc, 1.30) * lerp(.31, .20, up); }
float3 skyAt(float az, float el, float lod) { return grade(skyMove(az, el, lod, .024, 70), az, el, lod); }
#elif WORLD == 6
static const float FOGL = 5200; static const float3 LIT = float3(.42, .46, .44), LAMP = float3(.30, .65, 1);
float3 grade(float3 t, float az, float el, float lod) { float l = dot(t, float3(.21, .72, .07)); float3 c = lerp(float3(.0045, .0095, .0125), float3(.060, .098, .092), pow(saturate(l * 1.05), 2.1)); float gap = exp(-(az * az * 3.2 + (el - .42) * (el - .42) * 7)); return c + float3(.17, .27, .205) * gap * pow(min(l, 1.8), 2.0) * .55; }
float3 skyAt(float az, float el, float lod) { return grade(skyMove(az, el, lod, .055, 44), az, el, lod); }
#else
static const float FOGL = 26000; static const float3 LIT = float3(.20, .18, .27), LAMP = float3(1, .66, .34);
float3 grade(float3 t, float az, float el, float lod) { float3 c = t * .046; float l = dot(c, float3(.3, .55, .15)); c = lerp(l.xxx, c, 1.7); c = max(c, 0) * lerp(float3(1.0, .66, .62), float3(.34, .42, 1.0), smoothstep(.02, .55, el)); c = c / (1 + l * 1.1); return c + float3(.003, .004, .014); }
float3 skyAt(float az, float el, float lod) { return grade(skyMove(az, el, lod, .022, 60), az, el, lod); }
#endif
float3 pulseRings(float2 q, float r) { float3 c = 0; float a = atan2(q.x, q.y); [unroll] for (int k = 0; k < 4; k++) { float rr = 1.12 + Rg[k] * 3.4; float w = 13 / (1 + Rg[k] * 1.6); float dash = .35 + .65 * smoothstep(.30, .22, abs(frac(a * 48 / TAU + k * .5) - .5)); c += (GOLD * exp(-pow((r - rr) * w, 2)) * dash + ColA.rgb * exp(-pow((r - rr) * w * .4, 2)) * .22) * Rs[k] * exp(-Rg[k] * 2.6); } return c * smoothstep(.42, .75, Show.x); }

// a loose flock crossing the light: bats that flutter, or ibises that glide
float flock(float az, float el, float2 mid, float size, float rate, float beat) { float m = 0; [unroll] for (int k = 0; k < 9; k++) { float3 h = h31(k * 4.7 + 1.9); float t = T.x * rate * (.8 + .4 * h.x) + h.y * 9; float2 c = mid + float2((frac(t * .055 + h.z) - .5) * 1.7, .10 * sin(t * .9 + h.x * 20) + (h.y - .5) * .30); float2 q = (float2(az, el) - c) / (size * (.65 + .7 * h.z)); if (abs(q.x) > 1.2 || abs(q.y) > 1.2) continue; float fl = sin(t * beat + h.x * 30), x = abs(q.x); float wing = fl * .55 * x - .35 * x * x * fl + .10 * sin(x * 9) * x; float th = .20 * (1 - x) * (1 - x * .3) + .05; m = max(m, smoothstep(th, th * .6, abs(q.y - wing)) * step(x, 1)); m = max(m, smoothstep(.20, .13, length(q * float2(1, .75)))); } return m; }
float3 Env(float3 ro, float3 rd) {
    float el = asin(clamp(rd.y, 0, 1)), az = atan2(rd.x, -rd.z); float pa = pixAng(); float ls = max(log2(pa * SKYW / TAU), 0), ll = max(log2(pa * 16384 / TAU), 0); float2 q; float r; disc(rd, q, r); float3 c = skyAt(az, el, ls); float needles = smoothstep(.50, .85, Show.x);
#if WORLD == 0
    float dim = 1 - .75 * exp(-r * .22); c *= dim; { float mw = saturate(dot(skyTex(az, el, max(ls, 2)), float3(.3, .5, .2)) / .135 - .80); c += stars(float2(az, el), mw) * smoothstep(.06, .34, rd.y) * (.60 + .40 * Show.y) * smoothstep(1.1, 4.0, r); } c += aurora(rd, float3(.05, .62, .44), float3(.30, .16, .85)) * .42 * Show.y * smoothstep(1.0, 2.4, r);
    // a shooting star every few breaths
    { float n = floor(T.x / 7), f = T.x - n * 7; float3 h = h31(n * 3.7 + 1.3); if (h.z > .30 || Show.y > .5) { float2 s0 = float2((h.x - .5) * 2.4, .38 + .35 * h.y), dv = normalize(float2(h.x > .5 ? -1 : 1, -.30 - .25 * h.z)), p = float2(az, el) - s0; float x = dot(p, dv), y = dot(p, float2(-dv.y, dv.x)); float hd = f * 1.15; float tail = hd - x; c += float3(.85, .95, 1) * exp(-pow(y / max(pa * .9, .0007), 2)) * step(0, tail) * exp(-tail * 13) * smoothstep(.62, .35, f) * smoothstep(0, .04, x + .02) * 1.6; } }
    float3 halo = SunCol.rgb * (.13 / (1 + r * r * 1.4) + .034 * exp(-r * .55)); float3 ir = .5 + .5 * cos(TAU * ((r - 1) * .62 + float3(.02, .36, .68))); halo += ir * exp(-(r - 1) * 1.15) * .055 * (.7 + 1.2 * Lv0.y) * step(1, r); // the coloured ring that thin cloud draws around a bright moon
    c += halo; float edge = saturate((1 - r) / (pa / SunDir.w) + .5); if (edge > 0) { float3 m = MoonT.SampleLevel(Lin, q * float2(-.5, -.5) + .5, max(log2(pa / SunDir.w * 1024), 0)).rgb; float3 ms = pow(m, 1.35) * float3(1.0, .97, .90) * 2.5 * (.93 + .07 * sqrt(saturate(1 - r * r))); ms *= 1 + .30 * Beat.z * Show.x; c = lerp(c, ms, edge); }
    c += corona(q, r, GOLD * 1.3) * needles + pulseRings(q, r);
#elif WORLD == 1
    c += SunCol.rgb * (.30 / (1 + r * r * .55) + .035 * exp(-r * .16)); float edge = saturate((1 - r) / (pa / SunDir.w) + .5); c = lerp(c, lerp(float3(2.6, .50, .10), float3(3.0, 1.10, .28), saturate(q.y * .5 + .5)) * (1 + .4 * Beat.z * Show.x), edge * .92); c += corona(q, r, float3(1, .42, .14) * 1.1) * needles + pulseRings(q, r);
#elif WORLD == 3
    { // lightning: forked gold, and the clouds around it light up from inside
        float n = floor(T.z), on = Ev.y * step(.55, h11(n)) + Ev.z; float bx = (h11(n + .3) - .5) * 2.0; float2 s = float2(az, el); float cl = dot(c, 1); float gl = exp(-((az - bx) * (az - bx) * 2.2 + (el - .42) * (el - .42) * 5)); float3 li = float3(.55, .70, 1.0) * gl * cl * cl * 13 * on + lerp(float3(.40, .55, .85), GOLD, .35) * cl * cl * 1.5 * Beat.z * Show.x * vnoise(s * float2(3, 5) + n); c += li / (1 + 2.6 * dot(li, float3(.3, .5, .2))); /* the clouds light up but never bleach out */
        float path = bx + (fbm(float2(el * 9, n)) - .5) * .55 + (vnoise(float2(el * 60, n * 3)) - .5) * .045; float br = path + (el - .30) * (h11(n + .7) - .5) * 2.2 + (vnoise(float2(el * 34, n * 7)) - .5) * .06; float w = max(pa * .8, .0007); float core = w / (abs(az - path) + w * .55), fork = w / (abs(az - br) + w * .55) * step(el, .30) * .55; float3 bc = lerp(float3(.8, .9, 1), GOLDPALE, .55); c += bc * (core * core * 7 + core * .5 + fork * fork * 5 + fork * .25) * on * smoothstep(.62, .45, el) * step(.12, on); }
    c += pulseRings(q, r) * .8;
#elif WORLD == 5
    c += stars(float2(az, el), 0) * smoothstep(.45, .90, rd.y) * .55; c += SunCol.rgb * (.24 / (1 + r * r * .42) + .030 * exp(-r * .13)); { float edge = saturate((1 - r) / (pa / SunDir.w) + .5); c = lerp(c, lerp(float3(2.8, .85, .16), float3(3.4, 1.75, .50), saturate(q.y * .5 + .5)) * (1 + .35 * Beat.z * Show.x), edge * .94); } c *= 1 - .80 * flock(az, el, float2(.20, .34), .016, .55, 6);
    { float ra = atan2(q.x, q.y), ray = pow(saturate(vnoise(float2(ra * 5.0, T.x * .05)) * 1.1 - .15), 2.2) * exp(-r * .10) * smoothstep(1, 3.5, r); c += float3(1, .55, .18) * ray * (.10 + .22 * Lv1.z * Show.x); } c += corona(q, r, GOLD * 1.25) * needles + pulseRings(q, r);
#elif WORLD == 6
    { float cl = smoothstep(.30, 1.05, dot(skyTex(az, el, max(ls, 3)), float3(.21, .72, .07))); c += stars(float2(az, el), 0) * (1 - cl) * smoothstep(.15, .5, rd.y) * .30; float edge = saturate((1 - r) / (pa / SunDir.w) + .5); if (edge > 0) { float3 m = MoonT.SampleLevel(Lin, q * float2(-.5, -.5) + .5, max(log2(pa / SunDir.w * 1024), 0)).rgb; float veil = smoothstep(.30, .72, fbm(float2(az * 7 + T.x * .018, el * 15 - T.x * .006))); c = lerp(c, pow(m, 1.35) * float3(.86, 1.0, .84) * 2.3 * lerp(1, .30, veil) + c * .5, edge); } c += SunCol.rgb * (.085 / (1 + r * r * .9) + .024 * exp(-r * .42)); }
    c *= 1 - .92 * flock(az, el, float2(0, .33), .021, 1.5, 15); { float n = floor(T.z), on = Ev.z; float bx = (h11(n + .3) - .5) * 1.6; c += float3(.35, .60, .75) * exp(-((az - bx) * (az - bx) * 2.4 + (el - .35) * (el - .35) * 6)) * on * .35; } // a silent flash behind the clouds
    c += pulseRings(q, r) * .6;
#else
    c += stars(float2(az, el), 0) * smoothstep(.30, .75, rd.y) * .45 * (.4 + .6 * Show.y); { float edge = saturate((1 - r) / (pa / SunDir.w) + .5); if (edge > 0) { float3 n = float3(-q.x, q.y, sqrt(saturate(1 - r * r))); float lit = smoothstep(-.03, .16, dot(n, normalize(float3(.60, -.62, -.42)))); float3 m = MoonT.SampleLevel(Lin, q * float2(-.5, -.5) + .5, max(log2(pa / SunDir.w * 1024), 0)).rgb; c += (m * float3(1, .94, .82) * (lit * 2.8 + .035)) * edge; } c += SunCol.rgb * .05 * exp(-max(r - .8, 0) * .7); } c += corona(q, r, GOLDPALE * 1.1) * needles * .9 + pulseRings(q, r);
#endif
    float3 hz = skyAt(az, max(el, .055), max(ls, 6.2)); // the air takes the colour of the sky low above the horizon
    float glow = exp(-az * az * 2.6); float3 fogc = hz * .92 + SunCol.rgb * glow * .035;
    float3 town = 0; float v = 1 - el / (PI / 8); if (v > 0) { float2 uv = float2(az / TAU + .5, v); float4 b = LandB.SampleLevel(Pan, uv, ll); float a = LandA.SampleLevel(Pan, uv, ll).a; if (a > .002) { float3 k = cubic(LandA, uv, float2(16384, 1024), ll) ; float D = 300 * exp2(b.r * 7), alt = b.b * b.b; float3 L = k * LIT * (.85 + .3 * Lv1.z); L += pow(b.g, 2) * (lerp(ColA.rgb, GOLDPALE, .5) * Show.z * 1.5 + float3(.6, .75, 1) * (WORLD == 3 ? Ev.y * step(.55, h11(floor(T.z))) * .9 + Ev.z : 0));
            // on energetic beats a line of gold climbs the slopes like the seams of mended porcelain
            float wv = Rg.x * .95; L += GOLD * (exp(-pow((alt - wv) * 34, 2)) * .55 + exp(-max(wv - alt, 0) * 9) * step(alt, wv) * .05) * Rs.x * exp(-Rg.x * 1.4) * smoothstep(.55, .85, Show.x) * (.3 + b.g);
            float f = 1 - exp(-D / FOGL); float n = fbm(float2(az * 5 + T.x * .008, el * 26 - T.x * .004)); float low = exp(-alt * 17) * smoothstep(.30, .75, n); f = saturate(f + low * (.42 + .30 * Show.y)); 
#if WORLD == 3
            f = saturate(f + smoothstep(.42, .80, fbm(float2(az * 3.2 + T.x * .03, el * 9 + 7 - T.x * .012))) * (.35 + .55 * smoothstep(.12, .30, el)));
#endif
            L = lerp(L, fogc, f); float lamp = -log(max(1 - b.a * .985, .01)); float2 id = floor(uv * float2(16384, 1024) / 6); float tw = .75 + .25 * sin(T.x * (1 + 3 * h21(id)) + h21(id + 5) * 40); town = a * lerp(LAMP, lerp(float3(1, .92, .80), ColA.rgb, step(.8, h21(id + 9)) * .7), h21(id + 2) * .8) * lamp * tw * (.75 + 2.2 * Spec(h21(id + 11) * .8) * Show.x) * (WORLD == 4 ? 1.7 : WORLD == 5 ? 1.5 : 1.1); c = lerp(c, L, a); } }
    float mist = exp(-el * 42) * (.35 + .65 * fbm(float2(az * 7 + T.x * .010, el * 40 - T.x * .006))); c = lerp(c, fogc * 1.05, mist * (.55 + .30 * Show.y)); return c + town * (1 - .55 * mist); } // lights still shine through the mist

#else
// ---- WORLD 2, KAIDEN: the inside of an endless shell, raymarched
float mapH(float3 p, out float rib, out float ang) { float zz = p.z + .55 * sin(p.z * .11); ang = atan2(p.x, p.y + 1.2); float tw = ang + p.z * .035; float cell = abs(frac(zz / 3.2) - .5) * 2; rib = smoothstep(.72, 1, cell); float fl = abs(sin(tw * 9)); float R = 6.3 + .55 * sin(p.z * .16) + (.25 + .25 * Lv0.x) * sin(p.z * .5 - T.x * 1.2) - .85 * rib - .38 * pow(fl, .6) * (1 - rib * .7); float r = length(float2(p.x, (p.y + 1.2) * .86)); return (R - r) * .72; }
float colm(float3 p) { float3 q = p; q.x = abs(q.x) - 3.55; q.z = q.z - 6.4 * round(q.z / 6.4); float a = atan2(q.z, q.x); float r = .24 + .045 * abs(sin(a * 4 + p.y * 2.6)) + .16 * exp(-max(p.y, 0) * 3.2) + .20 * exp((p.y - 5.2) * 1.8); return (length(q.xz) - r) * .7; }
float map(float3 p) { float a, b; return min(mapH(p, a, b), colm(p)); }
float3 Env(float3 ro, float3 rd) {
    float travel = Hero.w; float3 o = ro; o.z -= travel; float t = o.y < 0 && rd.y > .001 ? -o.y / rd.y + .02 : .3, d = 0; [loop] for (int i = 0; i < 88; i++) { d = map(o + rd * t); if (d < .0012 * t || t > 78) break; t += d; } gT = t; float2 q; float r; disc(rd, q, r); float3 far = SunCol.rgb * ((.80 - .32 * Show.y) / (1 + r * r * 2.4) + .05) * (.75 + .35 * Beat.x) + SkyHor.rgb * .35; if (t > 78) return far;
    float3 p = o + rd * t; float2 e = float2(.0025 * (1 + t * .15), 0); float3 n = normalize(float3(map(p + e.xyy) - map(p - e.xyy), map(p + e.yxy) - map(p - e.yxy), map(p + e.yyx) - map(p - e.yyx))); float rib, ang; float hs = mapH(p, rib, ang); bool pil = colm(p) < hs; float nv = saturate(-dot(n, rd)); float ribId = round(p.z / 3.2 - .5); float seam;
    float2 uv = pil ? float2(atan2(p.z - 6.4 * round(p.z / 6.4), abs(p.x) - 3.55) * .8, p.y * 1.6) : float2(ang * 4.6, p.z * .9); float3 al = raden(uv * 1.35, nv, T.x * .03 + p.z * .015 + Music.x * .5, seam); float ao = saturate(map(p + n * .35) / .25) * .6 + .4; float3 L = normalize(float3(0, 1.8, -26) - (p + float3(0, 0, travel) )); float dif = saturate(dot(n, L)) * .8 + .2;
    float3 c = al * al * SunCol.rgb * dif * ao * .50; float3 rf = reflect(rd, n); c += al * pow(saturate(dot(rf, SunDir.xyz)), 14) * SunCol.rgb * 1.6; c += nacre(1 - nv, 2.2) * pow(1 - nv, 3) * .5 * SunCol.rgb; c *= .55 + .45 * smoothstep(0, 1.5, p.y + .4);
    // gold ribs carry the spectrum away down the hall; every rib is a slightly older moment
    float age = abs(p.z + travel) * .035; float band = pil ? saturate(p.y / 6) : saturate(abs(ang) / 2.4); float v = SpecH(band * .85, age); c += GOLD * (rib * !pil) * (.10 + 3.2 * v * v) * (.4 + .6 * nv); c += GOLD * seam * (.12 + 1.5 * SpecH(.1, age)) * .8; if (pil) c += lerp(GOLD, ColA.rgb, .5) * pow(saturate(1 - abs(p.y - 6 * SpecH(frac(ribId * .13), age) - .2) * 5), 2) * 1.6 * (1 - .75 * Show.y);
    float fog = 1 - exp(-t * .017); return lerp(c, far * .75, fog); }
#endif

float4 PS(V2 i) : SV_Target {
    [branch] if (Wipe.y != 0 && Wipe.y * wipeAt(i.uv) > .05) return 0; // the other world is shown here
    float2 n = float2(i.uv.x * 2 - 1, 1 - i.uv.y * 2); float3 rd = normalize(CamF.xyz + CamR.xyz * n.x * CamF.w * CamR.w + CamU.xyz * n.y * CamF.w), ro = CamPos.xyz; if (CamPos.w < 0) { ro.y = -ro.y; rd.y = -rd.y; }
#if WORLD != 2
    if (rd.y < 0) rd.y = -rd.y; // everything below the horizon is covered by water
#endif
    float3 c = max(Env(ro, rd), 0); return float4(c, gT); }
