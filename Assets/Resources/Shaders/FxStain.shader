// Файл собран Tools/make-fx-shaders.mjs, правьте там.
Shader "S20/FxStain"
{
    Properties { _MainTex ("Рисунок", 2D) = "white" {} _Color ("Цвет", Color) = (1,1,1,1) _Open ("Открытость", Float) = 0 _Soft ("Мягкий край", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off Offset -2, -2
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertPlain
            #pragma fragment FragStain
            #include "Fx.hlsl"
            ENDHLSL
        }
    }
}
