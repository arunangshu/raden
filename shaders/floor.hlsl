#include "common.hlsli"
Texture2D Mirror : register(t0); Texture2D<float2> Sim : register(t1); Texture2D EnvT : register(t2);
#ifndef WORLD
#define WORLD 0
#endif
struct VO { float4 p : SV_Position; float3 w : TEXCOORD; };
VO VS(uint id : SV_VertexID) { VO o; float2 q = float2(id & 1, id >> 1) * 2 - 1; o.w = float3(q.x * 220, 0, -q.y * 220) + float3(CamPos.x, 0, CamPos.z); o.p = mul(float4(o.w, 1), VP); return o; }
static const float SIM = 14.0; // metres covered by the ripple simulation
float simH(float2 xz) { float2 uv = xz / SIM + .5; return Sim.SampleLevel(Lin, uv, 0).x; }
Texture2D<float> MirD : register(t3);
float linZ(float d) { return .05 * 400 / (400 - d * (400 - .05)); }
#if WORLD != 2
#if WORLD == 0
static const float WIND = .030; static const float3 DEEP = float3(.0030, .0105, .0165), GLINT = float3(.80, .93, 1.0) * .9;
#elif WORLD == 1
static const float WIND = .034; static const float3 DEEP = float3(.0190, .0080, .0110), GLINT = float3(1, .42, .13) * 2.2;
#elif WORLD == 3
static const float WIND = .088; static const float3 DEEP = float3(.0050, .0125, .0160), GLINT = float3(.8, .85, .75) * .5;
#elif WORLD == 5
static const float WIND = .024; static const float3 DEEP = float3(.0240, .0135, .0120), GLINT = float3(1, .52, .16) * 2.2;
#elif WORLD == 6
static const float WIND = .013; static const float3 DEEP = float3(.0022, .0062, .0066), GLINT = float3(.72, .95, .84) * .8;
#else
static const float WIND = .030; static const float3 DEEP = float3(.0070, .0080, .0180), GLINT = float3(1, .62, .34) * .8;
#endif
float2 drops(float2 p, float t, float cell) { float2 s = 0; float2 g = p / cell, i0 = floor(g); [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++) { float2 i = i0 + float2(x, y); float2 h = h22(i + 7.7); float ph = t * (1.1 + .6 * h.x) + h.y * 7; float2 c = i + .5 + (h22(i + floor(ph) * 3.1) - .5) * .8, d = g - c; float r = length(d), f = frac(ph); float w = (r - f * .95) * 17; s += d / max(r, .02) * sin(w) * exp(-w * w * .16) * (1 - f) * (1 - f); } return s; } // rings of falling rain
float4 PS(VO i) : SV_Target {
    [branch] if (Wipe.y != 0 && Wipe.y * wipeAt(i.p.xy * Res.zw) > 0) return 0;
    float3 v = CamPos.xyz - i.w; float dist = length(v); v /= dist; float2 xz = i.w.xz; float t = T.x; float2 hv = xz - Hero.xz; float hr = length(hv);
    // ripples she makes, from the simulation
    float e = SIM / 512.0; float2 g = float2(simH(xz + float2(e, 0)) - simH(xz - float2(e, 0)), simH(xz + float2(0, e)) - simH(xz - float2(0, e))) / (2 * e); float2 uv = xz / SIM; float edge = smoothstep(.5, .40, max(abs(uv.x), abs(uv.y))); g *= edge;
    // wind: three sizes of real wave spectrum crossing each other, in patches of still and ruffled water
    float2x2 R1 = rot(1.15), R2 = rot(-2.1); float4 a = WavT.Sample(Ani, xz / 3.3 + float2(.050, .021) * t), b = WavT.Sample(Ani, mul(R1, xz) / 10.7 + float2(-.031, .016) * t), c3 = WavT.Sample(Ani, mul(R2, xz) / 1.23 + float2(.09, -.05) * t);
    float pat = smoothstep(.36, .66, fbm(xz * float2(.030, .062) + float2(t * .011, 3))); float amp = WIND * (.75 + .9 * Lv0.x * Show.x) * lerp(.28, 1.25, pat) * lerp(.22, 1, smoothstep(1.2, 8, hr)) * lerp(1, .72, Show.y);
    float2 S = (a.xy * .52 + mul(b.xy, R1) * .62 + mul(c3.xy, R2) * .30) * amp; float var = amp * amp * (.27 * max(a.z - dot(a.xy, a.xy), 0) + .38 * max(b.z - dot(b.xy, b.xy), 0) + .09 * max(c3.z - dot(c3.xy, c3.xy), 0)) + 2e-6; float sg = sqrt(var);
#if WORLD == 3
    { float nr = exp(-dist * .11); S += (drops(xz, t, .34) + drops(xz + 3.3, t * 1.13, .21)) * .085 * nr; var += .0009 * (1 - nr); sg = sqrt(var); }
#endif
    // rings of light sent out by the beat: a low swell that carries its own glow
    float3 ring = 0; float2 rd2 = hv / max(hr, .05); [unroll] for (int k = 0; k < 4; k++) if (Rs[k] > .003) { float sp = lerp(1.5, 6.8, smoothstep(.30, .62, Show.x)); float rr = .55 + Rg[k] * sp, w = lerp(3.4, 6.5, Show.x) / (1 + Rg[k] * .55), x = (hr - rr) * w; float env = exp(-x * x) * Rs[k] * exp(-Rg[k] * lerp(.75, 1.9, Show.x)); S += rd2 * x * env * .11; float an = atan2(hv.x, -hv.y); float sp2 = lerp(1, .25 + 2.6 * Spec(abs(an) / PI * .8 + .02), Show.x); float crestL = exp(-x * x * 7) * Rs[k] * exp(-Rg[k] * lerp(.75, 1.9, Show.x)); ring += lerp(ColA.rgb, GOLD, k & 1 ? .85 : .35) * (env * env * sp2 * .8 + crestL * sp2 * 1.5); }
    S += g; float3 n = normalize(float3(-S.x, 1, -S.y)); float2 vh = normalize(v.xz + 1e-5), side = normalize(CamR.xz + 1e-5);
    // reflection: slopes shift it far more up and down than sideways, which is what draws light out into long broken columns
    float2 suv = i.p.xy * Res.zw; float zf = dot(-v, CamF.xyz) * dist, nt = dot(n.xz, vh), ns = dot(n.xz, side); float zm = linZ(MirD.SampleLevel(Pnt, suv, 0)); float par = saturate(1 - zf / zm); float2 sc = float2(max(v.y, .05) / (CamF.w * CamR.w), 1 / CamF.w); float2 off = float2(ns * sc.x, (nt + sg * .55) * sc.y); off = clamp(off, -.16, .16); zm = linZ(MirD.SampleLevel(Pnt, saturate(suv + off * par), 0)); off *= max(par, saturate(1 - zf / zm)); par = max(par, .05);
    float room = saturate((1 - suv.y) * 6) ; off.y = off.y > 0 ? off.y * room : off.y; float spread = min(sg * 1.25 * sc.y * par, .10); float lod = clamp(log2(1 + spread * Res.y * .30), .15, 4.5); float3 rfl = 0; float tw = 0; [unroll] for (int j = -2; j <= 2; j++) { float w = exp(-j * j * .42); float2 q = suv + off + float2(0, j * .5 * spread * (j > 0 ? room : 1)); rfl += min(Mirror.SampleLevel(Lin, clamp(q, .002, .998), lod).rgb, 24) * w; tw += w; } rfl /= tw;
    float nv = saturate(dot(n, v)); float ne = saturate(nv + sg * .45); float fr = .02 + .98 * pow(1 - ne, 5); fr = lerp(fr, 1, .06 * exp(-hr * .30)); // a touch more mirror right under her
    // the bed: river pebbles under clear shallow water that falls away into the dark
    float bar = fbm(xz * .16 + 11); float dep = .050 + .22 * smoothstep(1.6, 7.5, hr) + 2.4 * smoothstep(6, 20, hr + (bar - .5) * 11); float st = sqrt(saturate(1 - v.y * v.y)) / 1.33, ct = sqrt(1 - st * st); float2 bx = xz - vh * dep * st / ct - S * dep * .30; float path = dep / ct; float3 ext = exp(-path * float3(2.6, 1.15, .95)); float3 body = DEEP * (1 + 1.2 * Lv1.z); [branch] if (ext.b > .02) {
        float mixr = smoothstep(.42, .58, vnoise(bx * .55 + 3)); float2 u1 = bx / 1.55, u2 = mul(rot(2.2), bx) / 1.95 + .37; float hgt = PebN.Sample(Ani, u1).b; float2 pv = vh * (hgt - .5) * .020; float3 al = lerp(PebT.Sample(Ani, u1 + pv).rgb, PebT.Sample(Ani, u2).rgb, mixr); float3 pn = lerp(PebN.Sample(Ani, u1 + pv).rgb, PebN.Sample(Ani, u2).rgb, mixr); float h2 = pn.b; pn.xy = pn.xy * 2 - 1; float3 bn = normalize(float3(pn.x, .75, pn.y)); float2 cu = bx / 1.15; float ca = min(CausT.Sample(Ani, cu + float2(.035, .020) * t + S * .5), CausT.Sample(Ani, mul(rot(.9), cu) * .83 - float2(.027, .031) * t)); ca = ca * ca * 4.2; ca = lerp(1, ca, saturate(.35 + dep * 3));
        float pool = exp(-hr * hr / 40), far = .30 + .70 * exp(-hr * .16); float3 lit = KeyCol.rgb * saturate(dot(bn, KeyDir.xyz)) * (.12 + .95 * ca) * pool * 1.05 + (Amb.rgb * .75 + SkyHor.rgb * .9) * (.35 + .65 * h2) * far + SunCol.rgb * GLINT * ca * .035 * far; float sh = 1 - .65 * exp(-hr * hr * 9); lit = lit * sh + ring * (.8 + 1.3 * ca) * .9 + lerp(ColA.rgb, GOLD, .5) * Beat.x * Beat.x * exp(-hr * .9) * .16 * Show.x; al = al * al * 1.1 + al * .32; body = lerp(body, al * lit, ext); }
    float3 c = body * (1 - fr) + rfl * fr; c += ring * lerp(.16, .34, Show.x) * (.55 + 1.1 * saturate(length(S) * 6)) * exp(-dist * .03);
    // glitter of the moon or sun on facets too small to see
    float3 L = SunDir.xyz, H = normalize(v + L); float2 hs = -H.xz / max(H.y, .02); float2 ds = hs + n.xz / n.y * -1; ds = hs - S; float vv = var * 1.6 + .00016; float D = exp(-dot(ds, ds) / (2 * vv)) / (6.2832 * vv); float spk = .35 + 1.3 * smoothstep(.55, .95, vnoise(xz * 46 + t * float2(1.7, -1.1)) ) * exp(-dist * .10); c += SunCol.rgb * GLINT * min(D * .0026, 1.6) * spk * (.3 + .7 * smoothstep(.5, 3, hr));
    float crest = pow(saturate(length(g) * 1.6 - .12), 2) * edge; c += lerp(GOLD, ColA.rgb, .5) * crest * .30 * (.4 + .6 * Show.x);
    float fog = 1 - exp(-pow(dist * .0075, 1.5)); float3 air = Mirror.SampleLevel(Lin, saturate(suv + float2(0, .004)), 4.2).rgb; c = lerp(c, air, fog * .85); return float4(c, 1); }
