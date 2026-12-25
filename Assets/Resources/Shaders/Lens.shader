// Окуляр оптики: картинка второй камеры, тень на краях и прицельная сетка по образцу ПСО. Висит на модели оружия, поэтому угол обзора и глубина как у рук.
Shader "S20/Lens"
{
    Properties { _MainTex ("Картинка", 2D) = "black" {} _On ("Видно картинку", Float) = 0 _Eye ("Сдвиг глаза", Vector) = (0,0,0,0) _Glow ("Подсветка сетки", Float) = 0 _Px ("Точка экрана в радиусах линзы", Float) = .003 }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry+20" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Cull Off ZWrite On
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            float4 _S20Hand; TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial)
            float4 _Eye; float _On, _Glow, _Px;
            CBUFFER_END
            struct A { float3 p : POSITION; float2 q : TEXCOORD0; };
            struct V { float4 cs : SV_POSITION; float2 q : TEXCOORD0; };
            V Vert(A i) { V o; float3 v = TransformWorldToView(TransformObjectToWorld(i.p)); v.xy *= _S20Hand.x; o.cs = TransformWViewToHClip(v); o.cs.z = o.cs.w - (o.cs.w - o.cs.z) * .35; o.q = i.q; return o; }
            float Seg(float2 p, float2 a, float2 b, float w) { float2 d = b - a, e = p - a; return smoothstep(w + _Px, w - _Px, length(e - d * saturate(dot(e, d) / dot(d, d)))); }
            half4 Frag(V i) : SV_Target
            {
                float2 q = i.q; float r = length(q), e = length(q + _Eye.xy);
                float3 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, q * .5 + .5).rgb;
                // Угольники по дальности, шкала боковых поправок, толстые линии у краёв
                float w = .0022, ink = 0, first = 0; float2 m = float2(abs(q.x), q.y);
                first = Seg(m, float2(0, 0), float2(.027, -.031), w); for (int k = 1; k < 4; k++) ink = max(ink, Seg(m, float2(0, -.09 * k), float2(.019, -.09 * k - .022), w));
                float s = round(m.x / .045); if (s >= 1 && s <= 10) ink = max(ink, Seg(m, float2(s * .045, 0), float2(s * .045, fmod(s, 5) < .5 ? -.033 : -.018), w));
                ink = max(ink, max(Seg(m, float2(.47, 0), float2(1, 0), w), Seg(m, float2(0, -.4), float2(0, -1), w))); ink = max(ink, max(Seg(m, float2(.72, 0), float2(1.1, 0), .006), Seg(m, float2(0, -.72), float2(0, -1.1), .006)));
                c = lerp(c, .004, ink * .95); c = lerp(c, lerp(float3(.004, .004, .004), float3(1.6, .16, .07), _Glow), first * .95);
                // Глаз не по центру: с одной стороны наползает тень
                c *= smoothstep(1, .84, e) * smoothstep(1, .93, r) * _On; float rim = smoothstep(.8, 1, r) * smoothstep(1, .97, r); c += float3(.012, .02, .03) * (1 - _On) * (1 - r * .6) + float3(.01, .014, .02) * rim;
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
