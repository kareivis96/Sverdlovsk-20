// Небо: у горизонта цвет тумана, выше цвет погоды, облака из общей текстуры шума, солнце или луна со звёздами.
Shader "S20/Sky"
{
    Properties { _Zen ("Зенит", Color) = (.4,.5,.6,1) _Cloud ("Облака", Color) = (.7,.7,.7,1) _Sun ("Солнце", Color) = (1,1,1,1) _Dir ("Направление на солнце", Vector) = (0,1,0,0) _Cover ("Облачность, плотность, звёзды, диск", Vector) = (.5,.8,0,1) }
    SubShader
    {
        Tags { "RenderType" = "Background" "Queue" = "Background" "RenderPipeline" = "UniversalPipeline" "PreviewType" = "Skybox" }
        Pass
        {
            Cull Off ZWrite Off
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex V
            #pragma fragment F
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_S20Det); SAMPLER(sampler_S20Det); float4 _S20Fog; float _S20Time;
            CBUFFER_START(UnityPerMaterial)
            float4 _Zen, _Cloud, _Sun, _Dir, _Cover;
            CBUFFER_END
            struct VS { float4 cs : SV_POSITION; float3 d : TEXCOORD0; };
            VS V(float3 p : POSITION) { VS o; o.cs = TransformObjectToHClip(p); o.d = p; return o; }
            float N(float2 uv) { return SAMPLE_TEXTURE2D_LOD(_S20Det, sampler_S20Det, uv, 0).a; }
            half4 F(VS i) : SV_Target
            {
                float3 d = normalize(i.d); float h = max(0, d.y), s = saturate(dot(d, normalize(_Dir.xyz))); float3 c = lerp(_S20Fog.rgb, _Zen.rgb, pow(saturate(h * 1.25), .6));
                if (_Cover.z > 0 && h > .02) { float2 g = d.xz / (d.y + .35) * 90, q = floor(g); float r = frac(sin(dot(q, float2(127.1, 311.7))) * 43758.5453), k = smoothstep(.22, 0, length(frac(g) - .5)); c += k * step(.985, r) * _Cover.z * frac(r * 731.3) * h; }
                c += _Sun.rgb * (pow(s, 7) * .1 + pow(s, 60) * .22);
                float2 uv = d.xz / (d.y + .18) * .07 + _S20Time * .00035; float n = N(uv) * .55 + N(uv * 2.7 + .37) * .3 + N(uv * 6.1 + .11) * .15, m = N(uv + _Dir.xz * .012) * .55 + N(uv * 2.7 + .37 + _Dir.xz * .02) * .3 + .075;
                float k = smoothstep(_Cover.x, _Cover.x + .22, n) * _Cover.y * smoothstep(.0, .22, h); float3 cl = _Cloud.rgb * (1 + (n - m) * 1.6) + _Sun.rgb * pow(s, 5) * .18; c = lerp(c, cl, k);
                c += _Sun.rgb * smoothstep(.99955, .99975, s) * _Cover.w * (1 - k * .92); return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
