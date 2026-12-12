// Солнечные лучи в экранном пространстве (MEDIUM/HIGH/ULTRA — дешёвая замена объёмного света).
// Проход 0 — маска: только небо (пиксели без геометрии) вокруг солнца, с яркостью ореола.
// Проход 1 — радиальное размытие к солнцу: силуэты купола, деревьев и навесов дают «щели» лучей.
// Проход 2 — сложение с кадром до постобработки (тонмаппинг и bloom поверх).
// Параметры ставит SunShaftsFeature: _PoshtShaftSun (xy — солнце на экране, z — видимость), _PoshtShaftColor, _PoshtShaftParams.
Shader "Hidden/Posht/SunShafts"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"

        float4 _PoshtShaftSun;     // xy — экранные uv солнца, z — видимость 0..1, w — аспект экрана
        float4 _PoshtShaftColor;   // цвет лучей (×сила)
        float4 _PoshtShaftParams;  // x — радиус ореола, y — длина шага размытия, z — затухание, w — сэмплов
        TEXTURE2D_X(_PoshtShaftTex);

        half4 Mask(Varyings input) : SV_Target
        {
            float2 uv = input.texcoord.xy;
            float d = SampleSceneDepth(uv);
        #if UNITY_REVERSED_Z
            float sky = d <= 1e-6 ? 1 : 0;
        #else
            float sky = d >= 1 - 1e-6 ? 1 : 0;
        #endif
            float2 v = uv - _PoshtShaftSun.xy;
            v.x *= _PoshtShaftSun.w;
            float glow = saturate(1 - length(v) / _PoshtShaftParams.x);
            glow = glow * glow;
            // небо светлее у солнца, облака в маске тоже дают тени лучей
            half lum = dot(SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb, half3(0.3, 0.5, 0.2));
            return half4(sky * glow * saturate(lum * 0.9).xxx, 1);
        }

        half4 Radial(Varyings input) : SV_Target
        {
            float2 uv = input.texcoord.xy;
            float2 delta = (_PoshtShaftSun.xy - uv) * _PoshtShaftParams.y;
            int n = (int)_PoshtShaftParams.w;
            half3 acc = 0;
            half w = 1, wsum = 0;
            for (int i = 0; i < n; i++)
            {
                acc += SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb * w;
                wsum += w;
                w *= _PoshtShaftParams.z;
                uv += delta / n;
            }
            return half4(acc / max(wsum, 1e-3), 1);
        }

        half4 Composite(Varyings input) : SV_Target
        {
            float2 uv = input.texcoord.xy;
            half3 col = SAMPLE_TEXTURE2D_X(_BlitTexture, sampler_LinearClamp, uv).rgb;
            half3 s = SAMPLE_TEXTURE2D_X(_PoshtShaftTex, sampler_LinearClamp, uv).rgb;
            // экранное сложение: лучи не пересвечивают и без того яркое
            half3 add = s * _PoshtShaftColor.rgb * _PoshtShaftSun.z;
            return half4(col + add * (1 - saturate(col * 0.35)), 1);
        }
        ENDHLSL

        Pass
        {
            Name "Mask"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Mask
            ENDHLSL
        }
        Pass
        {
            Name "Radial"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Radial
            ENDHLSL
        }
        Pass
        {
            Name "Composite"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Composite
            ENDHLSL
        }
    }
}
