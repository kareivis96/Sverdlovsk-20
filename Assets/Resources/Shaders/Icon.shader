// Иконки оружия, которые игра снимает сама. Свет и обработка повторяют студию из браузерной версии: три прожектора и несколько светлых панелей.
Shader "S20/Icon"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        Pass
        {
            Cull Off ZWrite On ZTest LEqual
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex Vert
            #pragma fragment Frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/Color.hlsl"
            float4x4 _IconM, _IconP;
            struct A { float3 p : POSITION; float3 n : NORMAL; float4 c : COLOR; float4 m : TEXCOORD1; };
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; float3 c : TEXCOORD1; float3 m : TEXCOORD2; };
            V Vert(A i) { V o; float3 p = mul(_IconM, float4(i.p, 1)).xyz; o.cs = mul(_IconP, float4(p, 1)); o.n = mul((float3x3)_IconM, i.n); o.c = SRGBToLinear(i.c.rgb); o.m = i.m.xyz; return o; }
            // Панель студии: яркость c, направление d, угловой радиус s. Чем шероховатее поверхность, тем шире и тусклее пятно
            float3 Panel(float3 r, float3 d, float s, float3 c, float rough) { float a = rough * rough, q = s * s + a * a, w = sqrt(q); return c * smoothstep(cos(w * 1.35), cos(w * .45), dot(r, normalize(d))) * s * s / q; }
            float3 Env(float3 r, float rough)
            {
                float3 c = float3(.044, .047, .051); c += Panel(r, float3(0, 9, 2), .387, float3(1, .92, .78) * 9, rough); c += Panel(r, float3(-9, 2, 3), .302, float3(.73, .82, 1) * 5, rough); c += Panel(r, float3(9, 1, 2), .298, float3(1, .76, .5) * 4, rough);
                return c + Panel(r, float3(0, -8, 0), .345, float3(.15, .1, .06), rough) + Panel(r, float3(0, 3, -9), .222, float3(.62, .74, 1) * 4, rough);
            }
            float3 Light(float3 n, float3 v, float3 l, float3 c, float3 dif, float3 f0, float a)
            {
                l = normalize(l); float nl = saturate(dot(n, l)); if (nl <= 0) return 0; float3 h = normalize(l + v); float nh = saturate(dot(n, h)), nv = max(.05, dot(n, v)), a2 = a * a, q = nh * nh * (a2 - 1) + 1, D = a2 / (PI * q * q), G = .5 / lerp(2 * nl * nv, nl + nv, a);
                return c * nl * (dif / PI + D * G * (f0 + (1 - f0) * pow(1 - saturate(dot(h, v)), 5)));
            }
            float3 Aces(float3 x)
            {
                x = mul(float3x3(.59719, .35458, .04823, .076, .90834, .01566, .0284, .13383, .83777), x * 1.15 / .6); x = (x * (x + .0245786) - .000090537) / (x * (.983729 * x + .432951) + .238081);
                return saturate(mul(float3x3(1.60475, -.53108, -.07367, -.10208, 1.10813, -.00605, -.00327, -.07276, 1.07602), x));
            }
            half4 Frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 v = float3(0, 0, 1), n = normalize(i.n); if (n.z < 0) n = -n; float rough = max(.06, i.m.x), metal = i.m.y; float3 dif = i.c * (1 - metal), f0 = lerp(.04, i.c, metal), r = reflect(-v, n); float a = rough * rough, nv = saturate(n.z);
                float3 c = dif * (Env(n, 1) * .95) + Env(r, rough) * .95 * (f0 + (max(1 - rough, f0) - f0) * pow(1 - nv, 5));
                c += Light(n, v, float3(-3, 6, 6), float3(1, .89, .72) * 2.6, dif, f0, a) + Light(n, v, float3(5, 1, 4), float3(.48, .63, 1) * 1.1, dif, f0, a) + Light(n, v, float3(2, 4, -6), float3(1, .69, .43) * 1.4, dif, f0, a) + i.c * i.m.z * 4.4;
                return half4(Aces(c), 1);
            }
            ENDHLSL
        }
    }
}
