// Угли (2026-12-24): в трещинах живой жар, сверху седой пепел. Жар дышит, а от веера (_Fan) разгорается и пепел сдувает.
Shader "Posht/Coals"
{
    Properties
    {
        [MainColor] _BaseColor ("Уголь", Color) = (0.05, 0.045, 0.04, 1)
        _Hot ("Жар", Float) = 1.7
        _Fan ("Раздули", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Back
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor;
            float _Hot, _Fan;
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
                float3 view = GetWorldSpaceNormalizeViewDir(i.w), N = normalize(i.n), P = i.w;
                float t = _Time.y, a = Noise3(P * 46), b = Noise3(P * 150 + 7), slow = Noise(P.xz * 5 + float2(t * 0.35, -t * 0.27)), quick = Noise(P.xz * 11 + t * 1.7);
                float hot = saturate(0.30 + 0.75 * slow + 0.25 * quick + 0.25 * _Fan - 0.25);
                float crack = smoothstep(0.17, 0.02, abs(a - 0.5) - 0.05 * hot), deep = saturate(0.75 - N.y * 0.75);
                float fire = saturate(crack * 0.9 + deep * 0.85 + (b - 0.5) * 0.5) * hot;
                float ash = saturate(N.y * 1.3 - 0.25 + (b - 0.5)) * (1 - 0.8 * _Fan) * (1 - 0.6 * fire);
                half3 col = lerp(_BaseColor.rgb * (0.6 + 0.9 * b), half3(0.46, 0.43, 0.40), ash * 0.85), glow = 0;
                half3 heat = lerp(half3(0.9, 0.07, 0.01), half3(1.0, 0.52, 0.12), smoothstep(0.35, 0.95, fire));
                glow = heat * pow(fire, 1.6) * _Hot * (1 + 0.45 * _Fan);
                half smooth_ = 0.12, occ_ = 0.75;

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
