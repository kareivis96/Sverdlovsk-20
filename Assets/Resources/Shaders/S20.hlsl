// Общая часть шейдеров мира. Каждый .shader задаёт набор возможностей через #define и подключает этот файл.
// VPBR    цвет, шероховатость, металл и свечение лежат в вершинах
// TEXD    текстура и карта нормалей по uv в метрах
// CUTOUT  вырез вокруг игрока и линии прицеливания; CUTWALL — вариант для стен и крыш
// VISSHADE затенение мест вне обзора; AOG темнее у земли; GRIME налёт; SWAY качание листвы
// SECTION тёмная заливка изнанки на срезах; ACTOR контровой свет и вспышка попадания
#ifndef S20_INCLUDED
#define S20_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float4x4 _S20VP;                 // проекция камеры без переворота по вертикали
float4 _S20P, _S20S0, _S20S1;    // игрок; начало и конец выреза: x*aspect, y, глубина
float4 _S20Cut;                  // xy — радиусы выреза для объектов, zw — для стен
float4 _S20Sky, _S20Grd, _S20Fog; // свет неба, свет от земли, туман (w — плотность)
float4 _S20Env;                  // x aspect, y обзор включён, z мокрость, w ветер
float _S20Time;
TEXTURE2D(_S20Vis); SAMPLER(sampler_S20Vis);
TEXTURE2D(_S20Det); SAMPLER(sampler_S20Det);
TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_NormTex); SAMPLER(sampler_NormTex);
TEXTURE2D(_WgtTex); SAMPLER(sampler_WgtTex);
float4 _S20Ground;               // x — размер карты
float4 _S20Inf;                  // заражение: x и z центра, радиус, включено ли

CBUFFER_START(UnityPerMaterial)
float4 _Color, _Lo, _Hi, _Line;
float _Rough, _Metal, _Fade, _Flash, _TexM, _Paint, _Alpha, _Emit;
CBUFFER_END

#define DET(uv) SAMPLE_TEXTURE2D(_S20Det, sampler_S20Det, uv)

struct AttrS
{
    float3 p : POSITION; float3 n : NORMAL;
#ifdef VPBR
    float4 c : COLOR; float4 m : TEXCOORD1;
#else
    float4 uv : TEXCOORD0;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};
struct VaryS
{
    float4 cs : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float4 a : TEXCOORD2; float3 b : TEXCOORD3;
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

float Ign(float2 p) { return frac(52.9829189 * frac(dot(p, float2(.06711056, .00583715)))); }

float3 ToWorld(AttrS i)
{
    float3 p = i.p;
#if defined(SWAY) && defined(VPBR)
    if (i.m.w > 0)
    {
        float3 o = float3(UNITY_MATRIX_M[0][3], 0, UNITY_MATRIX_M[2][3]); float sw = i.m.w * _S20Env.w, ph = o.x * .21 + o.z * .17;
        p.x += (sin(_S20Time * 1.3 + ph) + .5 * sin(_S20Time * 3.1 + ph * 2 + i.p.y * 2)) * .055 * sw;
        p.z += (cos(_S20Time * 1.1 + ph * 1.3) + .5 * sin(_S20Time * 2.7 + i.p.x * 3)) * .045 * sw;
    }
#endif
    float3 w = TransformObjectToWorld(p);
#if defined(GRASSBEND)
    { float2 d = w.xz - _S20P.xz; float L = length(d); w.xz += d / max(L, .05) * smoothstep(1., .2, L) * .22 * i.p.y * 2.5; w.y *= lerp(.55, 1, smoothstep(.15, .8, L)); }
#endif
    return w;
}

VaryS VertS(AttrS i)
{
    VaryS o = (VaryS)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o);
    o.w = ToWorld(i); o.cs = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(i.n);
#ifdef VPBR
    o.a = float4(SRGBToLinear(i.c.rgb), i.m.w); o.b = i.m.xyz;
#else
    o.a = i.uv;
#endif
    return o;
}

