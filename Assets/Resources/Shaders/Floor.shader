// Полы и потолки: темнее у стен. Файл собран Tools/make-shaders.mjs, правьте там.
Shader "S20/Floor"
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
        #define TEXD
        #define CUSTOM_FRAG
        ENDHLSL
        Pass
        {
            Name "Forward" Tags { "LightMode" = "UniversalForward" }
            Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertS
            #pragma fragment FragS
            #include_with_pragmas "Variants.hlsl"
            #include "S20.hlsl"            
            half4 FragS(VaryS i) : SV_Target
            {
                Clip(i); Surf s = Material_(i, 1); s.alb *= lerp(1, _Lo.rgb, step(i.n.y, 0)); Common(s, i); float2 e = i.a.zw - abs(i.a.xy); s.alb *= lerp(.45, 1, smoothstep(.05, 1.1, min(e.x, e.y)));
                return half4(Finish(Lit(s, i), i), 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster" Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0 Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertShadow
            #pragma fragment FragShadow
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "S20.hlsl"
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly" Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R Cull Off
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
            ZWrite On Cull Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertS
            #pragma fragment FragDepthNormals
            #include "S20.hlsl"
            ENDHLSL
        }
    }
}
