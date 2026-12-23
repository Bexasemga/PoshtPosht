// Пятна света от фонарей вдали (2026-12-17). Настоящие источники включаются только ближайшие к камере (бюджет
// NightLights), а у дальних палаток и фонарей на земле/прилавке лежит мягкое аддитивное пятно цвета лампы.
// Пятно гаснет ближе _PoshtPoolNear (там светят настоящие источники) и днём (_PoshtNight от DayCycle).
// Вершины: цвет = цвет лампы × сила, uv — координаты в круге (−1…1).
Shader "Posht/LightPool"
{
    SubShader
    {
        Tags { "RenderType"="Transparent" "Queue"="Transparent-50" "RenderPipeline"="UniversalPipeline" "IgnoreProjector"="True" }
        Pass
        {
            Name "LightPool"
            Blend One One
            ZWrite Off
            Cull Off
            Offset -1, -1

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            float _PoshtNight;
            float _PoshtPoolNear;

            struct A { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float3 ws : TEXCOORD1; float fog : TEXCOORD2; };

            V vert(A i)
            {
                V o;
                o.ws = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(o.ws);
                o.col = i.col;
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float r2 = dot(i.uv, i.uv);
                // спад как у настоящей лампы: яркое ядро, длинный мягкий хвост
                float fall = saturate(1.0 - r2);
                fall = fall * fall * (0.35 + 0.65 / (1.0 + 6.0 * r2));
                float d = distance(_WorldSpaceCameraPos, i.ws);
                float nearK = smoothstep(_PoshtPoolNear * 0.8, _PoshtPoolNear * 0.8 + 6.0, d);
                half3 c = i.col.rgb * fall * 1.7 * nearK * saturate(_PoshtNight);
                c = MixFogColor(c, half3(0, 0, 0), i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
