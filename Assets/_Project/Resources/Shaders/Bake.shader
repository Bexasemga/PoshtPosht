// Еда на огне (2026-12-24): лепёшка и шашлык проходят путь от сырого к румяному и горелому. _Bake — верхняя сторона, _Bake2 — нижняя: 0 сырое, 1 готово, 2 уголь.
// Румянец ложится пятнами: сначала на буграх и по краю. Сырое тесто матовое, мясо влажное, готовое блестит жиром.
Shader "Posht/Bake"
{
    Properties
    {
        [MainTexture] _BaseMap ("Готовая лепёшка", 2D) = "white" {}
        [MainColor] _BaseColor ("Цвет", Color) = (1, 1, 1, 1)
        _Kind ("0 — лепёшка, 1 — мясо", Float) = 0
        _Bake ("Верх", Range(0, 2)) = 0
        _Bake2 ("Низ", Range(0, 2)) = 0
        _Heat ("Отсвет жара", Float) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Back
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _Kind, _Bake, _Bake2, _Heat;
        CBUFFER_END
        void Drape(inout float3 p, inout float3 n, float2 uv, float rope, out float3 w, out float3 wn)
        {
            w = TransformObjectToWorld(p); wn = TransformObjectToWorldNormal(n);
        }
        ENDHLSL

        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float2 k : TEXCOORD1; };
            struct V
            {
                float4 cs : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float4 uv : TEXCOORD2; float3 obj : TEXCOORD6; float3 on : TEXCOORD7; half fog : TEXCOORD5;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 3);
            #ifdef USE_APV_PROBE_OCCLUSION
                float4 probeOcclusion : TEXCOORD4;
            #endif
            };

            V vert(A i)
            {
                V o = (V)0;
                o.obj = i.pos.xyz; o.on = i.n;
                Drape(i.pos.xyz, i.n, i.uv, i.k.x, o.w, o.n);
                o.cs = TransformWorldToHClip(o.w);
                o.uv = float4(i.uv, i.pos.xz);
                o.fog = ComputeFogFactor(o.cs.z);
                OUTPUT_SH4(o.w, o.n.xyz, GetWorldSpaceNormalizeViewDir(o.w), o.vertexSH, o.probeOcclusion);
                return o;
            }

            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y); }

            float Hash3(float3 p) { p = frac(p * float3(0.1031, 0.1030, 0.0973) + 0.137); p += dot(p, p.yzx + 33.33); return frac((p.x + p.y) * p.z); }
            float Noise3(float3 p)
            {
                float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); float2 e = float2(0, 1);
                return lerp(lerp(lerp(Hash3(i), Hash3(i + e.yxx), f.x), lerp(Hash3(i + e.xyx), Hash3(i + e.yyx), f.x), f.y),
                            lerp(lerp(Hash3(i + e.xxy), Hash3(i + e.yxy), f.x), lerp(Hash3(i + e.xyy), Hash3(i + 1), f.x), f.y), f.z);
            }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 view = GetWorldSpaceNormalizeViewDir(i.w), N = normalize(i.n), P = i.obj;
                half smooth_, occ_ = 1; half3 col, glow = 0;
                float big = Noise3(P * 38 + 3), fine = Noise3(P * 170 + 11);
                float bake = _Bake;
                if (_Kind < 0.5)
                {
                    half3 done = SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, i.uv.xy).rgb;
                    float lum = dot(done, half3(0.3, 0.6, 0.1)), rim = saturate(length(i.uv.xy * 2 - 1));
                    half3 raw = half3(0.90, 0.84, 0.70) * (0.92 + 0.12 * fine);
                    raw = lerp(raw, half3(0.98, 0.96, 0.90), smoothstep(0.55, 0.75, big) * 0.6);            // мука
                    float k = saturate(bake * 1.5 - 0.5 * lum - 0.25 * (1 - rim) + (big - 0.5) * 0.35);
                    col = lerp(raw, done, smoothstep(0.05, 0.85, k));
                    float over = saturate((bake - 1.05) * 1.7 + (big - 0.55) * 0.9 + (rim - 0.6) * 0.5) * step(1.0, bake);
                    col = lerp(col, half3(0.045, 0.028, 0.02), smoothstep(0.1, 0.8, over));
                    smooth_ = lerp(0.16, 0.42, saturate(bake)) * (1 - 0.6 * over);
                }
                else
                {
                    float side = smoothstep(-0.35, 0.35, normalize(i.on).y); bake = lerp(_Bake2, _Bake, side);
                    float fat = step(4.5 / 16, i.uv.x), tone = i.uv.y;
                    float fibre = Noise(float2(P.x * 420, dot(P.yz, float2(90, 70)))) * 0.6 + fine * 0.4;
                    half3 raw = fat > 0.5 ? half3(0.93, 0.82, 0.74) : lerp(half3(0.42, 0.06, 0.055), half3(0.66, 0.16, 0.13), fibre * 0.7 + tone * 0.3);
                    half3 done = fat > 0.5 ? lerp(half3(0.86, 0.58, 0.24), half3(0.60, 0.30, 0.09), big) : lerp(half3(0.20, 0.085, 0.035), half3(0.48, 0.23, 0.09), fibre * 0.6 + tone * 0.35);
                    col = lerp(raw, done, smoothstep(0.1, 0.85, bake + (big - 0.5) * 0.3));
                    float ch = saturate((bake - 0.75) * 1.0 + (big - 0.62) * 2.2);                           // подпалины, потом уголь
                    col = lerp(col, half3(0.030, 0.020, 0.016), smoothstep(0.15, 0.85, ch));
                    float spice = step(0.80, fine) * step(0.25, bake); col = lerp(col, half3(0.55, 0.16, 0.03), spice * 0.45);
                    smooth_ = lerp(0.62, 0.74, saturate(bake)) * lerp(1, 0.35, saturate(bake - 1.1));
                    float3 g = float3(Noise(P.xy * 260), Noise(P.yz * 260), Noise(P.zx * 260)) - 0.5; N = normalize(N + g * 0.55);
                    glow = half3(1.0, 0.24, 0.03) * smoothstep(0.70, 0.86, fine) * saturate(bake - 1.25) * 1.5;   // тлеет
                }
                col *= _BaseColor.rgb;
                glow += col * half3(1.0, 0.36, 0.09) * _Heat * saturate(0.55 - 0.45 * N.y);

                InputData d = (InputData)0;
                d.positionWS = i.w; d.positionCS = i.cs; d.normalWS = N; d.viewDirectionWS = view;
                d.shadowCoord = TransformWorldToShadowCoord(i.w);
                d.fogCoord = InitializeInputDataFog(float4(i.w, 1), i.fog);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs);
                d.shadowMask = half4(1, 1, 1, 1);
            #if !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
                float4 occ = 1;
                #ifdef USE_APV_PROBE_OCCLUSION
                occ = i.probeOcclusion;
                #endif
                d.bakedGI = SAMPLE_GI(i.vertexSH, GetAbsolutePositionWS(i.w), N, view, i.cs.xy, occ, d.shadowMask);
            #else
                d.bakedGI = SampleSHPixel(i.vertexSH, N);
            #endif
                SurfaceData s = (SurfaceData)0;
                s.albedo = saturate(col); s.metallic = 0; s.smoothness = smooth_; s.occlusion = occ_; s.alpha = 1; s.normalTS = half3(0, 0, 1); s.emission = glow;
                half4 r = UniversalFragmentPBR(d, s);
                r.rgb = MixFog(r.rgb, d.fogCoord);
                return half4(r.rgb, 1);
            }
            ENDHLSL
        }
        Pass
        {
            Name "ShadowCaster"
            Tags { "LightMode" = "ShadowCaster" }
            ZWrite On ZTest LEqual ColorMask 0
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float2 k : TEXCOORD1; };
            float4 vert(A i) : SV_POSITION { float3 w, n; Drape(i.pos.xyz, i.n, i.uv, i.k.x, w, n); return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(w, n, _LightDirection))); }
            half4 frag() : SV_Target { return 0; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthOnly"
            Tags { "LightMode" = "DepthOnly" }
            ZWrite On ColorMask R
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float2 k : TEXCOORD1; };
            float4 vert(A i) : SV_POSITION { float3 w, n; Drape(i.pos.xyz, i.n, i.uv, i.k.x, w, n); return TransformWorldToHClip(w); }
            half frag(float4 cs : SV_POSITION) : SV_Target { return cs.z; }
            ENDHLSL
        }
        Pass
        {
            Name "DepthNormals"
            Tags { "LightMode" = "DepthNormals" }
            ZWrite On
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; float2 k : TEXCOORD1; };
            struct V { float4 cs : SV_POSITION; float3 n : TEXCOORD0; };
            V vert(A i) { V o; float3 w; Drape(i.pos.xyz, i.n, i.uv, i.k.x, w, o.n); o.cs = TransformWorldToHClip(w); return o; }
            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float3 n = normalize(i.n);
            #if defined(_GBUFFER_NORMALS_OCT)
                return half4(PackFloat2To888(saturate(PackNormalOctQuadEncode(n) * 0.5 + 0.5)), 0);
            #else
                return half4(n, 0);
            #endif
            }
            ENDHLSL
        }
    }
    FallBack Off
}
