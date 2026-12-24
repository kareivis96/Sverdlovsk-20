// Руки и оружие игрока. Файл собран Tools/make-shaders.mjs, правьте там.
Shader "S20/Hand"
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
        #define VPBR
        #define DRY
        #define HANDS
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
            #undef _SCREEN_SPACE_OCCLUSION
            #include "S20.hlsl"
            ENDHLSL
        }
    }
}
