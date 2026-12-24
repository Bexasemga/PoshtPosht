// Брезент на прилавке (2026-12-24): плотное полотно с переплетением, швами, люверсами и верёвкой. Накрывают и снимают его как в жизни —
// полотно раскатывается рулоном от продавца к покупателю (_Roll 0…1 — где сейчас край рулона). В дождь темнеет и блестит, на ветру подол шевелится.
// uv0: x — поперёк полотна, м; y — вдоль, 0 (задний подол) … 1 (передний). uv1.x — 1 у верёвки.
Shader "Posht/Tarp"
{
    Properties
    {
        [MainColor] _BaseColor ("Цвет", Color) = (0.4, 0.4, 0.3, 1)
        _Stripe ("Полосы", Color) = (0.4, 0.4, 0.3, 0)
        _Roll ("Раскатано", Range(0, 1)) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Cull Off
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            half4 _BaseColor, _Stripe;
            float _Roll;
        CBUFFER_END
        float4 _PoshtWind; float _PoshtWet, _PoshtRain;

        // то же полотно, что рисует генератор: подол сзади, верх, подол спереди
        #define HEM 0.10
        #define V0 0.29
        #define V1 0.71
        float2 Profile(float v)                                               // z, y в долях прилавка
        {
            if (v < V0) return float2(-0.5, lerp(HEM, 1.0, v / V0));
            if (v < V1) return float2(lerp(-0.5, 0.5, (v - V0) / (V1 - V0)), 1.0);
            return float2(0.5, lerp(1.0, HEM, (v - V1) / (1 - V1)));
        }

        void Drape(inout float3 p, inout float3 n, float2 uv, float rope, out float3 w, out float3 wn)
        {
            float3 sc = float3(length(unity_ObjectToWorld._m00_m10_m20), length(unity_ObjectToWorld._m01_m11_m21), length(unity_ObjectToWorld._m02_m12_m22));
            float3 q = p * sc, m = normalize(n / sc);
            float full = step(0.999, _Roll);
            if (rope > 0.5) { q *= full; }
            else if (full < 0.5 && uv.y > _Roll)
            {
                float2 at = Profile(_Roll), nx = Profile(min(_Roll + 0.02, 1)), dir = normalize((nx - at) * sc.zy + 1e-5);
                float2 up = float2(-dir.y, dir.x);                               // наружу от полотна
                float left = 1 - _Roll, R = 0.035 + 0.11 * sqrt(left), len = (uv.y - _Roll) * 3.4;
                float th = len / R, r = R * (1 - 0.55 * saturate(len / 3.4));       // рулон: внутренние витки туже
                float2 c = at * sc.zy + up * R;
                float2 o = dir * sin(th) - up * cos(th);
                q = float3(clamp(p.x * sc.x, -0.5 * sc.x, 0.5 * sc.x) * (1.03 + 0.02 * sin(th * 3)), c.y + o.y * r, c.x + o.x * r);
                m = float3(0, o.y, o.x);
            }
            float3x3 o2w = (float3x3)unity_ObjectToWorld;
            float3 ax = o2w._m00_m10_m20 / sc.x, ay = o2w._m01_m11_m21 / sc.y, az = o2w._m02_m12_m22 / sc.z;
            w = float3(unity_ObjectToWorld._m03, unity_ObjectToWorld._m13, unity_ObjectToWorld._m23) + ax * q.x + ay * q.y + az * q.z;
            wn = normalize(ax * m.x + ay * m.y + az * m.z);
            // подол на ветру: снизу сильнее
            float low = saturate(1 - q.y / 0.8) * full * (1 - rope), t = _Time.y;
            float gust = (0.25 + 0.75 * _PoshtWind.y) * max(0, 1 + _PoshtWind.x);
            w += wn * (sin(t * 2.6 + dot(w.xz, float2(2.1, 1.7))) + 0.5 * sin(t * 5.3 + w.x * 4)) * 0.022 * low * gust;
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
                float4 cs : SV_POSITION; float3 w : TEXCOORD0; float3 n : TEXCOORD1; float4 uv : TEXCOORD2; half fog : TEXCOORD5;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 3);
            #ifdef USE_APV_PROBE_OCCLUSION
                float4 probeOcclusion : TEXCOORD4;
            #endif
            };

            V vert(A i)
            {
                V o = (V)0;
                Drape(i.pos.xyz, i.n, i.uv, i.k.x, o.w, o.n);
                o.cs = TransformWorldToHClip(o.w);
                o.uv = float4(i.uv.x, i.uv.y * 3.4, i.k.x, i.uv.y);
                o.fog = ComputeFogFactor(o.cs.z);
                OUTPUT_SH4(o.w, o.n.xyz, GetWorldSpaceNormalizeViewDir(o.w), o.vertexSH, o.probeOcclusion);
                return o;
            }

            float Hash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float Noise(float2 p) { float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f); return lerp(lerp(Hash(i), Hash(i + float2(1, 0)), f.x), lerp(Hash(i + float2(0, 1)), Hash(i + 1), f.x), f.y); }

            half4 frag(V i, bool front : SV_IsFrontFace) : SV_Target
            {
                float2 c = i.uv.xy;
                float3 view = GetWorldSpaceNormalizeViewDir(i.w), N = normalize(i.n);
                if (dot(N, view) < 0) N = -N;
                float dist = distance(i.w, _WorldSpaceCameraPos), near = saturate(1 - dist / 14);
                float seed = Hash(floor(unity_ObjectToWorld._m03_m23 * 3.7));
                // --- цвет: полосы, выгорело сверху, грязный подол, заплатка
                half3 col = _BaseColor.rgb;
                col = lerp(col, _Stripe.rgb, _Stripe.a * smoothstep(0.46, 0.5, abs(frac(c.x * 1.6 + 0.25) - 0.5) * 2));
                float big = Noise(c * 1.7 + seed * 40) * 0.6 + Noise(c * 5.1 + seed * 17) * 0.4;
                col *= 0.74 + 0.46 * big;
                col = lerp(col, dot(col, 0.33) * half3(1.18, 1.10, 0.96) + 0.03, 0.22 * saturate(N.y));
                float hem = min(c.y, 3.4 - c.y);
                col = lerp(col, half3(0.16, 0.13, 0.10), 0.55 * smoothstep(0.55, 0.0, hem + 0.25 * big));
                float2 pa = abs(c - float2(0.35 * (seed - 0.5) * 3, 1.2 + seed)) - float2(0.11, 0.14);
                float patch_ = max(pa.x, pa.y), sew = step(abs(patch_ + 0.012), 0.004) * step(0.5, frac((c.x + c.y) * 34));
                col = patch_ < 0 ? lerp(col.bgr, col, 0.45) * 1.08 : col; col = lerp(col, half3(0.8, 0.74, 0.6), sew * near);
                // --- швы полотнищ и подрубленный край: рельеф и строчка
                float sx = abs(frac(c.x / 0.72 + 0.5) - 0.5) * 0.72, seam = smoothstep(0.022, 0.012, sx), edge = smoothstep(0.075, 0.068, hem);
                float stitch = max(step(abs(sx - 0.010), 0.0022) * step(0.42, frac(c.y * 62)), step(abs(hem - 0.062), 0.0022) * step(0.42, frac(c.x * 62)));
                col = lerp(col * (1 - 0.14 * max(seam, edge)), half3(0.72, 0.66, 0.52), stitch * near);
                // --- нормаль: нитки, мелкие заломы
                float3 T = normalize(cross(N, float3(0.13, 0.31, 0.94))), B = cross(N, T);
                float2 g = 0;
                g += (float2(Noise(c * 9 + 0.15), Noise(c * 9 + 7.3)) - 0.5) * 0.34;
                g += (float2(Noise(c * 23), Noise(c * 23 + 3.1)) - 0.5) * 0.16;
                float2 th = c * 640; float over = step(0.5, frac((floor(th.x / 6.283) + floor(th.y / 6.283)) * 0.5));
                g += (over > 0.5 ? float2(sin(th.x), 0) : float2(0, sin(th.y))) * 0.30 * saturate(1 - dist / 4.5);
                g += float2(sign(frac(c.x / 0.72 + 0.5) - 0.5) * smoothstep(0.024, 0.018, sx) * smoothstep(0.010, 0.018, sx), 0) * 0.7;
                N = normalize(N + T * g.x + B * g.y);
                half metal = 0, smooth_ = 0.16;
                // --- люверсы по подолу
                float2 e = float2((frac(c.x / 0.36) - 0.5) * 0.36, hem - 0.036); float er = length(e);
                float ring = step(er, 0.017) * step(0.008, er);
                if (er < 0.008) col *= 0.12;
                col = lerp(col, half3(0.62, 0.56, 0.42), ring); metal = ring * 0.9; smooth_ = lerp(smooth_, 0.55, ring);
                // --- верёвка
                if (i.uv.z > 0.5) { float tw = sin(c.x * 190 + c.y * 60); col = half3(0.56, 0.44, 0.27) * (0.75 + 0.3 * tw); metal = 0; smooth_ = 0.1; N = normalize(N + T * tw * 0.35); }
                // --- дождь
                float wet = saturate(max(_PoshtWet, _PoshtRain)) * saturate(0.35 + N.y);
                if (length(i.w.xz) < 36) wet = 0;                                 // под куполом сухо
                col *= 1 - 0.42 * wet; smooth_ = lerp(smooth_, 0.62 + 0.2 * big, wet);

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
                s.albedo = saturate(col); s.metallic = metal; s.smoothness = smooth_; s.occlusion = 1 - 0.35 * smoothstep(0.5, 0, hem) * (1 - i.uv.z); s.alpha = 1; s.normalTS = half3(0, 0, 1);
                half4 r = UniversalFragmentPBR(d, s);
                Light sun = GetMainLight(d.shadowCoord);                          // тонкое полотно чуть просвечивает против солнца
                r.rgb += col * sun.color * saturate(dot(-N, sun.direction)) * sun.shadowAttenuation * 0.10;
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
