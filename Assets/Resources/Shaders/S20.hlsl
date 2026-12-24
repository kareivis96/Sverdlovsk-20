// Общая часть шейдеров мира. Каждый .shader задаёт набор возможностей через #define и подключает этот файл.
// VPBR    цвет, шероховатость, металл и свечение лежат в вершинах
// TEXD    текстура и карта нормалей по uv в метрах
// AOG темнее у земли; GRIME налёт; SWAY качание листвы; ACTOR контровой свет и вспышка попадания
// HANDS   руки и оружие игрока: свой угол обзора, не проваливаются в стены, сквозные прицелы
#ifndef S20_INCLUDED
#define S20_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"

float4 _S20P;                    // ступни игрока
float4 _S20Hand;                 // x — во сколько раз угол обзора рук уже угла камеры
float4 _S20Sky, _S20Grd, _S20Fog; // свет неба, свет от земли, туман (w — плотность)
float4 _S20Env;                  // x и y — где трава начинает и кончает редеть, z мокрость, w ветер
float _S20Time, _S20Bare;        // _S20Bare: 1, если подробная листва выключена
TEXTURE2D(_S20Det); SAMPLER(sampler_S20Det);
TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
TEXTURE2D(_NormTex); SAMPLER(sampler_NormTex);
TEXTURE2D(_WgtTex); SAMPLER(sampler_WgtTex);
float4 _S20Ground;               // x — размер карты
float4 _S20Inf;                  // заражение: x и z центра, радиус, включено ли

CBUFFER_START(UnityPerMaterial)
float4 _Color, _Lo, _Hi, _Line;
float4 _H0, _H1, _H2, _H3;       // два сквозных отверстия в модели оружия: x от, x до, центр y, полуширина; полувысота, круглое ли
float _Rough, _Metal, _Fade, _Flash, _TexM, _Paint, _Alpha, _Emit, _Dim; // _Dim — сколько света неба не попадает в помещение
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
#ifdef HANDS
    float3 m : TEXCOORD4;
#endif
    UNITY_VERTEX_INPUT_INSTANCE_ID
};

/// Нормаль единичной длины. В узких фасках моделей она бывает нулевой, и деление на ноль засвечивает пол-экрана через Bloom.
float3 Unit(float3 n) { float l = dot(n, n); return l > 1e-6 ? n / sqrt(l) : float3(0, 1, 0); }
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
    { // трава расступается под ногами, а вдали уходит в землю
        float2 d = w.xz - _S20P.xz; float L = length(d), y0 = UNITY_MATRIX_M[1][3], near = 1 - smoothstep(.6, 1.4, abs(y0 - _S20P.y)); w.xz += d / max(L, .05) * smoothstep(1., .2, L) * near * .22 * i.p.y * 2.5;
        w.y = y0 + (w.y - y0) * lerp(1, lerp(.45, 1, smoothstep(.15, .8, L)), near) * (1 - smoothstep(_S20Env.x, _S20Env.y, L)) - smoothstep(_S20Env.x, _S20Env.y, L) * .05;
    }
#endif
    return w;
}

VaryS VertS(AttrS i)
{
    VaryS o = (VaryS)0; UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o);
    o.w = ToWorld(i); o.cs = TransformWorldToHClip(o.w); o.n = TransformObjectToWorldNormal(i.n);
#ifdef HANDS
    { float3 v = TransformWorldToView(o.w); v.xy *= _S20Hand.x; o.cs = TransformWViewToHClip(v); o.cs.z = o.cs.w - (o.cs.w - o.cs.z) * .35; o.m = i.p; }
#endif
#ifdef VPBR
    o.a = float4(SRGBToLinear(i.c.rgb), i.m.w); o.b = i.m.xyz;
#else
    o.a = i.uv;
#endif
    return o;
}

