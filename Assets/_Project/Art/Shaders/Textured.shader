// Этап 6 (текстуры): общий шейдер текстурных групп M_TEX_<группа> (Wood, Cloth, Goods...).
// Текстуры — массивы слоёв (Texture2DArray): цвет sRGB, нормали (OpenGL, линейно), маска (R AO, G гладкость, B металл).
// Номер слоя и сила ветра закодированы в UV0 (BlenderScripts/posht_tex.py):
//   U = u + 32 + 64*слой  (постоянен на грани — раскодируем во фрагменте),
//   V = v + 32 + 64*ветер (0..7 по вершинам — снимаем в ВЕРШИННОМ шейдере, до интерполяции).
// Ткань с ветром колышется так же, как в Posht/Surface. Свойства — как у URP Lit (тот же CBUFFER:
// SRP Batcher, проходы тени/глубины берём у Lit через UsePass). _BumpScale — сила нормалей,
// _Smoothness — множитель гладкости маски, _OcclusionStrength — сила AO маски.
Shader "Posht/Textured"
{
    Properties
    {
        _AlbedoArr("Цвет (массив)", 2DArray) = "" {}
        _NormalArr("Нормали (массив)", 2DArray) = "" {}
        _MaskArr("Маска R AO, G гладкость, B металл (массив)", 2DArray) = "" {}
        [MainColor] _BaseColor("Оттенок", Color) = (1,1,1,1)
        _BumpScale("Сила нормалей", Float) = 1
        _Smoothness("Множитель гладкости", Range(0,2)) = 1
        _OcclusionStrength("Сила AO", Range(0,1)) = 1
        [HideInInspector][MainTexture] _BaseMap("", 2D) = "white" {}
        _Parallax("Просвет солнца сквозь навес (низ ткани)", Range(0,1)) = 0
        [HideInInspector] _Metallic("", Range(0,1)) = 0
        [HideInInspector] _Cutoff("", Range(0,1)) = 0.5
        [HideInInspector] _SmoothnessTextureChannel("", Float) = 0
        [HideInInspector] _Surface("", Float) = 0
        [HideInInspector] _Cull("", Float) = 2
        [HideInInspector] _AlphaClip("", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "Queue" = "Geometry" }
        LOD 300
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma require 2darray
            #pragma vertex TexVert
            #pragma fragment TexFrag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #define _NORMALMAP 1
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            #include "PoshtSeason.hlsl"
            TEXTURE2D_ARRAY(_AlbedoArr); SAMPLER(sampler_AlbedoArr);
            TEXTURE2D_ARRAY(_NormalArr);
            TEXTURE2D_ARRAY(_MaskArr);

            Varyings TexVert(Attributes v)
            {
                float k = floor(v.texcoord.y / 64.0);
                v.texcoord.y -= k * 64.0;                 // снять код ветра до интерполяции
                float wind = k / 7.0;
                if (wind > 0.001)
                {
                    float3 w = TransformObjectToWorld(v.positionOS.xyz);
                    float ph = w.x * 0.9 + w.z * 0.7;
                    float g = sin(_Time.y * 2.3 + ph) * 0.6 + sin(_Time.y * 3.7 + ph * 1.9) * 0.4;
                    float gust = 0.55 + 0.45 * sin(_Time.y * 0.37 + w.x * 0.05 + w.z * 0.03);
                    gust *= WindGain();
                    float push = WindGust(w.xz);
                    g += push * (1.2 + 1.1 * sin(_Time.y * 9.0 + ph * 3.1));             // порыв надувает полотно и полощет край
                    w.y += g * 0.035 * gust * wind;
                    w.xz += float2(0.6, 0.3) * (g * 0.015 * gust + push * 0.05) * wind;
                    v.positionOS.xyz = TransformWorldToObject(w);
                }
                return LitPassVertex(v);
            }

            void TexFrag(Varyings input, out half4 outColor : SV_Target0)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif
                float sl = floor(input.uv.x / 64.0);
                float2 uv = float2(input.uv.x - sl * 64.0 - 32.0, input.uv.y - 32.0);
                half4 a = SAMPLE_TEXTURE2D_ARRAY(_AlbedoArr, sampler_AlbedoArr, uv, sl);
                half4 m = SAMPLE_TEXTURE2D_ARRAY(_MaskArr, sampler_AlbedoArr, uv, sl);
                half3 n = SAMPLE_TEXTURE2D_ARRAY(_NormalArr, sampler_AlbedoArr, uv, sl).xyz * 2.0h - 1.0h;
                n.xy *= _BumpScale;
                n = normalize(n);

                SurfaceData s = (SurfaceData)0;
                s.albedo = a.rgb * _BaseColor.rgb;
                s.alpha = 1;
                s.metallic = m.b;
                s.smoothness = saturate(m.g * _Smoothness);
                s.normalTS = n;
                s.occlusion = lerp(1.0h, m.r, (half)_OcclusionStrength);

                InputData d;
                InitializeInputData(input, s.normalTS, d);
                InitializeBakedGIData(input, d);
                half4 color = UniversalFragmentPBR(d, s);
                // навес на солнце: изнанка ткани светится своим цветом (только улица — под куполом солнца на ткани нет)
                half under = saturate(-input.normalWS.y * 1.6h - 0.5h) * (half)_Parallax * step(36.5, length(input.positionWS.xz));
                if (under > 0.001h)
                {
                    Light sun = GetMainLight();
                    color.rgb += s.albedo * sun.color * (saturate(sun.direction.y * 1.4h) * under * 0.4h);
                }
                color.rgb = MixFog(color.rgb, d.fogCoord);
                outColor = half4(color.rgb, 1);
            }
            ENDHLSL
        }
        UsePass "Universal Render Pipeline/Lit/SHADOWCASTER"
        UsePass "Universal Render Pipeline/Lit/DEPTHONLY"
        UsePass "Universal Render Pipeline/Lit/DEPTHNORMALS"
    }
    FallBack "Universal Render Pipeline/Lit"
}