/// Вырез вокруг игрока и растворение. Нужен одинаковый в цветном проходе и в проходах глубины.
void Clip(VaryS i)
{
    float d0 = Ign(i.cs.xy);
#if defined(CUTOUT) || defined(CUTWALL)
    if (i.w.y > .95)
    {
    #ifdef CUTWALL
        float2 R2 = _S20Cut.zw;
    #else
        float2 R2 = _S20Cut.xy;
    #endif
        float4 h4 = mul(_S20VP, float4(i.w, 1)); float2 s = h4.xy / h4.w * float2(_S20Env.x, 1), a = _S20S0.xy, ab = _S20S1.xy - a;
        float h = saturate(dot(s - a, ab) / max(1e-5, dot(ab, ab))), d = length(s - a - ab * h), R = lerp(R2.x, R2.y, h), dep = lerp(_S20S0.z, _S20S1.z, h);
        float k = (1 - smoothstep(R * .72, R + 1e-4, d)) * smoothstep(.5, 1.4, dep - h4.w); if (k > d0 * .98 + .01) discard;
    }
#endif
    if (_Fade < .995 && _Fade <= d0) discard;
}

/// Нормаль из карты нормалей по производным: касательные в сетках не нужны.
float3 Bump(float3 w, float3 n, float2 uv, float3 t, float k)
{
    float3 px = ddx(w), py = ddy(w); float2 ux = ddx(uv), uy = ddy(uv); float det = ux.x * uy.y - uy.x * ux.y; if (abs(det) < 1e-12) return n;
    float3 T = (px * uy.y - py * ux.y) * sign(det), B = (py * ux.x - px * uy.x) * sign(det); T = normalize(T - n * dot(n, T) + 1e-6); B = normalize(B - n * dot(n, B) + 1e-6);
    return normalize(T * t.x * k + B * t.y * k + n * max(.05, t.z));
}

struct Surf { float3 alb, emi, n; float rough, metal, ao; };

float3 Ambient(float3 n) { return lerp(_S20Grd.rgb, _S20Sky.rgb, n.y * .5 + .5); }

float3 Lit(Surf s, VaryS i)
{
    float3 v = GetWorldSpaceNormalizeViewDir(i.w);
    InputData d = (InputData)0; d.positionWS = i.w; d.positionCS = i.cs; d.normalWS = s.n; d.viewDirectionWS = v; d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs); d.shadowMask = half4(1, 1, 1, 1);
#if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    d.shadowCoord = float4(d.normalizedScreenSpaceUV, 0, 1);
#else
    d.shadowCoord = TransformWorldToShadowCoord(i.w);
#endif
    d.bakedGI = Ambient(s.n) * s.ao;
    SurfaceData q = (SurfaceData)0; q.albedo = s.alb; q.metallic = s.metal; q.smoothness = 1 - s.rough; q.occlusion = 1; q.alpha = 1; q.emission = s.emi; q.normalTS = half3(0, 0, 1);
    float3 c = UniversalFragmentPBR(d, q).rgb;
    // Отражение неба: два цвета вместо кубической карты
    float3 r = reflect(-v, s.n); float f = pow(1 - saturate(dot(v, s.n)), 5), sm = 1 - s.rough; float3 f0 = lerp(.04, s.alb, s.metal);
    c += lerp(_S20Grd.rgb, _S20Sky.rgb, smoothstep(-.25, .5, r.y)) * (f0 + (max(sm, f0) - f0) * f) * (sm * sm * .9 + .1) * s.ao;
    return c;
}

float3 Finish(float3 c, VaryS i)
{
    float z = dot(i.w - GetCameraPositionWS(), -UNITY_MATRIX_V[2].xyz), f = _S20Fog.w * z * lerp(1.25, .9, saturate(i.w.y * .3)); c = lerp(_S20Fog.rgb, c, exp(-f * f));
#ifdef VISSHADE
    float2 r = float2(i.w.x - _S20P.x, _S20P.z - i.w.z); float d = length(r), vd = SAMPLE_TEXTURE2D_LOD(_S20Vis, sampler_S20Vis, float2(atan2(r.y, r.x) / 6.2831853 + .5, .5), 0).r;
    float hid = smoothstep(vd + .3, vd + 1.1, d) * (1 - smoothstep(2.3, 3.3, i.w.y)) * _S20Env.y;
    c = lerp(c, dot(c, float3(.3, .55, .15)) * float3(.8, .92, 1) * .6, hid * .62); c *= 1 - hid * .34;
#endif
    return c;
}

