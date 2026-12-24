// Контактная окклюзия (2026-12-22): мягкие тёмные пятна под колоннами, прилавками, ящиками и опорами — то, чего не
// дают пробы света (APV грубее 0.5 м) и SSAO (теряет контакт на малых предметах). Все пятна сцены — один меш.
// Вершины: uv — координаты в прямоугольнике (−1…1), цвет.rg — доля габарита по осям, цвет.a — сила пятна. Не зависит от времени суток: тень
// контакта есть всегда (ночью лампы её лишь слегка размывают). Тает в дымке вместе с землёй.
Shader "Posht/ContactAO"
{
    Properties { _Color ("Цвет", Color) = (0.07, 0.05, 0.04, 1) _Strength ("Сила", Range(0, 1)) = 1 }
    SubShader
    {
        Tags { "Queue" = "Transparent-60" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Offset -2, -2
        Pass
        {
            Name "ContactAO"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            CBUFFER_START(UnityPerMaterial) half4 _Color; half _Strength; CBUFFER_END
            float4 _PoshtCover;      // x — снег: на снегу тень контакта светлее и холоднее
            struct A { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                float3 w = TransformObjectToWorld(i.pos.xyz);
                i.col.a *= 1 - 0.55 * _PoshtCover.x * step(37.0, length(w.xz)) * step(-1.0, w.y);
                o.col = i.col; o.uv = i.uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                // внутри габарита предмета — полная сила (его всё равно закрывает сам предмет), наружу — мягкий спад
                // на ширину отступа; i.col.rg — доля габарита от половины пятна по осям
                float2 q = abs(i.uv);
                float2 ex = max(q - i.col.rg, 0) / max(1 - i.col.rg, 0.0001);
                float d = length(ex);
                float a = 1 - smoothstep(0, 1, d);
                a = a * a;
                a *= i.col.a * _Strength * _Color.a;
                a *= ComputeFogIntensity(i.fog);
                return half4(_Color.rgb, a);
            }
            ENDHLSL
        }
    }
}