#else // ---- the shell palace keeps its floor of lacquer
float4 PS(VO i) : SV_Target {
    [branch] if (Wipe.y != 0 && Wipe.y * wipeAt(i.p.xy * Res.zw) > 0) return 0;
    float3 v = CamPos.xyz - i.w; float dist = length(v); v /= dist;
    clip(EnvT.SampleLevel(Pnt, i.p.xy * Res.zw, 0).a * 1.01 + .05 - dist); // walls and pillars stand in front
    float2 xz = i.w.xz; float e = SIM / 512.0; float2 g = float2(simH(xz + float2(e, 0)) - simH(xz - float2(e, 0)), simH(xz + float2(0, e)) - simH(xz - float2(0, e))) / (2 * e); float2 uv = xz / SIM; float edge = smoothstep(.5, .40, max(abs(uv.x), abs(uv.y))); g *= edge;
    float t = T.x; float amp = (.010 + .018 * Lv0.x) * (1 - .7 * Mood.w) * (1 - .62 * Show.y); float2 a = float2(vnoise(xz * 1.7 + t * .35), vnoise(xz.yx * 1.7 - t * .31 + 9)) - .5; float2 b = float2(vnoise(xz * 5.3 - t * .7), vnoise(xz.yx * 5.1 + t * .6 + 4)) - .5; g += (a * amp * 1.6 + b * amp * .7) * exp(-dist * .05); float3 n = normalize(float3(-g.x, 1, -g.y));
    float2 suv = i.p.xy * Res.zw; float fall = 1 / (1 + dist * .16); float2 off = float2(dot(n, CamR.xyz), dot(n, CamF.xyz) - dot(float3(0, 1, 0), CamF.xyz)) ; off = float2(dot(float3(n.x, 0, n.z), CamR.xyz), -dot(float3(n.x, 0, n.z), normalize(float3(CamF.x, 0, CamF.z)))) * .55 * fall; float rough = saturate(length(g) * 1.2) * 2.0 + .35; float3 rfl = Mirror.SampleLevel(Lin, suv + off, rough).rgb;
    float nv = saturate(dot(n, v)); float fr = .045 + .955 * pow(1 - nv, 4.2); fr = lerp(fr, 1, .30); float3 body = URUSHI * 2.2 + SkyHor.rgb * .012;
    // nashiji: gold sprinkled at several depths under clear lacquer
    float3 rv = -v; rv.y = -rv.y; [unroll] for (int k = 0; k < 3; k++) { float dep = .02 + .05 * k; float2 pz = xz + (v.xz / max(v.y, .12)) * -dep; float f = flecks(pz * (34 - 7 * k), .10, dot(v.xz, float2(37, 23)) + t * .4 + k) * exp(-dist * .16); body += GOLD * f * (.20 - .04 * k) * (1 - .8 * Show.y) * (1 + 2.5 * Beat.x * exp(-abs(length(xz - Hero.xz) - (1 - Beat.x) * 5) * 1.5)); }
    { float2 id; float ed; voro(xz * .55 + 3.3, id, ed); float r = length(xz - Hero.xz); float w = .010 + .022 * Beat.z; float c = smoothstep(w, w * .2, ed); float wave = exp(-pow((r - (1 - Beat.z) * 9) * .55, 2)); float lit = (.25 + 2.4 * Spec(h21(id) * .7) + 5 * wave * Beat.z) * exp(-r * .10); body += GOLD * (c * lit * .85 + exp(-ed * 30) * lit * .05) * (1 - .7 * Show.y); }
    float3 c = body + rfl * fr; float crest = saturate(simH(xz) * 9) * edge; c += lerp(GOLD, ColA.rgb, .5) * pow(saturate(length(g) * 1.6 - .12), 2) * .55 * edge; float3 hv = normalize(v + SunDir.xyz); c += SunCol.rgb * pow(saturate(dot(n, hv)), 420) * .7 * edge; c += SunCol.rgb * pow(saturate(dot(n, hv)), 60) * .05 * Show.y;
    float fog = 1 - exp(-dist * .011 * (1 + ColB.w)); c = lerp(c, rfl * .9 + SkyHor.rgb * .25, fog * .55); return float4(c, 1); }

#endif
