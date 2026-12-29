#include "common.hlsli"
struct Vtx { float3 p, n; float2 uv; float edge; int4 b; float4 w; };
struct Sk { float3 p, n; };
#ifdef SKIN
StructuredBuffer<Vtx> Src : register(t0); StructuredBuffer<float3> Mrp : register(t1); struct BoneM { float4 r0, r1, r2, r3; }; StructuredBuffer<BoneM> Bones : register(t2); RWStructuredBuffer<Sk> Dst : register(u0);
[numthreads(64, 1, 1)] void SkinCS(uint3 id : SV_DispatchThreadID) { uint n, s; Src.GetDimensions(n, s); if (id.x >= n) return; Vtx v = Src[id.x]; float3 p = Mrp[id.x], op = 0, on = 0; [unroll] for (int k = 0; k < 4; k++) if (v.w[k] > 0) { BoneM m = Bones[v.b[k]]; op += (p.x * m.r0.xyz + p.y * m.r1.xyz + p.z * m.r2.xyz + m.r3.xyz) * v.w[k]; on += (v.n.x * m.r0.xyz + v.n.y * m.r1.xyz + v.n.z * m.r2.xyz) * v.w[k]; } Sk o; o.p = op; o.n = normalize(on); Dst[id.x] = o; }
#else
StructuredBuffer<Vtx> Src : register(t8); StructuredBuffer<Sk> Pos : register(t9);
Texture2D Alb : register(t0); Texture2D<float> Shadow : register(t3);
cbuffer MatCB : register(b1) { float4 Dif; float4 Par; /* type, edge width, glow, cutout */ float4 Echo; /* offset xyz, amount */ float4 Echo2; /* yaw, colour, scale, mirror */ };
struct VO { float4 p : SV_Position; float3 w : TEXCOORD0; float3 n : NORMAL; float2 uv : TEXCOORD1; float3 rest : TEXCOORD2; float clip : SV_ClipDistance0; };
float3 place(float3 p) { p.x *= Echo2.w; p.xz = mul(p.xz, rot(Echo2.x)); return p * Echo2.z + Echo.xyz; }
VO VS(uint id : SV_VertexID) { VO o; Sk s = Pos[id]; Vtx v = Src[id]; o.w = place(s.p); float3 n = s.n; n.x *= Echo2.w; n.xz = mul(n.xz, rot(Echo2.x)); o.n = n; float3 p = o.w; if (CamPos.w < 0) p.y = -p.y; o.p = mul(float4(p, 1), VP); o.uv = v.uv; o.rest = v.p; o.clip = o.w.y + .002; return o; }
VO LineVS(uint id : SV_VertexID) { VO o = VS(id); Vtx v = Src[id]; float3 p = o.w; float d = distance(p, CamPos.xyz); p += o.n * Par.y * v.edge * (.00105 + .00055 * Beat.x) * clamp(d, .7, 7) ; if (CamPos.w < 0) p.y = -p.y; o.p = mul(float4(p, 1), VP); return o; }
float4 ShadowVS(uint id : SV_VertexID) : SV_Position { return mul(float4(place(Pos[id].p), 1), LightVP); }
void ShadowPS(float4 p : SV_Position) {}
float shadow(float3 w, float3 n) { float4 q = mul(float4(w + n * .012, 1), LightVP); float2 uv = q.xy * float2(.5, -.5) + .5; float s = 0; [unroll] for (int y = -1; y <= 1; y++) [unroll] for (int x = -1; x <= 1; x++) s += Shadow.SampleCmpLevelZero(Cmp, uv + float2(x, y) * (1.1 / 2048), q.z - .0012); return s / 9; }

