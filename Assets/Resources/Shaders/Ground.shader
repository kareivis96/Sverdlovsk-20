// Земля: цвет карты и три вида деталей с неровными границами. Файл собран Tools/make-shaders.mjs, правьте там.
Shader "S20/Ground"
{
    Properties
    {
        _MainTex ("Цвет", 2D) = "white" {} _NormTex ("Нормали", 2D) = "bump" {} _WgtTex ("Веса", 2D) = "black" {}
        _Color ("Оттенок", Color) = (1,1,1,1) _Lo ("Низ", Color) = (1,1,1,1) _Hi ("Верх", Color) = (1,1,1,1) _Line ("Полоса", Color) = (1,1,1,1)
        _Rough ("Шероховатость", Float) = 0.92 _Metal ("Металл", Float) = 0 _Fade ("Видимость", Float) = 1 _Flash ("Вспышка", Float) = 0 _TexM ("Плиток на метр", Float) = 0.5 _Paint ("Двухцветная окраска", Float) = 0 _Alpha ("Прозрачность", Float) = 1 _Emit ("Свечение", Float) = 1 _Dim ("Полумрак", Float) = 0
        _H0 ("Отверстие 1", Vector) = (0,0,0,0) _H1 ("Отверстие 1", Vector) = (0,0,0,0) _H2 ("Отверстие 2", Vector) = (0,0,0,0) _H3 ("Отверстие 2", Vector) = (0,0,0,0)
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE

        #define CUSTOM_FRAG
        ENDHLSL
        Pass
        {
            Name "Forward" Tags { "LightMode" = "UniversalForward" }
            Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertS
            #pragma fragment FragS
            #include_with_pragmas "Variants.hlsl"
            #include "S20.hlsl"            
            half4 FragS(VaryS i) : SV_Target
            {
                float2 gq = float2(i.w.x, -i.w.z); float S = _S20Ground.x; float g1 = DET(gq * .045).a, g2 = DET(gq * .045 + float2(.5, .31)).a;
                float2 gj = ((float2(g1, g2) - .5) * 2.2 + (DET(gq * .21).rg - .5) * .45) * (1 - SAMPLE_TEXTURE2D(_WgtTex, sampler_WgtTex, gq / S).b * .85), guv = (gq + gj) / S;
                float3 gw = SAMPLE_TEXTURE2D(_WgtTex, sampler_WgtTex, guv).rgb, d1 = DET(gq * .27).rgb, d2 = DET(float2(gq.x * .8 + gq.y * .6, gq.y * .8 - gq.x * .6) * .12).rgb, d3 = DET(float2(gq.x * .6 - gq.y * .8, gq.y * .6 + gq.x * .8) * .62).rgb;
                float3 gk = float3(d1.r * .62 + d2.r * .38, d3.g * .7 + d1.g * .3, d3.b * .45 + d1.b * .55); float gd = dot(gw, (gk - float3(.52, .5, .5)) * float3(1.7, 2, .8) + .95) / max(.01, gw.r + gw.g + gw.b);
                // На крутых склонах дёрн сползает и видна глина
                float3 N = normalize(i.n); float bare = smoothstep(.93, .85, N.y + (gk.g - .5) * .12) * (1 - gw.b);
                Surf s; s.emi = 0; s.ao = 1; s.metal = 0; s.rough = .95; s.alb = lerp(SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, guv).rgb, float3(.2, .138, .08), bare * .8) * max(.15, lerp(gd, gk.g * 1.9, bare)) * (.86 + .28 * g1);
                // Опавшие листья
                float2 lc = gq * 2.3, li = floor(lc), h = frac(sin(float2(dot(li, float2(127.1, 311.7)), dot(li, float2(269.5, 183.3)))) * 43758.5453), lf = frac(lc) - .5 - (h - .5) * .6; float an = h.x * 6.3, lm = smoothstep(.62, .7, DET(gq * .017 + .2).a) * step(.35, h.y);
                lf = float2(lf.x * cos(an) - lf.y * sin(an), (lf.x * sin(an) + lf.y * cos(an)) * 1.9); s.alb = lerp(s.alb, lerp(float3(.42, .26, .05), float3(.3, .13, .04), h.x), lm * step(length(lf), .1) * (1 - gw.b * .7));
                // Рельеф из той же детали: комья земли и трава ловят низкое солнце
                float e = .06; float2 q = gq * .62; float h0 = dot(DET(q).rgb, gw), hx = dot(DET(q + float2(e, 0) * .62).rgb, gw), hy = dot(DET(q + float2(0, e) * .62).rgb, gw); float k = lerp(.9, .3, gw.b); s.n = normalize(N + float3((h0 - hx) * k, 0, -(h0 - hy) * k));
                // Лужи после дождя
                float pd = _S20Env.z * smoothstep(.56, .64, DET(gq * .031 + .63).a + (gw.g - gw.r) * .06 + gw.b * .03) * smoothstep(.975, .995, N.y); s.alb = lerp(s.alb, s.alb * .45, pd); s.n = normalize(lerp(s.n, float3(0, 1, 0), pd));
                Common(s, i); s.rough = lerp(s.rough, .1, smoothstep(.86, .93, pd)); return half4(Finish(Lit(s, i), i), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertS
            #pragma fragment FragDepth
            #include "S20.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals" Tags { "LightMode" = "DepthNormals" }
            ZWrite On Cull Back
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertS
            #pragma fragment FragDepthNormals
            #include "S20.hlsl"
            ENDHLSL
        }
    }
}
