#include "common.hlsli"
struct Vtx { float3 p, n; float2 uv; float edge; int4 b; float4 w; float open; };
struct Sk { float3 p, n; };
#ifdef SKIN
StructuredBuffer<Vtx> Src : register(t0); StructuredBuffer<float3> Mrp : register(t1); struct BoneM { float4 r0, r1, r2, r3; }; StructuredBuffer<BoneM> Bones : register(t2); RWStructuredBuffer<Sk> Dst : register(u0);
// Hair stays outside her: Cells holds the distance to her skin and clothes in the rest pose (BodyField.cs), Body its size and, for each part, the ball around it and its bone.
StructuredBuffer<float4> Strand : register(t3); StructuredBuffer<uint> Cells : register(t4); StructuredBuffer<float4> Body : register(t5);
float Field(float3 p, out float3 g, out uint part) {
    g = float3(0, 1, 0); part = 255; float3 q = (p - Body[0].xyz) / Body[0].w; int3 n = (int3)Body[1].xyz, i = (int3)floor(q); if (any(i < 0) || any(i >= n - 1)) return 9; float3 f = q - i; int o = (i.y * n.z + i.z) * n.x + i.x, sy = n.x * n.z, sz = n.x; uint c[8] = { Cells[o], Cells[o + 1], Cells[o + sz], Cells[o + sz + 1], Cells[o + sy], Cells[o + sy + 1], Cells[o + sy + sz], Cells[o + sy + sz + 1] }; float d[8]; [unroll] for (int k = 0; k < 8; k++) { if (c[k] == 0xFFFFFF) return 9; d[k] = ((float)(c[k] & 0xFFFF) - 32768) * 1e-4; }
    float x0 = lerp(d[0], d[1], f.x), x1 = lerp(d[2], d[3], f.x), y0 = lerp(d[4], d[5], f.x), y1 = lerp(d[6], d[7], f.x), z0 = lerp(x0, x1, f.z), z1 = lerp(y0, y1, f.z); float3 v = float3(lerp(lerp(d[1] - d[0], d[3] - d[2], f.z), lerp(d[5] - d[4], d[7] - d[6], f.z), f.y), z1 - z0, lerp(x1 - x0, y1 - y0, f.y)); float l = length(v); if (l > 1e-7) g = v / l; part = c[(f.x > .5 ? 1 : 0) + (f.z > .5 ? 2 : 0) + (f.y > .5 ? 4 : 0)] >> 16; return lerp(z0, z1, f.y);
}
float3 Push(float3 p, float3 c, float m) {
    uint first = m < 0 ? 1 : 0, n = (uint)Body[1].w; m = abs(m); float e = min(.007, .5 * m); [loop] for (int round_ = 0; round_ < 2; round_++) [loop] for (uint k = first; k < n; k++) {
        float4 ball = Body[2 + 2 * k]; BoneM b = Bones[(uint)Body[3 + 2 * k].x]; float3x3 R = float3x3(b.r0.xyz, b.r1.xyz, b.r2.xyz); float3 q = mul(R, p - b.r3.xyz); if (distance(q, ball.xyz) > ball.w + m) continue; float3 g; uint at; float d = Field(q, g, at); if (at > 200 || at != k && (uint)Body[3 + 2 * at].y != k || d >= m) continue;
        // far inside: go back towards the middle of the strand first, so that hair does not come out on the other side
        if (round_ == 0 && d < -.015) { float3 ct = mul(R, c - b.r3.xyz), q0 = q; [loop] for (int s = 1; s <= 8; s++) { float3 q2 = lerp(q0, ct, s / 8.0), g2; uint a2; float d2 = Field(q2, g2, a2); if (d2 > -.01) { q = q2; d = d2; g = g2; break; } } }
        if (d < m) q += g * ((round_ == 0 ? e + (m - e) * exp((d - m) / (m - e)) : max(d, e)) - d); p = mul(q, R) + b.r3.xyz;
    }
    return p;
}
[numthreads(64, 1, 1)] void SkinCS(uint3 id : SV_DispatchThreadID) { uint n, s; Src.GetDimensions(n, s); if (id.x >= n) return; Vtx v = Src[id.x]; float3 p = Mrp[id.x], op = 0, on = 0; [unroll] for (int k = 0; k < 4; k++) if (v.w[k] > 0) { BoneM m = Bones[v.b[k]]; op += (p.x * m.r0.xyz + p.y * m.r1.xyz + p.z * m.r2.xyz + m.r3.xyz) * v.w[k]; on += (v.n.x * m.r0.xyz + v.n.y * m.r1.xyz + v.n.z * m.r2.xyz) * v.w[k]; } float4 st = Strand[id.x]; if (st.w != 0) { float3 c = 0; [unroll] for (int j = 0; j < 4; j++) if (v.w[j] > 0) { BoneM m = Bones[v.b[j]]; c += (st.x * m.r0.xyz + st.y * m.r1.xyz + st.z * m.r2.xyz + m.r3.xyz) * v.w[j]; } op = Push(op, c, st.w); } Sk o; o.p = op; o.n = normalize(on); Dst[id.x] = o; }
#else
StructuredBuffer<Vtx> Src : register(t8); StructuredBuffer<Sk> Pos : register(t9);
Texture2D Alb : register(t0); Texture2D<float> Shadow : register(t3);
cbuffer MatCB : register(b1) { float4 Dif; float4 Par; /* type, edge width, glow, cutout */ float4 Echo; /* offset xyz, amount */ float4 Echo2; /* yaw, colour, scale, mirror */ };
struct VO { float4 p : SV_Position; float3 w : TEXCOORD0; float3 n : NORMAL; float2 uv : TEXCOORD1; float3 rest : TEXCOORD2; float open : TEXCOORD3; float clip : SV_ClipDistance0; };
float3 place(float3 p) { p.x *= Echo2.w; p.xz = mul(p.xz, rot(Echo2.x)); return p * Echo2.z + Echo.xyz; }
VO VS(uint id : SV_VertexID) { VO o; Sk s = Pos[id]; Vtx v = Src[id]; o.w = place(s.p); float3 n = s.n; n.x *= Echo2.w; n.xz = mul(n.xz, rot(Echo2.x)); o.n = n; float3 p = o.w; if (CamPos.w < 0) p.y = -p.y; o.p = mul(float4(p, 1), VP); o.uv = v.uv; o.rest = v.p; o.open = v.open; o.clip = o.w.y + .002; return o; }
VO LineVS(uint id : SV_VertexID) { VO o = VS(id); Vtx v = Src[id]; float3 p = o.w; float d = distance(p, CamPos.xyz); p += o.n * Par.y * v.edge * (.00105 + .00055 * Beat.x) * clamp(d, .7, 7) ; if (CamPos.w < 0) p.y = -p.y; o.p = mul(float4(p, 1), VP); return o; }
float4 ShadowVS(uint id : SV_VertexID) : SV_Position { return mul(float4(place(Pos[id].p), 1), LightVP); }
void ShadowPS(float4 p : SV_Position) {}
float shadow(float3 w, float3 n) { float4 q = mul(float4(w + n * .016, 1), LightVP); float2 uv = q.xy * float2(.5, -.5) + .5; float s = 0; [unroll] for (int k = 0; k < 16; k++) { float a = k * 2.39996; s += Shadow.SampleCmpLevelZero(Cmp, uv + float2(cos(a), sin(a)) * sqrt((k + .5) / 16) * (6.0 / 2048), q.z - .0016); } return s / 16; }

