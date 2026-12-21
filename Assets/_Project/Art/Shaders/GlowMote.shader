// Светящиеся пылинки (2026-12-22): крошечные тёплые искры, что плавают в воздухе и вспыхивают там, где есть свет:
// в солнечных лучах (тень главного света в точке частицы: в тени купола гаснут, в луче горят) и у ближайших ламп
// (до 8 источников приходят глобалами от GlowMotes). Яркость считается в центре частицы, не по углам.
// Вершинные потоки: Position, Color, UV, Center (TEXCOORD1.xyz), StableRandom (TEXCOORD2.x).
Shader "Posht/GlowMote"
{
    Properties
    {
        [HDR] _Color ("Цвет (HDR)", Color) = (2.4, 1.9, 1.3, 1)
        _Sharp ("Резкость ядра", Range(0.5, 8)) = 3
        _Amb ("Фоновая яркость", Range(0, 1)) = 0.08
        _SunGain ("Солнце", Range(0, 4)) = 1.2
        _LampGain ("Лампы", Range(0, 4)) = 1.4
    }
    SubShader
    {
        Tags { "Queue" = "Transparent+10" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend One One
        ZWrite Off
        Cull Off
        Pass
        {
            Name "GlowMote"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _SHADOWS_SOFT
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            CBUFFER_START(UnityPerMaterial) half4 _Color; half _Sharp; half _Amb; half _SunGain; half _LampGain; CBUFFER_END
            float4 _PoshtMoteLP[8];   // xyz — позиция лампы, w — радиус
            float4 _PoshtMoteLC[8];   // rgb — цвет×сила
            float _PoshtMoteFade;     // общая прозрачность (дождь, тир)
            float _PoshtNight;

            struct A { float4 pos : POSITION; float4 col : COLOR; float2 uv : TEXCOORD0; float3 center : TEXCOORD1; float rnd : TEXCOORD2; };
            struct V { float4 pos : SV_POSITION; half4 col : COLOR; float2 uv : TEXCOORD0; float fog : TEXCOORD1; };

            V vert(A i)
            {
                V o;
                float3 ws = TransformObjectToWorld(i.pos.xyz);
                float3 c = i.center;      // мир (система частиц в World)
                o.pos = TransformWorldToHClip(ws);
                o.uv = i.uv * 2 - 1;

                // солнце: свет попадает только там, где главный свет не закрыт куполом
                float4 sc = TransformWorldToShadowCoord(c);
                Light ml = GetMainLight(sc);
                half sunLum = saturate(max(ml.color.r, max(ml.color.g, ml.color.b)) * 0.35);
                half3 b = ml.color * ml.shadowAttenuation * saturate(sunLum * 2) * _SunGain * 0.35;

                // лампы
                half3 lamp = 0;
                [unroll] for (int k = 0; k < 8; k++)
                {
                    float4 lp = _PoshtMoteLP[k];
                    float d = distance(c, lp.xyz);
                    float a = saturate(1 - d / max(lp.w, 0.01));
                    lamp += _PoshtMoteLC[k].rgb * (a * a);
                }
                b += lamp * _LampGain;
                b += _Amb;

                // мерцание: у каждой пылинки свой ритм
                float tw = 0.65 + 0.35 * sin(_Time.y * (1.3 + 2.2 * i.rnd) + i.rnd * 40.0);
                // у самой камеры и вдали пылинки тают
                float dist = distance(c, _WorldSpaceCameraPos);
                float fade = smoothstep(0.5, 1.6, dist) * (1 - smoothstep(22, 34, dist));
                o.col = half4(i.col.rgb * b * tw, i.col.a * fade * _PoshtMoteFade);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float r = length(i.uv);
                float core = pow(saturate(1 - r), _Sharp);
                half3 c = _Color.rgb * i.col.rgb * (core * i.col.a);
                c = MixFogColor(c, half3(0, 0, 0), i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
