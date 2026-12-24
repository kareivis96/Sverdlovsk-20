// Файл собран Tools/make-fx-shaders.mjs, правьте там.
Shader "S20/FxRain"
{
    Properties { _MainTex ("Рисунок", 2D) = "white" {} _Color ("Цвет", Color) = (1,1,1,1) _Open ("Открытость", Float) = 0 _Soft ("Мягкий край", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent+8" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend SrcAlpha OneMinusSrcAlpha ZWrite Off Cull Off 
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex VertRain
            #pragma fragment FragRain
            #include "Fx.hlsl"
            ENDHLSL
        }
    }
}