void Common(inout Surf s, VaryS i)
{
#ifndef DRY
    if (_S20Inf.w > 0)
    { // жёлтый налёт спор: гуще на том, что смотрит вверх
        float q = 1 - smoothstep(_S20Inf.z * .8, _S20Inf.z * 1.02, distance(i.w.xz, _S20Inf.xy));
        if (q > 0) { float n = DET(i.w.xz * .11).a * .65 + DET(i.w.xz * .5 + i.w.y * .3).g * .45, k = q * smoothstep(.42, .72, n * (.55 + .6 * smoothstep(-.1, .8, i.n.y))); s.alb = lerp(s.alb * lerp(1, float3(1.05, 1, .72), q), float3(.66, .57, .23) * (.75 + n * .5), k * .82); }
    }
#endif
#ifdef GRIME
    { float3 an = abs(i.n); float2 gu = an.y > .6 ? i.w.xz : an.x > an.z ? i.w.zy : i.w.xy; float gn = DET(gu * .31).a * .6 + DET(gu * .9 + .37).b * .4; s.alb *= .7 + gn * .62; }
#endif
#ifdef AOG
    s.alb *= lerp(.5, 1, smoothstep(-.15, .75, i.w.y + i.n.y * .35));
#endif
#ifndef DRY
    s.rough = lerp(s.rough, s.rough * .68, _S20Env.z * smoothstep(.2, .9, s.n.y)); s.alb *= 1 - _S20Env.z * .22;
#endif
}

Surf Material_(VaryS i, float face)
{
    Surf s; s.n = normalize(i.n) * face; s.emi = 0; s.ao = 1;
#ifdef VPBR
    s.alb = i.a.rgb * _Color.rgb; s.rough = i.b.x; s.metal = i.b.y; s.emi = s.alb * i.b.z * 4.8 * _Emit;
#else
    s.alb = _Color.rgb; s.rough = _Rough; s.metal = _Metal;
#endif
#ifdef TEXD
    float2 uv = i.a.xy * _TexM; s.alb *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb; float3 t = SAMPLE_TEXTURE2D(_NormTex, sampler_NormTex, uv).rgb * 2 - 1; s.n = Bump(i.w, s.n, uv, t, 1.1);
    if (_Paint > .5) { float k = smoothstep(1.43, 1.45, i.w.y); float3 c = lerp(_Lo.rgb, _Hi.rgb, k); if (i.w.y > 1.42 && i.w.y < 1.47) c = _Line.rgb; s.alb *= c; }
#endif
    return s;
}

#ifndef CUSTOM_FRAG
half4 FragS(VaryS i, bool front : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); Clip(i);
#ifdef SECTION
    if (!front) return half4(Finish(float3(.028, .026, .024), i), 1);
#endif
    Surf s = Material_(i, front ? 1 : -1); Common(s, i); float3 c = Lit(s, i);
#ifdef ACTOR
    { float3 v = GetWorldSpaceNormalizeViewDir(i.w); float fr = pow(1 - saturate(dot(v, s.n)), 3.4); c += (s.alb * .55 + .012) * fr * (_S20Sky.rgb * 1.2 + .05); c = lerp(c, float3(1.3, .4, .25), _Flash * .34); }
#endif
    return half4(Finish(c, i), 1);
}
#endif

/* ---------- Тени и глубина ---------- */
float3 _LightDirection, _LightPosition;
VaryS VertShadow(AttrS i)
{
    VaryS o = (VaryS)0; UNITY_SETUP_INSTANCE_ID(i); o.w = ToWorld(i); float3 n = TransformObjectToWorldNormal(i.n);
#if _CASTING_PUNCTUAL_LIGHT_SHADOW
    float3 L = normalize(_LightPosition - o.w);
#else
    float3 L = _LightDirection;
#endif
    o.cs = ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(o.w, n, L))); return o;
}
half4 FragShadow(VaryS i) : SV_Target { return 0; }
half4 FragDepth(VaryS i) : SV_Target { Clip(i); return i.cs.z; }
void FragDepthNormals(VaryS i, bool front : SV_IsFrontFace, out half4 n : SV_Target0) { Clip(i); n = half4(normalize(i.n) * (front ? 1 : -1), 0); }
#endif