#ifdef HANDS
bool Hole(float3 p, float4 a, float4 b) { float2 q = float2(p.y - a.z, p.z); return p.x > a.x && p.x < a.y && (b.y > .5 ? length(q) - a.w : max(abs(q.x) - b.x, abs(q.y) - a.w)) < 0; }
#endif
#if defined(SWAY) && defined(VPBR) && !defined(GRASSBEND)
#define LEAVES
/// Листва вместо гладких граней: три слоя листьев на грани. pin: хвоя, узкие иглы вместо листьев. xy: наклон листа, z: яркость, w: глубина слоя, 1 в просвете между листьями. Вдали рисунок гаснет, чтобы не рябило.
float4 Leaf(float3 p, float3 n, bool pin, out float k)
{
    float3 an = abs(n); float2 uv = (an.y > an.x && an.y > an.z ? p.xz : an.x > an.z ? p.zy : p.xy) * (pin ? 6 : 8.5); float2 fw = fwidth(uv); k = saturate(1.6 - max(fw.x, fw.y) * (pin ? 9 : 3.4)); if (k <= 0) return float4(0, 0, .9, 0);
    uv += sin(uv.yx * .83 + float2(0, 1.7)) * .42 + sin(uv.yx * 2.1) * .13; // иначе листья стоят по сетке
    for (int l = 0; l < 3; l++)
    {
        float2 q = uv + l * float2(.37, .61) + (l == 1 ? uv.yx * float2(.13, -.13) : 0), id = floor(q), f = q - id - .5; float3 h = frac(sin(float3(dot(id, float2(127.1, 311.7)), dot(id, float2(269.5, 183.3)), dot(id, float2(419.2, 371.9))) + l * 17.3) * 43758.5453);
        if (pin) { float a = (h.z - .5) * 1.5 + l * 1.05, s1, c1; sincos(a, s1, c1); f = float2(f.x * c1 - f.y * s1, f.x * s1 + f.y * c1); float r = f.y * 11 + h.x * 7, row = floor(r), w = r - row - .5; float2 g = frac(sin(float2(row * 12.9898 + h.x * 91, row * 78.233 + h.y * 47)) * 43758.5453); w += (f.x - g.x + .5) * (g.y - .5) * 1.1; if (abs(w) < .46 * (1 - abs(f.x + (g.x - .5) * .5) * 1.9)) return float4((h.xy - .5) * .6 + float2(0, w * .8), (.7 + g.y * .55) * (1 - l * .14), .3 + l * .3); continue; }
        f -= (h.xy - .5) * .46; float s, c; sincos(h.z * 6.283, s, c); f = float2(f.x * c - f.y * s, f.x * s + f.y * c); f.y *= 1.55 + abs(f.x) * .8; float d = length(f); if (d < .4 + h.x * .12) return float4((h.xy - .5) * 1.1, (.74 + h.z * .5) * (1 - l * .13) * (abs(f.y) < .035 ? .86 : 1), .3 + l * .3);
    }
    return float4(0, 0, lerp(.8, pin ? .6 : .46, k), 1);
}
#define PIN(i) (i.a.b > i.a.r * .6) // у ели, сосны и пихты цвет холодный
#endif
/// Растворение. Нужно одинаковое в цветном проходе и в проходах глубины.
void Clip(VaryS i)
{
#ifdef LEAVES
    if (_S20Bare < .5 && i.a.w > .97) { float k; float3 n = Unit(i.n); float4 q = Leaf(i.w, n, PIN(i), k); if (k > .3 && q.w > abs(dot(n, normalize(GetWorldSpaceViewDir(i.w)))) * 1.45) discard; } // на краю кроны остаются отдельные листья
#endif
#ifdef HANDS
    if (Hole(i.m, _H0, _H1) || Hole(i.m, _H2, _H3) != (_Paint > .5)) discard; // _Paint: показать только то, что внутри второго отверстия
#endif
    if (_Fade < .995 && _Fade <= Ign(i.cs.xy)) discard;
}
/// Высота точки над основанием предмета.
float Rel(VaryS i) { return i.w.y - UNITY_MATRIX_M[1][3]; }

/// Нормаль из карты нормалей по производным: касательные в сетках не нужны.
float3 Bump(float3 w, float3 n, float2 uv, float3 t, float k)
{
    float3 px = ddx(w), py = ddy(w); float2 ux = ddx(uv), uy = ddy(uv); float det = ux.x * uy.y - uy.x * ux.y; if (abs(det) < 1e-12) return n;
    float3 T = (px * uy.y - py * ux.y) * sign(det), B = (py * ux.x - px * uy.x) * sign(det); T = normalize(T - n * dot(n, T) + 1e-6); B = normalize(B - n * dot(n, B) + 1e-6);
    return normalize(T * t.x * k + B * t.y * k + n * max(.05, t.z));
}

struct Surf { float3 alb, emi, n; float rough, metal, ao; };

float3 Ambient(float3 n) { return lerp(_S20Grd.rgb, _S20Sky.rgb, n.y * .5 + .5) * (1 - _Dim); }

