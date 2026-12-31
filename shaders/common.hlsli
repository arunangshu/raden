// RADEN - shared constants and the lacquer / gold / mother-of-pearl material library
cbuffer Frame : register(b0) {
    float4x4 VP, InvVP, LightVP;
    float4 CamPos;   // w = +1 main view, -1 mirrored view
    float4 CamF, CamR, CamU; // F.w tan(fov/2), R.w aspect, U.w focus distance
    float4 Res;      // w h 1/w 1/h
    float4 T;        // time, dt, beat position, bar phase 0..1
    float4 Beat;     // beat pulse, bar pulse, kick, snare
    float4 Ev;       // hat, burst, drop, section
    float4 Lv0;      // sub bass low mid
    float4 Lv1;      // high air loud drive
    float4 Mood;     // valence arousal tension silence
    float4 Music;    // chord hue, key hue, centroid, width
    float4 ColA, ColB, SkyTop, SkyHor; // accents; ColA.w exposure, ColB.w fog
    float4 SunDir;   // w angular size
    float4 SunCol;   // w glow
    float4 KeyDir, KeyCol, Amb;
    float4 Misc;     // world, centre pitch, dof strength, pitch span
    float4 Hero;     // hero position xyz, w energy
    float4 Show;     // how much show the music calls for 0..1, calm 0..1, light of the fireworks, slow felt pulse
    float4 Rg, Rs;   // rings of light on the water: age in seconds and strength
    float4 Edge;     // picture frame: kick, snare, bar, breath
    float4 Wipe;     // change of world: progress, and which side this picture shows (-1 old, 1 new, 0 everything)
    float4 Old;      // the old picture: blur strength, focus distance, exposure
};
// photographic worlds: sky (upper half of the sphere), landscape colour + coverage, landscape distance / flash light / altitude / town lights
Texture2D SkyT : register(t16); Texture2D LandA : register(t17); Texture2D LandB : register(t18); Texture2D MoonT : register(t19); Texture2D WavT : register(t20); Texture2D<float> CausT : register(t21); Texture2D PebT : register(t22); Texture2D PebN : register(t23); Texture2D RockT : register(t24); Texture2D RockN : register(t25); Texture2D<float> SignT : register(t26);
SamplerState Pan : register(s5); // wraps around the horizon, clamps up and down
Texture2D<float> SpecTex : register(t10);   // 128 bands x 256 history (row 0 = now)
Texture2D<float2> WaveTex : register(t11);
struct Note { float start, end, pitch, vel; };
StructuredBuffer<Note> Notes : register(t12);
SamplerState Lin : register(s0); SamplerState Wrp : register(s1); SamplerState Pnt : register(s2); SamplerComparisonState Cmp : register(s3); SamplerState Ani : register(s4);
static const float PI = 3.14159265, TAU = 6.2831853;

float h11(float p) { p = frac(p * .1031); p *= p + 33.33; p *= p + p; return frac(p); }
float h21(float2 p) { float3 q = frac(float3(p.xyx) * .1031); q += dot(q, q.yzx + 33.33); return frac((q.x + q.y) * q.z); }
float2 h22(float2 p) { float3 q = frac(float3(p.xyx) * float3(.1031, .1030, .0973)); q += dot(q, q.yzx + 33.33); return frac((q.xx + q.yz) * q.zy); }
float3 h31(float p) { float3 q = frac(p.xxx * float3(.1031, .1030, .0973)); q += dot(q, q.yzx + 33.33); return frac((q.xxy + q.yzz) * q.zyx); }
float h31f(float3 p) { p = frac(p * .1031); p += dot(p, p.zyx + 31.32); return frac((p.x + p.y) * p.z); }
float vnoise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(h21(i), h21(i + float2(1, 0)), f.x), lerp(h21(i + float2(0, 1)), h21(i + 1), f.x), f.y); }
float vnoise3(float3 p) { float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(lerp(h31f(i), h31f(i + float3(1, 0, 0)), f.x), lerp(h31f(i + float3(0, 1, 0)), h31f(i + float3(1, 1, 0)), f.x), f.y), lerp(lerp(h31f(i + float3(0, 0, 1)), h31f(i + float3(1, 0, 1)), f.x), lerp(h31f(i + float3(0, 1, 1)), h31f(i + 1), f.x), f.y), f.z); }
float fbm(float2 p) { float a = .5, s = 0; for (int i = 0; i < 5; i++) { s += a * vnoise(p); p = mul(p, float2x2(1.6, 1.2, -1.2, 1.6)); a *= .5; } return s; }
// where the gold dust has eaten through the old picture: above 0 still the old world, below 0 the new one
Texture2D<float> DustT : register(t13); float wipeMap(float2 uv) { float2 p = (uv - .5) * float2(Res.x * Res.w, 1); return fbm(p * 3.2 + 3) * .55 + length(p) * .42 + fbm(p * 17) * .10; }
float wipeAt(float2 uv) { return DustT.SampleLevel(Lin, uv, 0) - (Wipe.x * .86 + .12); }
float fbm3(float3 p) { float a = .5, s = 0; for (int i = 0; i < 4; i++) { s += a * vnoise3(p); p = p.yzx * 2.03 + 1.7; a *= .5; } return s; }
float2x2 rot(float a) { float c = cos(a), s = sin(a); return float2x2(c, s, -s, c); }
float Spec(float x) { return SpecTex.SampleLevel(Lin, float2(saturate(x), .5 / 256), 0); }
float SpecH(float x, float age) { return SpecTex.SampleLevel(Lin, float2(saturate(x), (age * 60 + .5) / 256), 0) * step(age * 60, 255); }
float3 hue(float h) { return saturate(.5 + .5 * cos(TAU * (h + float3(0, .33, .67)))); }

