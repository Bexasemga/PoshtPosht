// Объёмный свет и туман (профиль HIGH). Проход 0 — марш лучом от камеры в половинном разрешении:
// на каждом шаге — карта теней солнца (лучи сквозь навесы и арки) и высотная плотность дымки,
// рассеяние по Хеньи–Гринстейну (ярко против солнца). Проход 1 — сложение с кадром (ослабление + свечение).
Shader "Hidden/Posht/VolumetricLight"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off

        HLSLINCLUDE
        #define _MAIN_LIGHT_SHADOWS_CASCADE 1
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
        #include "PoshtCloudShadow.hlsl"

        float4 _PoshtVolParams;   // x — плотность, y — высота спада, z — анизотропия g, w — дальность марша
        float4 _PoshtVolColor;    // цвет рассеянного солнца (×интенсивность)
        float4 _PoshtVolAmbient;  // цвет дымки без солнца
        float _PoshtVolSteps;
        TEXTURE2D_X(_PoshtVolTex);
        float4 _PoshtVolTex_TexelSize;

        float IGN(float2 p) { return frac(52.9829189 * frac(dot(p, float2(0.06711056, 0.00583715)))); }

        half4 March(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord.xy;
            float depth = SampleSceneDepth(uv);
        #if !UNITY_REVERSED_Z
            depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
        #endif
            float3 wpos = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
            float3 cam = _WorldSpaceCameraPos;
            float3 ray = wpos - cam;
            float len = length(ray);
            float3 dir = ray / max(len, 1e-4);
            float maxD = min(len, _PoshtVolParams.w);
            int steps = (int)_PoshtVolSteps;
            float stepLen = maxD / steps;

            float mu = dot(dir, _MainLightPosition.xyz);   // направление на солнце
            float g = _PoshtVolParams.z;
            float phase = (1 - g * g) / (4 * PI * pow(max(1 + g * g - 2 * g * mu, 1e-3), 1.5));
            phase = phase * 4 * PI * 0.25 + 0.15;   // плюс немного изотропного рассеяния

            float jitter = IGN(input.positionCS.xy + _Time.y * 61.0);
            float trans = 1;
            float3 scatter = 0;
            [loop] for (int s = 0; s < steps; s++)
            {
                float d = (s + jitter) * stepLen;
                float3 p = cam + dir * d;
                float dens = _PoshtVolParams.x * exp(-max(p.y, 0) * _PoshtVolParams.y);
                float4 sc = TransformWorldToShadowCoord(p);
                half sh = SAMPLE_TEXTURE2D_SHADOW(_MainLightShadowmapTexture, sampler_LinearClampCompare, sc.xyz);
                sh = (sc.z <= 0 || sc.z >= 1) ? 1 : sh;   // за пределами теней — освещено
                float3 light = _PoshtVolColor.rgb * sh * PoshtCloudShadow(p) * phase + _PoshtVolAmbient.rgb;
                float ext = dens * stepLen;
                scatter += trans * light * ext;
                trans *= exp(-ext);
            }
            return half4(scatter, trans);
        }

        half4 Composite(Varyings input) : SV_Target
        {
            UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            float2 uv = input.texcoord.xy;
            half4 col = SAMPLE_TEXTURE2D_X_LOD(_BlitTexture, sampler_LinearClamp, uv, 0);
            float2 o = _PoshtVolTex_TexelSize.xy * 0.75;
            half4 v = SAMPLE_TEXTURE2D_X_LOD(_PoshtVolTex, sampler_LinearClamp, uv + float2( o.x,  o.y), 0)
                    + SAMPLE_TEXTURE2D_X_LOD(_PoshtVolTex, sampler_LinearClamp, uv + float2(-o.x,  o.y), 0)
                    + SAMPLE_TEXTURE2D_X_LOD(_PoshtVolTex, sampler_LinearClamp, uv + float2( o.x, -o.y), 0)
                    + SAMPLE_TEXTURE2D_X_LOD(_PoshtVolTex, sampler_LinearClamp, uv + float2(-o.x, -o.y), 0);
            v *= 0.25;
            // небо (глубина = дальняя плоскость) не гасим: дымка там уже нарисована небом
            return half4(col.rgb * v.a + v.rgb, col.a);
        }
        ENDHLSL

        Pass
        {
            Name "March"
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment March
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
