// Файл собран Tools/make-fx-shaders.mjs, правьте там.
Shader "S20/FxBeam"
{
    Properties { _MainTex ("Рисунок", 2D) = "white" {} _Color ("Цвет", Color) = (1,1,1,1) _Open ("Открытость", Float) = 0 _Soft ("Мягкий край", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+7" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha ZWrite Off Cull Off 
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertBeam
            #pragma fragment FragBeam
            #include "Fx.hlsl"
            ENDHLSL
        }
    }
}