static const float3 GOLD = float3(1.0, .66, .24);
static const float3 GOLDPALE = float3(1.0, .86, .56);
static const float3 URUSHI = float3(.0030, .0026, .0034);
static const float3 SHU = float3(.86, .075, .022); // vermilion

// Thin-film interference: what makes abalone shell shift from teal to pink to violet.
float3 film(float cosT, float thick) { float3 lam = float3(1 / .650, 1 / .532, 1 / .450); return .5 + .5 * cos(TAU * thick * cosT * lam); }
float3 nacre(float cosT, float thick) { float3 f = film(cosT, thick); float l = dot(f, float3(.3, .5, .2)); f = lerp(l.xxx, f, .85); return lerp(f, float3(.80, .93, .95), .30) * lerp(float3(1, 1, 1), ColA.rgb * 1.5 + .15, .35); }
// Pitch -> colour, walking the circle of fifths so related notes get related colours.
float3 pitchCol(float pitch) { float pc = frac(floor(pitch + .5) * 7 / 12); float3 c = .5 + .5 * cos(TAU * (pc + float3(.02, .36, .60))); return lerp(lerp(c, ColA.rgb * 1.3, .28), GOLDPALE, .14) * 1.15; }
// Sprinkled gold (nashiji): sparse flecks that glint as the view moves.
float flecks(float2 uv, float dens, float tw) { float2 i = floor(uv), f = frac(uv) - .5; float2 r = h22(i); float d = length(f - (r - .5) * .7); float sz = .05 + .13 * r.x * r.x; float on = step(1 - dens, h21(i + 7.3)); return on * smoothstep(sz, sz * .35, d) * (.35 + .65 * pow(.5 + .5 * sin(tw * (1 + r.y * 2) + r.x * 40), 6)); }
float2 voro(float2 p, out float2 id, out float edge) { float2 n = floor(p), f = frac(p), mg = 0, mr = 0; float md = 8; [unroll] for (int j = -1; j <= 1; j++) [unroll] for (int i = -1; i <= 1; i++) { float2 g = float2(i, j), o = h22(n + g), r = g + o - f; float d = dot(r, r); if (d < md) { md = d; mr = r; mg = g; } } id = n + mg; edge = 8; [unroll] for (int j2 = -2; j2 <= 2; j2++) [unroll] for (int i2 = -2; i2 <= 2; i2++) { float2 g = mg + float2(i2, j2), o = h22(n + g), r = g + o - f; if (dot(mr - r, mr - r) > 1e-5) edge = min(edge, dot(.5 * (mr + r), normalize(r - mr))); } return mr; }
// Shell mosaic: angular nacre tiles with hair-thin gold seams.
float3 raden(float2 uv, float cosT, float t, out float seam) { float2 id; float e; voro(uv, id, e); float r = h21(id); float grain = vnoise(uv * float2(3, 14) + r * 50); float3 c = nacre(saturate(cosT * .75 + .25 + (r - .5) * .3), 1.1 + r * 1.3 + grain * .35 + t); seam = 1 - smoothstep(.0, .05, e); return c * (.55 + .6 * r) * (.8 + .4 * grain); }
float noteX(float pitch) { return saturate((pitch - Misc.y) / Misc.w + .5); } // 0..1 across the stage
