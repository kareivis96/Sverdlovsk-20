// Собирает простые шейдеры мира: они отличаются только набором #define. Запуск: node Tools/make-shaders.mjs
import { writeFileSync } from 'node:fs';
const dir = new URL('../Assets/Resources/Shaders/', import.meta.url);
const LIST = {
  Prop: { d: 'VPBR CUTOUT VISSHADE AOG GRIME SWAY', cull: 'Back', note: 'Объекты мира, деревья, контейнеры' },
  Actor: { d: 'VPBR ACTOR DRY', cull: 'Back', note: 'Люди и их оружие' },
  Wall: { d: 'TEXD CUTWALL VISSHADE AOG SECTION', cull: 'Off', note: 'Стены' },
  Plain: { d: 'CUTWALL VISSHADE AOG', cull: 'Off', note: 'Верх стен и торцы брёвен' },
  Roof: { d: 'TEXD CUTWALL', cull: 'Off', note: 'Крыши' },
  RoofDeco: { d: 'VPBR CUTWALL GRIME', cull: 'Back', note: 'Трубы и окна на крышах' },
  Item: { d: 'VPBR DRY', cull: 'Back', note: 'Мелкие предметы без выреза' },
  Floor: { d: 'TEXD VISSHADE', cull: 'Back', note: 'Полы: темнее у стен', frag: `
half4 FragS(VaryS i) : SV_Target
{
    Clip(i); Surf s = Material_(i, 1); Common(s, i); float2 e = i.a.zw - abs(i.a.xy); s.alb *= lerp(.45, 1, smoothstep(.05, 1.1, min(e.x, e.y)));
    return half4(Finish(Lit(s, i), i), 1);
}` },
  Grass: { d: 'VPBR VISSHADE SWAY GRASSBEND', cull: 'Off', note: 'Пучки травы: цвет берут у земли под собой', frag: `
half4 FragS(VaryS i) : SV_Target
{
    UNITY_SETUP_INSTANCE_ID(i); Clip(i); Surf s = Material_(i, 1); s.n = normalize(float3(i.n.x * .3, 1, i.n.z * .3)); float2 o = float2(UNITY_MATRIX_M[0][3], -UNITY_MATRIX_M[2][3]) / _S20Ground.x;
    float3 g = SAMPLE_TEXTURE2D_LOD(_MainTex, sampler_MainTex, o, 2).rgb; float h = frac(sin(dot(o, float2(1271.1, 3117.7))) * 4375.5); s.alb = g * i.a.rgb * float3(1.1, 1, .86) * (1.02 + h * .4);
    Common(s, i); return half4(Finish(Lit(s, i), i), 1);
}` },
  Ground: { d: 'VISSHADE', cull: 'Back', note: 'Земля: цвет карты и три вида деталей с неровными границами', frag: `
half4 FragS(VaryS i) : SV_Target
{
    float2 gq = float2(i.w.x, -i.w.z); float S = _S20Ground.x; float g1 = DET(gq * .045).a, g2 = DET(gq * .045 + float2(.5, .31)).a;
    float2 gj = ((float2(g1, g2) - .5) * 2.2 + (DET(gq * .21).rg - .5) * .45) * (1 - SAMPLE_TEXTURE2D(_WgtTex, sampler_WgtTex, gq / S).b * .85), guv = (gq + gj) / S;
    float3 gw = SAMPLE_TEXTURE2D(_WgtTex, sampler_WgtTex, guv).rgb, d1 = DET(gq * .27).rgb, d2 = DET(float2(gq.x * .8 + gq.y * .6, gq.y * .8 - gq.x * .6) * .12).rgb, d3 = DET(float2(gq.x * .6 - gq.y * .8, gq.y * .6 + gq.x * .8) * .62).rgb;
    float3 gk = float3(d1.r * .62 + d2.r * .38, d3.g * .7 + d1.g * .3, d3.b * .45 + d1.b * .55); float gd = dot(gw, (gk - float3(.52, .5, .5)) * float3(1.7, 2, .8) + .95) / max(.01, gw.r + gw.g + gw.b);
    Surf s; s.emi = 0; s.ao = 1; s.metal = 0; s.rough = .95; s.alb = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, guv).rgb * max(.15, gd) * (.86 + .28 * g1);
    // Опавшие листья
    float2 lc = gq * 2.3, li = floor(lc), h = frac(sin(float2(dot(li, float2(127.1, 311.7)), dot(li, float2(269.5, 183.3)))) * 43758.5453), lf = frac(lc) - .5 - (h - .5) * .6; float an = h.x * 6.3, lm = smoothstep(.62, .7, DET(gq * .017 + .2).a) * step(.35, h.y);
    lf = float2(lf.x * cos(an) - lf.y * sin(an), (lf.x * sin(an) + lf.y * cos(an)) * 1.9); s.alb = lerp(s.alb, lerp(float3(.42, .26, .05), float3(.3, .13, .04), h.x), lm * step(length(lf), .1) * (1 - gw.b * .7));
    // Рельеф из той же детали: комья земли и трава ловят низкое солнце
    float e = .06; float2 q = gq * .62; float h0 = dot(DET(q).rgb, gw), hx = dot(DET(q + float2(e, 0) * .62).rgb, gw), hy = dot(DET(q + float2(0, e) * .62).rgb, gw); float k = lerp(.9, .3, gw.b); s.n = normalize(float3((h0 - hx) * k, 1, -(h0 - hy) * k));
    // Лужи после дождя
    float pd = _S20Env.z * smoothstep(.56, .64, DET(gq * .031 + .63).a + (gw.g - gw.r) * .06 + gw.b * .03); s.alb = lerp(s.alb, s.alb * .45, pd); s.n = normalize(lerp(s.n, float3(0, 1, 0), pd));
    Common(s, i); s.rough = lerp(s.rough, .1, smoothstep(.86, .93, pd)); return half4(Finish(Lit(s, i), i), 1);
}` },
  Water: { d: 'VISSHADE DRY', cull: 'Back', note: 'Пруд', frag: `
half4 FragS(VaryS i) : SV_Target
{
    float2 q = i.w.xz; float a = DET(q * .13 + float2(_S20Time * .012, _S20Time * .007)).a + DET(q * .31 - float2(_S20Time * .01, _S20Time * .016)).a; Surf s; s.emi = 0; s.ao = 1; s.metal = .1; s.rough = .1; s.alb = lerp(float3(.018, .026, .02), float3(.09, .1, .05), smoothstep(.75, 1.3, a));
    float e = .05; float n0 = DET(q * .4 + _S20Time * .02).a, nx = DET((q + float2(e, 0)) * .4 + _S20Time * .02).a, nz = DET((q + float2(0, e)) * .4 + _S20Time * .02).a; s.n = normalize(float3((n0 - nx) * .8, 1, (n0 - nz) * .8));
    return half4(Finish(Lit(s, i), i), 1);
}` },
};
for (const [name, o] of Object.entries(LIST)) {
  const inst = name === 'Grass';
  const pass = (n, mode, v, f, state, extra) => `        Pass
        {
            Name "${n}" Tags { "LightMode" = "${mode}" }
            ${state}
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ${v}
            #pragma fragment ${f}
${extra}
            ENDHLSL
        }
`;
  const defs = o.d.split(' ').map((d) => '        #define ' + d).join('\n') + (o.frag ? '\n        #define CUSTOM_FRAG' : '');
  const inc = '            #include "S20.hlsl"';
  writeFileSync(new URL(name + '.shader', dir), `// ${o.note}. Файл собран Tools/make-shaders.mjs, правьте там.
Shader "S20/${name}"
{
    Properties
    {
        _MainTex ("Цвет", 2D) = "white" {} _NormTex ("Нормали", 2D) = "bump" {} _WgtTex ("Веса", 2D) = "black" {}
        _Color ("Оттенок", Color) = (1,1,1,1) _Lo ("Низ", Color) = (1,1,1,1) _Hi ("Верх", Color) = (1,1,1,1) _Line ("Полоса", Color) = (1,1,1,1)
        _Rough ("Шероховатость", Float) = 0.92 _Metal ("Металл", Float) = 0 _Fade ("Видимость", Float) = 1 _Flash ("Вспышка", Float) = 0 _TexM ("Плиток на метр", Float) = 0.5 _Paint ("Двухцветная окраска", Float) = 0 _Alpha ("Прозрачность", Float) = 1 _Emit ("Свечение", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        HLSLINCLUDE
${defs}
        ENDHLSL
${pass('Forward', 'UniversalForward', 'VertS', 'FragS', `Cull ${o.cull}`, `            #include_with_pragmas "Variants.hlsl"\n${inc}${o.frag ? o.frag.replace(/^/gm, '            ') : ''}`)}${name === 'Ground' || name === 'Water' || name === 'Floor' ? '' : pass('ShadowCaster', 'ShadowCaster', 'VertShadow', 'FragShadow', 'ZWrite On ZTest LEqual ColorMask 0 Cull Off', `            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW\n${inst ? '            #pragma multi_compile_instancing\n' : ''}${inc}`)}${pass('DepthOnly', 'DepthOnly', 'VertS', 'FragDepth', `ZWrite On ColorMask R Cull ${o.cull}`, `${inst ? '            #pragma multi_compile_instancing\n' : ''}${inc}`)}${pass('DepthNormals', 'DepthNormals', 'VertS', 'FragDepthNormals', `ZWrite On Cull ${o.cull}`, `${inst ? '            #pragma multi_compile_instancing\n' : ''}${inc}`)}    }
}
`);
}
console.log('Шейдеров: ' + Object.keys(LIST).length);