float4 PS(VO i, bool front : SV_IsFrontFace) : SV_Target {
    float3 v = normalize(CamPos.xyz - i.w); float3 n = normalize(i.n); if (dot(n, v) < -.25) n = -n; float4 t = Alb.Sample(Ani, i.uv) * float4(1, 1, 1, Dif.a); int ty = (int)Par.x; float3 base = ty == 5 ? Dif.rgb * .9 + .012 : t.rgb * Dif.rgb; float a = ty == 5 ? 1 : t.a; if (Par.w > 0) clip(a - Par.w); float nv = saturate(dot(n, v));
    float3 L = KeyDir.xyz; float3 nl = n; if (ty == 1) nl = normalize(n * float3(1, .45, 1) + float3(0, .25, 0)); float ndl = dot(nl, L); float sh = ty == 1 ? shadow(i.w + L * .010, n) : shadow(i.w, n); if (ty <= 1) base = pow(max(base, 0), 1.14);
    // a drawn edge of shadow laid over a slow fall of light: the edge keeps her a drawing, the slow fall makes her round
    float ramp = lerp(smoothstep(-.45, .95, ndl), smoothstep(-.12, .16, ndl), .42) * lerp(1, sh, .88); if (ty == 1) ramp = lerp(smoothstep(-.70, .60, ndl), 1, .30) * lerp(1, sh, .42); float3 st = ty <= 1 ? float3(.66, .40, .39) : ty == 2 ? float3(.20, .36, .58) : float3(.22, .25, .40);
    float3 lit = base * lerp(st, 1, ramp) * KeyCol.rgb * (ty <= 1 ? .90 : .80) + base * Amb.rgb * (ty <= 1 ? .85 : .66) * lerp(float3(.62, .60, .66), float3(1.12, 1.14, 1.18), n.y * .5 + .5) * lerp(.35, 1, i.open); lit *= lerp(ty <= 1 ? float3(.66, .52, .52) : float3(.46, .47, .56), 1, i.open);
    if (ty <= 1) lit += base * float3(.13, .022, .012) * KeyCol.rgb * ramp * (1 - ramp) * 4 * i.open; // light that wanders through skin reddens the edge of the shadow
    if (ty == 4) lit = base * (KeyCol.rgb * .75 + Amb.rgb + .20) * (1 + .5 * Beat.x);
    float3 h = normalize(v + L); float3 fx = 0;
    // moon / sun behind her: broad iridescent rim, like light through shell
    float back = saturate(dot(n, normalize(SunDir.xyz + float3(0, .25, 0))) * .7 + .45); float rim = pow(1 - nv, ty == 1 ? 4.5 : 2.6) * back; fx += rim * SunCol.rgb * nacre(1 - nv, 1.6 + Music.x) * (ty <= 1 ? .55 : 1.25) * (1 + .7 * Beat.z);
    if (ty == 2) { // hair: angel ring + the melody running down the twintails
        float ring = dot(n, normalize(v + float3(0, .55, 0))); fx += smoothstep(.055, 0, abs(ring - .90)) * base * 1.1 * ramp; fx += pow(saturate(dot(n, h)), 60) * .35 * KeyCol.rgb;
        float side = smoothstep(.13, .20, abs(i.rest.x) + (1.6 - i.rest.y) * .1); float along = saturate((1.62 - i.rest.y) / 1.42) * side; float strand = .55 + .45 * sin(i.uv.x * 170 + i.uv.y * 9); float m = SpecH(.10 + .55 * frac(i.uv.x * 3.1), along * .85); float3 pc = lerp(ColA.rgb, nacre(nv, 1.2 + along * 2 + T.x * .05), .55); fx += pc * along * (.07 + 2.0 * m * m) * strand * (.4 + Lv1.z); fx += GOLD * smoothstep(.80, 1, along) * .30 * (.3 + m * 2); }
    else if (ty == 3 || ty == 0) { float teal = saturate((min(t.g, t.b) - t.r * 1.25 - .04) * 5); fx += lerp(ColA.rgb, base * 2, .82) * teal * (.16 + 1.7 * Beat.x * Beat.x + .8 * Lv1.z * Lv1.x) * Par.z; if (ty == 3) { fx += pow(saturate(dot(n, h)), 40) * .16 * KeyCol.rgb * ramp; float gl = saturate(t.r - t.b * 1.25) * saturate(t.r * 1.5); fx += GOLD * gl * .6; } }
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
