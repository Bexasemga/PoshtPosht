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
        [NoScaleOffset] _BareMap("Голые ветки (та же раскладка)", 2D) = "black" {}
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
        #include "PoshtSeason.hlsl"
        TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);
        TEXTURE2D(_BareMap);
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
            float gust = (0.6 + 0.4 * sin(_Time.y * 0.41 + w.x * 0.045 + w.z * 0.03)) * WindGain();
            float sway = (sin(_Time.y * 0.9 + ph) * 0.65 + sin(_Time.y * 1.7 + ph * 2.3) * 0.35) * gust;
            float k = saturate(h / 9.0);
            sway += WindGust(root.xz) * 0.8;                                              // порыв клонит по ветру
            w.xz += float2(0.8, 0.45) * sway * k * k * 0.55 * _Wind;                      // крона целиком
            float f = _Time.y * 2.6 + dot(w, float3(1.7, 1.1, 1.9));
            float3 leaf = float3(sin(f), sin(f * 1.31 + 1.7) * 0.6, cos(f * 0.87));
            w += leaf * 0.018 * gust * saturate(h * 0.8) * _Wind;                         // дрожь листьев
            return w;
        }

        // --- время года: h — высота над корнем, tree — случайное число дерева
        float2 SeasonRoot(float3 w)
        {
            float3 root = float3(UNITY_MATRIX_M._m03, UNITY_MATRIX_M._m13, UNITY_MATRIX_M._m23);
            return float2(max(0, w.y - root.y), SeasonHash(floor(root.xz * 2) * 0.37 + 0.11));
        }
        float2 CellUv(float2 uv, float2 from, float cell)
        {
            float2 to = float2(fmod(cell, 4), cell < 4 ? 1 : 0);
            return uv + (to - from) * float2(0.25, 0.5);
        }
        struct Leafage { half4 tex; half3 tint; half bare; half snow; };

        // Рисунок и оттенок карточки по времени года. 0 broad, 1 chinar, 2 small, 3 blossom, 4 willow, 5 needle, 6 thuja, 7 grape
        Leafage SeasonLeaf(float2 uv, half3 tint, float3 w, float2 ht)
        {
            Leafage o; o.tint = tint; o.bare = 0; o.snow = 0;
            float2 c = float2(floor(saturate(uv.x) * 3.9999), uv.y >= 0.5 ? 1 : 0);
            float cell = c.x + (c.y > 0.5 ? 0 : 4);
            float h = ht.x, tree = ht.y;
            float2 dx = ddx(uv), dy = ddy(uv);
            bool tall = h > 1.6, needle = cell == 5 || cell == 6;
            half lum = dot(tint, half3(0.3, 0.59, 0.11));
            float2 u = uv;
            half4 s4 = _PoshtSeason;
            float n = SeasonNoise3(w * 1.15 + tree * 31.0), n2 = SeasonNoise3(w * 3.7 + tree * 11.0);
            half4 ph = _PoshtPhase; bool live = ph.w > 0.5;
            bool open = SeasonNoise3(w * 2.3 + tree * 23.0) < ph.x * 1.25;                               // бутоны раскрываются и осыпаются веткой за веткой
            if (live && open && tall && (cell == 0 || cell == 2) && tree < 0.3)
            {   // урюк и миндаль в цвету
                u = CellUv(uv, c, 3);
                o.tint = lerp(half3(1.0, 0.80, 0.84), half3(1.0, 0.95, 0.94), saturate(n * 0.7 + tree * 1.6)) * lerp(0.86, 1.06, n2);
            }
            else if (live && !open && tall && cell == 3)
            {   // отцвело — обычный лист
                u = CellUv(uv, c, 2);
                o.tint = half3(0.30, 0.46, 0.13) * lerp(0.8, 1.2, n2); cell = 2; lum = 0.36;
            }
            if (s4.y > 0.01 && !needle && cell != 3)
                o.tint = lerp(o.tint, half3(0.42, 0.44, 0.13) * (0.6 + lum), (0.22 + 0.25 * n) * s4.y);               // к июлю зелень суше и пыльнее
            float drop = 0; half snowOn = _PoshtCover.x;
            if (ph.y > 0.01 && s4.w < 0.999 && !needle && cell != 3)
            {
                half3 gold = half3(0.92, 0.60, 0.07), rust = half3(0.72, 0.26, 0.05), red = half3(0.68, 0.11, 0.06), lemon = half3(0.90, 0.78, 0.16), green = half3(0.38, 0.42, 0.10);
                half3 a = gold, b = rust;
                if (cell == 0) { a = tree < 0.25 ? red : tree < 0.7 ? gold : lemon; b = tree < 0.25 ? gold : rust; }
                else if (cell == 1) { a = half3(0.80, 0.42, 0.08); b = half3(0.52, 0.24, 0.07); }
                else if (cell == 2) { a = lemon; b = gold; }
                else if (cell == 4) { a = half3(0.80, 0.74, 0.18); b = green; }
                else if (cell == 7) { a = half3(0.62, 0.10, 0.10); b = gold; }
                half3 t = lerp(a, b, smoothstep(0.35, 0.75, n));
                t = lerp(t, green, smoothstep(0.55, 0.85, SeasonNoise3(w * 0.55 + 5.0)) * (tall ? 0.7 : 1.0));   // кое-где ещё зелено
                half turned = smoothstep(0.0, 0.22, ph.y * 1.25 - lerp(n2, tree, 0.5));                 // желтеют не разом: ветка за веткой, дерево за деревом
                o.tint = lerp(o.tint, t * lerp(0.75, 1.2, n2) * (0.72 + lum * 0.7), turned);
                drop = tall ? lerp(0.10, 0.62, tree) + saturate(h / 14.0) * 0.12 : 0.05;                    // макушки облетают первыми
            }
            if (live && !needle)
            {
                // листопад: 0 — вся крона, 0.5 — как в разгар осени, 1 — голые ветки; кусты держат бурый лист всю зиму
                float full = h > 1.1 ? 1.1 : (cell == 3 ? 0.5 : 0.45);
                drop = ph.z < 0.5 ? drop * ph.z * 2 : lerp(drop, full, ph.z * 2 - 1);
                half3 dry = cell == 3 ? half3(0.42, 0.30, 0.18) : half3(0.34, 0.24, 0.11) * lerp(0.7, 1.2, n2);
                if (!(open && u.x != uv.x)) o.tint = lerp(o.tint, dry, s4.w);
                o.snow = (cell == 3 ? 0.7 : 0.8) * snowOn;
            }
            else if (live) o.snow = 0.75 * snowOn;
            o.bare = n < drop ? 1 : 0;
            if (o.bare > 0.5)
            {
                o.tex = SAMPLE_TEXTURE2D_GRAD(_BareMap, sampler_BaseMap, uv, dx, dy);
                o.tint = half3(1, 1, 1);
                o.snow = 0.6 * snowOn;
            }
            else o.tex = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, u, dx, dy);
            if (_PoshtNoLeaves > 0.5) o.tex.a = -1;
            // снег лежит шапками: где на кадр выше по карточке уже пусто
            if (o.snow > 0) o.snow *= smoothstep(0.30, 0.62, n * 0.6 + n2 * 0.4 + (needle ? 0.08 : 0.0));
            return o;
        }
        float SeasonAlpha(float2 uv, float3 w, float2 ht) { return SeasonLeaf(uv, half3(1, 1, 1), w, ht).tex.a; }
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
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            struct FV
            {
                float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 w : TEXCOORD1; half3 n : TEXCOORD2; half4 col : TEXCOORD3;
                float3 fogRoot : TEXCOORD4;   // x — дымка, yz — высота над корнем и номер дерева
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
                o.fogRoot = float3(ComputeFogFactor(o.cs.z), SeasonRoot(o.w));
                OUTPUT_SH4(o.w, o.n.xyz, GetWorldSpaceNormalizeViewDir(o.w), o.vertexSH, o.probeOcclusion);
                return o;
            }

            half4 frag(FV i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);
            #endif
                Leafage lf = SeasonLeaf(i.uv, i.col.rgb, i.w, i.fogRoot.yz);
                half4 t = lf.tex;
                half a = saturate((t.a - _Cutoff) / max(fwidth(t.a), 0.0001) + 0.5);
                clip(a - 0.05);
                half open = i.col.a;

                SurfaceData s = (SurfaceData)0;
                s.albedo = t.rgb * lf.tint * _BaseColor.rgb * lerp(0.62h, 1.0h, open);
                half snowK = lf.snow * saturate(normalize(i.n).y * 0.9 + 0.35) * lerp(0.55h, 1.0h, open);
                s.albedo = lerp(s.albedo, half3(0.86, 0.90, 0.95), snowK);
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
                d.fogCoord = InitializeInputDataFog(float4(i.w, 1), i.fogRoot.x);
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
                c.rgb += leaf * sun.color * (wrap * 0.55h * sh + back * sun.shadowAttenuation) * _Translucency * open * (1 - lf.bare * 0.85h) * (1 - snowK * 0.7h);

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
            struct SV { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 w : TEXCOORD2; float2 ht : TEXCOORD3; };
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
                o.w = w; o.ht = SeasonRoot(w);
                o.uv = i.uv;
                return o;
            }
            half4 frag(SV i) : SV_Target
            {
                clip(SeasonAlpha(i.uv, i.w, i.ht) - _Cutoff);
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
            struct SV { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; float3 w : TEXCOORD2; float2 ht : TEXCOORD3; };
            SV vert(FA i)
            {
                SV o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.w = FoliageWind(TransformObjectToWorld(i.pos.xyz), i.uv);
                o.ht = SeasonRoot(o.w);
                o.cs = TransformWorldToHClip(o.w);
                o.uv = i.uv;
                return o;
            }
            half4 frag(SV i) : SV_Target
            {
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);
            #endif
                clip(SeasonAlpha(i.uv, i.w, i.ht) - _Cutoff);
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
            struct SV { float4 cs : SV_POSITION; float2 uv : TEXCOORD0; half3 n : TEXCOORD1; float3 w : TEXCOORD2; float2 ht : TEXCOORD3; };
            SV vert(FA i)
            {
                SV o;
                UNITY_SETUP_INSTANCE_ID(i);
                o.w = FoliageWind(TransformObjectToWorld(i.pos.xyz), i.uv);
                o.ht = SeasonRoot(o.w);
                o.cs = TransformWorldToHClip(o.w);
                o.uv = i.uv;
                o.n = TransformObjectToWorldNormal(i.n);
                return o;
            }
            half4 frag(SV i) : SV_Target
            {
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(i.cs);
            #endif
                clip(SeasonAlpha(i.uv, i.w, i.ht) - _Cutoff);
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