float4 PS(VO i, bool front : SV_IsFrontFace) : SV_Target {
    float3 v = normalize(CamPos.xyz - i.w); float3 n = normalize(i.n); if (dot(n, v) < -.25) n = -n; float4 t = Alb.Sample(Ani, i.uv) * float4(1, 1, 1, Dif.a); int ty = (int)Par.x; float3 base = ty == 5 ? Dif.rgb * .9 + .012 : t.rgb * Dif.rgb; float a = ty == 5 ? 1 : t.a; if (Par.w > 0) clip(a - Par.w); float nv = saturate(dot(n, v));
    float3 L = KeyDir.xyz; float3 nl = n; if (ty == 1) nl = normalize(n * float3(1, .45, 1) + float3(0, .25, 0)); float ndl = dot(nl, L); float sh = ty == 1 ? 1 : shadow(i.w, n);
    float ramp = smoothstep(-.04, .05, ndl - .02) * lerp(1, sh, .92); if (ty == 1) ramp = smoothstep(-.30, -.12, ndl); float3 st = ty <= 1 ? float3(.80, .47, .47) : ty == 2 ? float3(.34, .50, .72) : float3(.40, .42, .58);
    float3 lit = base * lerp(st, 1, ramp) * KeyCol.rgb + base * Amb.rgb; if (ty == 4) lit = base * (KeyCol.rgb * .75 + Amb.rgb + .18) * (1 + .5 * Beat.x);
    float3 h = normalize(v + L); float3 fx = 0;
    // moon / sun behind her: broad iridescent rim, like light through shell
    float back = saturate(dot(n, normalize(SunDir.xyz + float3(0, .25, 0))) * .7 + .45); float rim = pow(1 - nv, ty == 1 ? 4.5 : 2.6) * back; fx += rim * SunCol.rgb * nacre(1 - nv, 1.6 + Music.x) * (ty <= 1 ? .55 : 1.25) * (1 + .7 * Beat.z);
    if (ty == 2) { // hair: angel ring + the melody running down the twintails
        float ring = dot(n, normalize(v + float3(0, .55, 0))); fx += smoothstep(.055, 0, abs(ring - .90)) * base * 1.1 * ramp; fx += pow(saturate(dot(n, h)), 60) * .35 * KeyCol.rgb;
        float side = smoothstep(.13, .20, abs(i.rest.x) + (1.6 - i.rest.y) * .1); float along = saturate((1.62 - i.rest.y) / 1.42) * side; float strand = .55 + .45 * sin(i.uv.x * 170 + i.uv.y * 9); float m = SpecH(.10 + .55 * frac(i.uv.x * 3.1), along * .85); float3 pc = lerp(ColA.rgb, nacre(nv, 1.2 + along * 2 + T.x * .05), .55); fx += pc * along * (.10 + 2.6 * m * m) * strand * (.4 + Lv1.z); fx += GOLD * smoothstep(.80, 1, along) * .30 * (.3 + m * 2); }
    else if (ty == 3 || ty == 0) { float teal = saturate((min(t.g, t.b) - t.r * 1.25 - .04) * 5); fx += lerp(ColA.rgb, base * 2, .35) * teal * (.30 + 1.7 * Beat.x * Beat.x + .8 * Lv1.z * Lv1.x) * Par.z; if (ty == 3) { fx += pow(saturate(dot(n, h)), 40) * .16 * KeyCol.rgb * ramp; float gl = saturate(t.r - t.b * 1.25) * saturate(t.r * 1.5); fx += GOLD * gl * .6; } }
    else if (ty == 5) { fx += pow(saturate(dot(n, h)), 90) * 1.6 * KeyCol.rgb + pow(1 - nv, 4) * nacre(nv, 2) * .5; float pink = saturate(Dif.r - Dif.g * 2); fx += Dif.rgb * pink * (1.2 + 4 * Beat.x); }
    if (ty == 1) fx += base * float3(1, .25, .2) * .03;
    float up = saturate(1 - i.w.y * 2.2); fx += base * lerp(GOLD, ColB.rgb, .4) * up * .10 * (1 + 2 * Beat.z); // bounce light off the water
    float3 c = lit + fx;
    if (Echo.w > 0) { // echo dancers: hollow figures of shell and gold
        if (Par.x == 7) { clip(t.a - .45); return float4(GOLD * .9, .9) * Echo.w; } // brows, lashes, irises: drawn in gold line
        float f = pow(1 - nv, 1.6), lum = dot(t.rgb, float3(.3, .55, .15)); float3 pearl = .5 + .5 * cos(TAU * (float3(0, .30, .62) + f * .42 + i.w.y * .22 + Echo2.y * .6 + T.x * .03)); pearl = lerp(pearl, lerp(SunCol.rgb, ColA.rgb, .6), .5); // one slow turn of colour across the figure; more would read as wood grain
        c = pearl * (.10 + .20 * lum + .95 * f) + GOLD * smoothstep(.55, .95, f) * 1.1; a = saturate(.38 + .16 * lum + f * .6); return float4(c * (.85 + .4 * Beat.x), a) * Echo.w; }
    return float4(c, a); }
float4 LinePS(VO i) : SV_Target { if (Par.x != 5) { float a = Alb.Sample(Lin, i.uv).a; clip(a - .5); } float3 b = Alb.Sample(Lin, i.uv).rgb; float3 dark = b * b * .10 + float3(.012, .006, .014); float g = Beat.x * Beat.x * (.35 + .65 * Lv1.w); return float4(dark * (KeyCol.rgb + Amb.rgb) + GOLD * g * .85, 1); }
#endif
