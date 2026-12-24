// Пруд. Файл собран Tools/make-shaders.mjs, правьте там.
Shader "S20/Water"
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
        #define DRY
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
                float2 q = i.w.xz; float a = DET(q * .13 + float2(_S20Time * .012, _S20Time * .007)).a + DET(q * .31 - float2(_S20Time * .01, _S20Time * .016)).a; Surf s; s.emi = 0; s.ao = 1; s.metal = .1; s.rough = .1; s.alb = lerp(float3(.018, .026, .02), float3(.09, .1, .05), smoothstep(.75, 1.3, a));
                float e = .05; float n0 = DET(q * .4 + _S20Time * .02).a, nx = DET((q + float2(e, 0)) * .4 + _S20Time * .02).a, nz = DET((q + float2(0, e)) * .4 + _S20Time * .02).a; s.n = normalize(float3((n0 - nx) * .8, 1, (n0 - nz) * .8));
                return half4(Finish(Lit(s, i), i), 1);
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