float3 Lit(Surf s, VaryS i)
{
    float3 v = GetWorldSpaceNormalizeViewDir(i.w);
    InputData d = (InputData)0; d.positionWS = i.w;
#ifdef HANDS
    d.positionWS -= UNITY_MATRIX_V[2].xyz * 4.5 + UNITY_MATRIX_V[1].xyz * 2.8; // лампы и фонарь освещают руки так, будто они в нескольких метрах и ниже луча: вплотную всё выгорает добела
#endif
     d.positionCS = i.cs; d.normalWS = s.n; d.viewDirectionWS = v; d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs); d.shadowMask = half4(1, 1, 1, 1);
#if defined(_MAIN_LIGHT_SHADOWS_SCREEN)
    d.shadowCoord = float4(d.normalizedScreenSpaceUV, 0, 1);
#else
#ifdef HANDS
    d.shadowCoord = TransformWorldToShadowCoord(i.w + _MainLightPosition.xyz * .9); // собственная тень не падает на руки
#else
    d.shadowCoord = TransformWorldToShadowCoord(i.w);
#endif
#endif
    d.bakedGI = Ambient(s.n) * s.ao;
    SurfaceData q = (SurfaceData)0; q.albedo = s.alb; q.metallic = s.metal; q.smoothness = 1 - s.rough; q.occlusion = 1; q.alpha = 1; q.emission = s.emi; q.normalTS = half3(0, 0, 1);
    float3 c = UniversalFragmentPBR(d, q).rgb;
    // Отражение неба: два цвета вместо кубической карты
    float3 r = reflect(-v, s.n); float f = pow(1 - saturate(dot(v, s.n)), 5), sm = 1 - s.rough; float3 f0 = lerp(.04, s.alb, s.metal);
    c += (1 - _Dim) * lerp(_S20Grd.rgb, _S20Sky.rgb, smoothstep(-.25, .5, r.y)) * (f0 + (max(sm, f0) - f0) * f) * (sm * sm * .9 + .1) * s.ao;
    return c;
}

float3 Finish(float3 c, VaryS i)
{
    // Туман считается по расстоянию, в низинах он гуще
    float f = _S20Fog.w * distance(i.w, GetCameraPositionWS()) * lerp(1.25, .85, saturate((i.w.y - _S20P.y) * .06 + .45)); return lerp(_S20Fog.rgb, c, exp(-f * f));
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
    s.alb *= lerp(.5, 1, smoothstep(-.15, .75, Rel(i) + i.n.y * .35));
#endif
#ifndef DRY
    s.rough = lerp(s.rough, s.rough * .68, _S20Env.z * smoothstep(.2, .9, s.n.y)); s.alb *= 1 - _S20Env.z * .22;
#endif
}

Surf Material_(VaryS i, float face)
{
    Surf s; s.n = Unit(i.n) * face; s.emi = 0; s.ao = 1;
#ifdef VPBR
    s.alb = i.a.rgb * _Color.rgb; s.rough = i.b.x; s.metal = i.b.y; s.emi = s.alb * i.b.z * 4.8 * _Emit;
#ifdef LEAVES
    if (_S20Bare < .5 && i.a.w > .97) { float k; float4 q = Leaf(i.w, s.n, PIN(i), k); s.alb *= lerp(.9, q.z, k); s.emi += s.alb * (_S20Sky.rgb + _S20Grd.rgb) * (PIN(i) ? .3 + .6 * saturate(-i.n.y) : .22); s.n = normalize(s.n + (abs(s.n.y) > .7 ? float3(q.x, 0, q.y) : float3(q.x * abs(s.n.z), q.y, q.x * abs(s.n.x))) * k * .75 + float3(0, .4, 0)); } // листья пропускают свет, изнанка кроны не чёрная
#endif
#else
    s.alb = _Color.rgb; s.rough = _Rough; s.metal = _Metal;
#endif
#ifdef TEXD
    float2 uv = i.a.xy * _TexM; s.alb *= SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, uv).rgb; float3 t = SAMPLE_TEXTURE2D(_NormTex, sampler_NormTex, uv).rgb * 2 - 1; s.n = Bump(i.w, s.n, uv, t, 1.1);
    if (_Paint > .5) { float ph = Rel(i), k = smoothstep(1.43, 1.45, ph); float3 c = lerp(_Lo.rgb, _Hi.rgb, k); if (ph > 1.42 && ph < 1.47) c = _Line.rgb; s.alb *= c; }
#endif
    return s;
}

#ifndef CUSTOM_FRAG
half4 FragS(VaryS i, bool front : SV_IsFrontFace) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); Clip(i);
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
void FragDepthNormals(VaryS i, bool front : SV_IsFrontFace, out half4 n : SV_Target0) { Clip(i); n = half4(Unit(i.n) * (front ? 1 : -1), 0); }
#endif
