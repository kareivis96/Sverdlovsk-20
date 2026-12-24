// Собирает шейдеры эффектов: разные входные функции и режимы смешивания. Запуск: node Tools/make-fx-shaders.mjs
import { writeFileSync } from 'node:fs';
const dir = new URL('../Assets/Resources/Shaders/', import.meta.url);
const LIST = {
  SpriteAdd: ['VertSprite', 'FragSprite', 'SrcAlpha One', 'Transparent+6'], SpriteAlpha: ['VertSprite', 'FragSprite', 'SrcAlpha OneMinusSrcAlpha', 'Transparent+5'], Beam: ['VertBeam', 'FragBeam', 'One OneMinusSrcAlpha', 'Transparent+7'],
  Stain: ['VertPlain', 'FragStain', 'SrcAlpha OneMinusSrcAlpha', 'Transparent-20', 'Offset -2, -2'], Ring: ['VertPlain', 'FragRing', 'SrcAlpha OneMinusSrcAlpha', 'Transparent-10', 'Offset -3, -3'], Disc: ['VertPlain', 'FragDisc', 'SrcAlpha OneMinusSrcAlpha', 'Transparent-12', 'Offset -3, -3'], Shaft: ['VertPlain', 'FragShaft', 'One One', 'Transparent+4'], Rain: ['VertRain', 'FragRain', 'SrcAlpha OneMinusSrcAlpha', 'Transparent+8'],
};
for (const [name, [v, f, blend, queue, extra = '']] of Object.entries(LIST)) writeFileSync(new URL('Fx' + name + '.shader', dir), `// Файл собран Tools/make-fx-shaders.mjs, правьте там.
Shader "S20/Fx${name}"
{
    Properties { _MainTex ("Рисунок", 2D) = "white" {} _Color ("Цвет", Color) = (1,1,1,1) _Open ("Открытость", Float) = 0 _Soft ("Мягкий край", Float) = 0 }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "${queue}" "IgnoreProjector" = "True" }
        Pass
        {
            Tags { "LightMode" = "UniversalForward" }
            Blend ${blend} ZWrite Off Cull Off ${extra}
            HLSLPROGRAM
            #pragma target 4.5
            #pragma vertex ${v}
            #pragma fragment ${f}
            #include "Fx.hlsl"
            ENDHLSL
        }
    }
}
`);
console.log('Шейдеров эффектов: ' + Object.keys(LIST).length);
