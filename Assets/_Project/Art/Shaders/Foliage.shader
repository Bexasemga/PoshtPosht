// Листва v4 (BlenderScripts/posht_foliage.py): карточки с нарисованными листьями, вырез по альфе.
// Нормали — от центра кроны (мягкий объём), цвет вершины: rgb — оттенок листа (sRGB), a — открытость (тень внутри кроны).
// Свет: PBR + просвет солнца сквозь лист + «обёрнутый» рассеянный. Ветер: ствол/крона качаются, листья дрожат;
// одинаков во всех проходах, поэтому тень движется вместе с кроной. MSAA сглаживает вырез (AlphaToMask).
Shader "Posht/Foliage"
{
    Properties
    {
        [MainTexture] _BaseMap("Листья (RGB, A — вырез)", 2D) = "white" {}
        [MainColor] _BaseColor("Оттенок", Color) = (1,1,1,1)
        _Cutoff("Порог выреза", Range(0,1)) = 0.42
        _Smoothness("Гладкость", Range(0,1)) = 0.22
        _Translucency("Просвет", Range(0,2)) = 0.85
        _Wind("Ветер", Range(0,2)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "TransparentCutout" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "Queue" = "AlphaTest" }
        LOD 300
        Cull Off

        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Packages/com.unity.render-pipelines.core/ShaderLibrary/CommonMaterial.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            half _Cutoff, _Smoothness, _Translucency, _Wind;
        CBUFFER_END
        #if defined(LOD_FADE_CROSSFADE)
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/LODCrossFade.hlsl"
        #endif

        struct FA
        {
            float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; half4 col : COLOR;
            UNITY_VERTEX_INPUT_INSTANCE_ID
        };

        float3 FoliageWind(float3 w, float2 uv)
        {
            float3 root = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
            float h = max(0, w.y - root.y);
            float ph = root.x * 0.13 + root.z * 0.17;
            float gust = 0.6 + 0.4 * sin(_Time.y * 0.41 + w.x * 0.045 + w.z * 0.03);
            float sway = (sin(_Time.y * 0.9 + ph) * 0.65 + sin(_Time.y * 1.7 + ph * 2.3) * 0.35) * gust;
            float k = saturate(h / 9.0);
            w.xz += float2(0.8, 0.45) * sway * k * k * 0.55 * _Wind;                      // крона целиком
            float f = _Time.y * 2.6 + dot(w, float3(1.7, 1.1, 1.9));
            float3 leaf = float3(sin(f), sin(f * 1.31 + 1.7) * 0.6, cos(f * 0.87));
            w += leaf * 0.018 * gust * saturate(h * 0.8) * _Wind;                         // дрожь листьев
            return w;
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            AlphaToMask On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct FV
            {
                float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 w : TEXCOORD1; half3 n : TEXCOORD2; half4 col : TEXCOORD3;
                half fog : TEXCOORD4;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 5);
            #ifdef USE_APV_PROBE_OCCLUSION
                float4 probeOcclusion : TEXCOORD6;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            FV vert(FA i)
            {
                FV o = (FV)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.w = FoliageWind(TransformObjectToWorld(i.pos.xyz), i.uv);
                o.cs = TransformWorldToHClip(o.w);
                o.n = TransformObjectToWorldNormal(i.n);
                o.uv = i.uv;
                o.col = half4(SRGBToLinear(i.col.rgb), i.col.a);
                o.fog = ComputeFogFactor(o.cs.z);
                OUTPUT_SH4(o.w, o.n.xyz, GetWorldSpaceNormalizeViewDir(o.w), o.vertexSH, o.probeOcclusion);
                return o;
            }

            half4 frag(FV i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);
            #endif
                half4 t = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv);
                half a = saturate((t.a - _Cutoff) / max(fwidth(t.a), 0.0001) + 0.5);
                clip(a - 0.05);
                half open = i.col.a;

                SurfaceData s = (SurfaceData)0;
                s.albedo = t.rgb * i.col.rgb * _BaseColor.rgb * lerp(0.62h, 1.0h, open);
                s.alpha = 1;
                s.smoothness = _Smoothness;
                s.occlusion = lerp(0.35h, 1.0h, open);
                s.normalTS = half3(0, 0, 1);

                InputData d = (InputData)0;
                d.positionWS = i.w;
                d.normalWS = normalize(i.n);
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(i.w);
                d.shadowCoord = TransformWorldToShadowCoord(i.w);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs);
                d.fogCoord = InitializeInputDataFog(float4(i.w, 1), i.fog);
                d.shadowMask = half4(1, 1, 1, 1);
            #if !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
                d.bakedGI = SAMPLE_GI(i.vertexSH, GetAbsolutePositionWS(d.positionWS), d.normalWS, d.viewDirectionWS, i.cs.xy, i.probeOcclusion, d.shadowMask);
            #else
                d.bakedGI = SampleSHPixel(i.vertexSH, d.normalWS);
            #endif
                half4 c = UniversalFragmentPBR(d, s);

                // просвет: солнце за листом + «обёрнутый» свет на теневой стороне
                Light sun = GetMainLight(d.shadowCoord, i.w, d.shadowMask);
                half nl = dot(d.normalWS, sun.direction);
                half wrap = saturate((nl + 0.55h) / 1.55h) - saturate(nl);
                half back = pow(saturate(dot(-d.viewDirectionWS, normalize(sun.direction - d.normalWS * 0.35h))), 3);
                half3 leaf = s.albedo * half3(1.25, 1.18, 0.55);
                half sh = lerp(0.25h, 1.0h, sun.shadowAttenuation);
                c.rgb += leaf * sun.color * (wrap * 0.55h * sh + back * sun.shadowAttenuation) * _Translucency * open;

                c.rgb = MixFog(c.rgb, d.fogCoord);
                return half4(c.rgb, a);
            }
            ENDHLSL
        }

        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_vertex _ _CASTING_PUNCTUAL_LIGHT_SHADOW
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection; float3 _LightPosition;
            struct SV { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; };
            SV vert(FA i)
            {
                SV o;
                UNITY_SETUP_INSTANCE_ID(i);
                float3 w = FoliageWind(TransformObjectToWorld(i.pos.xyz), i.uv);
            #if _CASTING_PUNCTUAL_LIGHT_SHADOW
                float3 L = normalize(_LightPosition - w);
            #else
                float3 L = _LightDirection;
            #endif
                o.cs = TransformWorldToHClip(ApplyShadowBias(w, L, L));
                o.cs = ApplyShadowClamping(o.cs);
                o.uv = i.uv;
                return o;
            }
            half4 frag(SV i) : SV_Target
            {
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return 0;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            struct SV { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; };
            SV vert(FA i)
            {
                SV o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.cs = TransformWorldToHClip(FoliageWind(TransformObjectToWorld(i.pos.xyz), i.uv));
                o.uv = i.uv;
                return o;
            }
            half4 frag(SV i) : SV_Target
            {
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);
            #endif
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                return i.cs.z;
            }
            ENDHLSL
        }

        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ LOD_FADE_CROSSFADE
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct SV { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; half3 n : TEXCOORD1; };
            SV vert(FA i)
            {
                SV o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.cs = TransformWorldToHClip(FoliageWind(TransformObjectToWorld(i.pos.xyz), i.uv));
                o.uv = i.uv;
                o.n = TransformObjectToWorldNormal(i.n);
                return o;
            }
            half4 frag(SV i) : SV_Target
            {
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);
            #endif
                clip(SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv).a - _Cutoff);
                float3 n = normalize(i.n);
            #if defined(_GBUFFER_NORMALS_OCT)
                float2 o = saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5);
                return half4(PackFloat2To888(o), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
