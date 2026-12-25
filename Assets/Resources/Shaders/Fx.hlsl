// Прозрачные эффекты: спрайты, лучи, дождь, кольцо и столб Окна, пятна крови.
#ifndef S20_FX_INCLUDED
#define S20_FX_INCLUDED
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
float4 _S20P, _S20Fog; float _S20Time, _S20Lens; // _S20Lens: у камеры оптики _m11 больше этого числа
TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
CBUFFER_START(UnityPerMaterial)
float4 _Color; float _Open, _Soft;
CBUFFER_END

struct AF { float3 p : POSITION; float4 c : COLOR; float4 a : TEXCOORD0; float4 b : TEXCOORD1; };
struct VF { float4 cs : SV_POSITION; float4 c : COLOR; float4 uv : TEXCOORD0; float3 w : TEXCOORD1; };

/// Спрайт лицом к камере. a.xy — угол, a.z — размер в метрах, a.w — поворот.
VF VertSprite(AF i)
{
    VF o; float c = cos(i.a.w), s = sin(i.a.w); float2 q = float2(i.a.x * c - i.a.y * s, i.a.x * s + i.a.y * c) * i.a.z * .5; float3 v = TransformWorldToView(i.p); if (abs(UNITY_MATRIX_P._m11) > _S20Lens && -v.z < 1.8) q = 0; v.xy += q; // вспышка и дым у своего ствола не закрывают цель в оптике
    o.cs = TransformWViewToHClip(v); o.c = i.c; o.uv = float4(i.a.xy * .5 + .5, i.a.z, -v.z); o.w = i.p; return o;
}
half4 FragSprite(VF i) : SV_Target
{
    float a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy).a * i.c.a;
    if (_Soft > 0) { float d = LinearEyeDepth(SampleSceneDepth(GetNormalizedScreenSpaceUV(i.cs)), _ZBufferParams); a *= saturate((d - i.uv.w) / max(.08, min(1.2, i.uv.z * .3))); }
    clip(a - .003); return half4(i.c.rgb, saturate(a));
}
/// Лента между точками p и b.xyz. a.x — конец (0/1), a.y — сторона, a.z — ширина (меньше нуля: ровный цвет), a.w — яркость в конце.
VF VertBeam(AF i)
{
    VF o; float3 A = TransformWorldToView(i.p), B = TransformWorldToView(i.b.xyz), v = lerp(A, B, i.a.x); float2 d = normalize(B.xy - A.xy + float2(1e-5, 0)); v.xy += float2(-d.y, d.x) * i.a.y * max(abs(i.a.z), -v.z * .00195 / abs(UNITY_MATRIX_P._m11)); // вдали лента не тоньше пикселя
    o.cs = TransformWViewToHClip(v); o.c = i.c; o.uv = float4(i.a.x, i.a.y, lerp(1, i.a.w, i.a.x), step(i.a.z, 0)); o.w = i.p; return o;
}
half4 FragBeam(VF i) : SV_Target
{
    float w = abs(i.uv.y), L = i.uv.w, k = saturate((exp(-w * w * 5) * .55 + smoothstep(.34, 0, w)) * i.c.a * i.uv.z); float3 c = lerp(i.c.rgb, 1, smoothstep(.12, 0, w) * .35 * (1 - L)); return half4(c * k * lerp(2.2, 1.25, L), k * lerp(.55, .95, L));
}
VF VertPlain(AF i) { VF o; o.w = TransformObjectToWorld(i.p); o.cs = TransformWorldToHClip(o.w); o.c = i.c; o.uv = i.a; return o; }
half4 FragStain(VF i) : SV_Target { float a = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv.xy).a; return half4(i.c.rgb, a * i.c.a); }
half4 FragRing(VF i) : SV_Target
{
    float2 p = i.uv.xy * 2 - 1; float r = length(p), a = atan2(p.y, p.x); float d = smoothstep(.035, 0, abs(r - .93)) * step(.32, frac(a * 7 / 6.2832 + _S20Time * .05 * _Open));
    float f = (1 - smoothstep(.2, .95, r)) * .16 * _Open + smoothstep(.06, 0, abs(r - frac(_S20Time * .35) * .9)) * .22 * _Open * (1 - r); return half4(_Color.rgb * 1.3, d * (.35 + .65 * _Open) + f);
}
float H21(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
float N21(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(H21(i), H21(i + float2(1, 0)), f.x), lerp(H21(i + float2(0, 1)), H21(i + float2(1, 1)), f.x), f.y); }
/// Аномалии на земле. _Open — вид: 0 накипь, 1 трансформатор, 2 отвес, 3 пластинка; _Soft — сдвиг рисунка.
half4 FragDisc(VF i) : SV_Target
{
    float2 p = i.uv.xy * 2 - 1; float r = length(p), a = atan2(p.y, p.x), t = _S20Time + _Soft, e = 1 - smoothstep(.8, 1, r + N21(p * 4 + _Soft) * .16); float4 c;
    if (_Open < .5) { float b = N21(p * 7 + float2(0, t * .4)) * .6 + N21(p * 15 - t * .3) * .4, cr = smoothstep(.55, .72, b); c = float4(lerp(float3(.62, .55, .4), float3(1.5, .55, .14), smoothstep(.72, .3, r) * smoothstep(.5, .3, b)), e * (.35 + cr * .6)); }
    else if (_Open < 1.5) { float k = abs(N21(p * 5 + _Soft) - N21(p * 5 + 9 + _Soft)), l = smoothstep(.05, 0, k) * smoothstep(1, .3, r) * (.35 + .65 * step(.5, frac(sin(floor(t * 13)) * 91.7))); c = float4(lerp(float3(.02, .02, .03), float3(.5, .9, 1.8), l), e * (.55 + l * .45)); }
    else if (_Open < 2.5) { float w = frac(r * 4 + t * .9); c = float4(.03, .035, .05, e * (.75 - r * .5) + smoothstep(.12, 0, abs(w - .5)) * .22 * e); }
    else
    {
        float g = abs(frac(r * 17) - .5) * 2, jump = floor(t * 1.1) * 1.7 + smoothstep(0, .85, frac(t * 1.1)) * 1.4, sh = pow(max(0, cos((a - jump) * 2)), 14); float3 k = .035 + float3(.24, .2, .15) * sh * (.4 + .6 * g);
        if (r < .3) k = lerp(float3(.55, .16, .08), float3(.8, .66, .4), step(.9, cos((a - jump) * 5) * step(.12, r))); if (r < .035) k = 0; c = float4(k, (1 - smoothstep(.95, 1, r)) * .88);
    }
    return half4(c.rgb, saturate(c.a));
}
half4 FragShaft(VF i) : SV_Target { float s = .5 + .5 * sin(i.uv.x * 50.26548 + sin(_S20Time * .7 + i.uv.x * 12.56637) * 2), a = pow(saturate(1 - i.uv.y), 1.6) * (.18 + .2 * s) * _Open; return half4(_Color.rgb * a * 1.2, a); }
/// Дождь: отрезки в коробке, которая едет за игроком. p — случайное место, a.x — фаза, a.y — скорость.
VF VertRain(AF i)
{
    VF o; float3 b = float3(44, 15, 44), q; q.xz = (frac((i.p.xz * b.xz - _S20P.xz) / b.xz) - .5) * b.xz + _S20P.xz; q.y = frac(i.a.x - _S20Time * i.a.y * 1.15) * b.y + i.p.y * .62 + _S20P.y - 4; q.x += i.p.y * .06;
    o.w = q; o.cs = TransformWorldToHClip(q); o.c = float4(.7, .8, .85, lerp(.05, .34, i.p.y)); o.uv = 0; return o;
}
float4 _S20In, _S20InR;
/// Внутри дома, в котором стоит игрок, дождь не рисуется.
half4 FragRain(VF i) : SV_Target
{
    float2 d = float2(i.w.x - _S20In.x, _S20In.y - i.w.z), q = abs(float2(d.x * _S20InR.x + d.y * _S20InR.y, d.y * _S20InR.x - d.x * _S20InR.y)) - _S20In.zw; clip(max(max(q.x, q.y), .5 - _S20InR.z)); return i.c;
}
#endif
