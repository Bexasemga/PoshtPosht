// Земля квартала по плану (2026-12-22): одна карта слоёв на все 320×320 м вместо сплошной глины.
// _Plan (мир XZ → UV): R — мощение, G — орнамент «звезда и крест», B — газон, A — натоптанность и солома.
// R/G/B — поля расстояний: 0.5 = граница, ±0.6 м на весь размах. Поэтому край мощения ровный (с бордюрным рядом), хотя карта ~16 см/px,
// а край газона рвётся шумом и высотой грунта — переход мягкий.
// UV — мировые: материал годится любой горизонтальной поверхности (площадь, площадки рядов, улица). Рельеф — POM у главного слоя.
Shader "Posht/GroundPlan"
{
    Properties
    {
        _Plan("План слоёв", 2D) = "black" {}
        _PlanSize("Размер плана, м", Float) = 320
        [MainTexture] _BaseMap("Грунт", 2D) = "white" {}
        _EarthH("Грунт: высота", 2D) = "white" {}
        _PaveMap("Плиты", 2D) = "white" {}
        _PaveH("Плиты: высота", 2D) = "white" {}
        _GirihMap("Орнамент (A — глазурь)", 2D) = "white" {}
        _GirihH("Орнамент: высота", 2D) = "white" {}
        _LawnMap("Почва газона", 2D) = "white" {}
        _LitterMap("Солома и шелуха (A)", 2D) = "black" {}
        _Macro("Крупные пятна (x2)", 2D) = "linearGrey" {}
        [MainColor] _BaseColor("Оттенок", Color) = (1,1,1,1)
        _Smoothness("Гладкость", Range(0,1)) = 0.18
        _Metallic("Metallic", Range(0,1)) = 0
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "UniversalMaterialType" = "Lit" "Queue" = "Geometry" }
        LOD 300
        HLSLINCLUDE
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        CBUFFER_START(UnityPerMaterial)
            float4 _BaseMap_ST;
            half4 _BaseColor;
            float _PlanSize;
            half _Smoothness, _Metallic;
        CBUFFER_END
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
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"

            TEXTURE2D(_Plan); SAMPLER(sampler_Plan);
            TEXTURE2D(_BaseMap); SAMPLER(sampler_BaseMap);          // повтор + анизотропия — на все цветовые слои
            TEXTURE2D(_PaveMap); TEXTURE2D(_GirihMap); TEXTURE2D(_LawnMap); TEXTURE2D(_LitterMap); TEXTURE2D(_Macro);
            TEXTURE2D(_EarthH); SAMPLER(sampler_EarthH);
            TEXTURE2D(_PaveH); TEXTURE2D(_GirihH);
            float _PoshtPomSteps;

            #define TILE_EARTH 6.0
            #define TILE_PAVE 6.0
            #define TILE_GIRIH 4.8
            #define TILE_LAWN 4.0
            #define TILE_LITTER 3.0

            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V
            {
                float4 cs : SV_POSITION; float3 w : TEXCOORD0; half3 n : TEXCOORD1; half fog : TEXCOORD2;
                DECLARE_LIGHTMAP_OR_SH(staticLightmapUV, vertexSH, 3);
            #ifdef USE_APV_PROBE_OCCLUSION
                float4 probeOcclusion : TEXCOORD4;
            #endif
                UNITY_VERTEX_INPUT_INSTANCE_ID
            };

            V vert(A i)
            {
                V o = (V)0;
                UNITY_SETUP_INSTANCE_ID(i);
                UNITY_TRANSFER_INSTANCE_ID(i, o);
                o.w = TransformObjectToWorld(i.pos.xyz);
                o.cs = TransformWorldToHClip(o.w);
                o.n = TransformObjectToWorldNormal(i.n);
                o.fog = ComputeFogFactor(o.cs.z);
                OUTPUT_SH4(o.w, o.n.xyz, GetWorldSpaceNormalizeViewDir(o.w), o.vertexSH, o.probeOcclusion);
                return o;
            }

            float H21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(H21(i), H21(i + float2(1, 0)), f.x), lerp(H21(i + float2(0, 1)), H21(i + 1), f.x), f.y);
            }

            // layer: 0 грунт, 1 плиты, 2 орнамент
            float HeightL(int layer, float2 p, float2 dx, float2 dy)
            {
                if (layer == 1) return SAMPLE_TEXTURE2D_GRAD(_PaveH, sampler_EarthH, p / TILE_PAVE, dx / TILE_PAVE, dy / TILE_PAVE).r;
                if (layer == 2) return SAMPLE_TEXTURE2D_GRAD(_GirihH, sampler_EarthH, p / TILE_GIRIH, dx / TILE_GIRIH, dy / TILE_GIRIH).r;
                return SAMPLE_TEXTURE2D_GRAD(_EarthH, sampler_EarthH, p / TILE_EARTH, dx / TILE_EARTH, dy / TILE_EARTH).r;
            }

            half4 frag(V i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                float3 P = i.w;
                float2 p = P.xz, dx = ddx(p), dy = ddy(p);
                float dist = distance(P, _WorldSpaceCameraPos);
                float3 view = GetWorldSpaceNormalizeViewDir(P);

                float4 plan = SAMPLE_TEXTURE2D(_Plan, sampler_Plan, p / _PlanSize + 0.5);
                float px = max(length(dx), length(dy));                         // метров на пиксель
                float aa = clamp(px / 1.2, 0.004, 0.25);
                float rag = VN(p * 1.7) * 0.6 + VN(p * 6.1) * 0.4 - 0.5;        // рваный край газона и грунта
                float wPave = smoothstep(0.5 - aa, 0.5 + aa, plan.r);
                float wGir = smoothstep(0.5 - aa, 0.5 + aa, plan.g);
                float wLawn = smoothstep(0.38, 0.62, plan.b + rag * 0.5) * (1 - wPave) * (1 - wGir);
                wPave *= 1 - wGir;
                int layer = wGir > 0.5 ? 2 : wPave > 0.5 ? 1 : 0;

                // --- рельеф: параллакс только у главного слоя
                float depth = layer == 1 ? 0.03 : layer == 2 ? 0.014 : 0.025;
                float fade = saturate(1.0 - (dist - 18.0) / 22.0);
                float2 q = p;
                float h = HeightL(layer, q, dx, dy);
                if (fade > 0.001)
                {
                    float2 dir = -view.xz / max(view.y, 0.25) * depth * fade;
                    float steps = _PoshtPomSteps;
                    if (steps < 1) q += dir * (1 - h) * 0.5;
                    else
                    {
                        float n = lerp(steps, max(4, steps * 0.4), view.y), stepH = 1.0 / n;
                        float ray = 1, prevRay = 1, prevH = h; float2 prev = q;
                        [loop] for (int k = 0; k < 32; k++)
                        {
                            if (k >= n || h >= ray) break;
                            prev = q; prevRay = ray; prevH = h;
                            ray -= stepH; q += dir * stepH;
                            h = HeightL(layer, q, dx, dy);
                        }
                        float a0 = h - ray, b0 = prevH - prevRay, t = saturate(a0 / max(a0 - b0, 1e-5));
                        q = lerp(q, prev, t); h = lerp(h, prevH, t);
                    }
                }

                // --- цвет слоёв
                #define TEX(t, tile) SAMPLE_TEXTURE2D_GRAD(t, sampler_BaseMap, q / tile, dx / tile, dy / tile)
                // грунт дважды: второй раз повёрнут и крупнее; доля — крупным шумом. Повтор рисунка не виден
                float2 q2 = float2(q.x * 0.797 - q.y * 0.604, q.x * 0.604 + q.y * 0.797);
                float mixE = smoothstep(0.35, 0.65, VN(p * 0.21));
                half3 earth = TEX(_BaseMap, TILE_EARTH).rgb;
                half3 earth2 = SAMPLE_TEXTURE2D_GRAD(_BaseMap, sampler_BaseMap, q2 / 8.7, dx / 8.7, dy / 8.7).rgb;
                earth = lerp(earth, earth2, mixE);
                half3 lawn = TEX(_LawnMap, TILE_LAWN).rgb;
                half3 pave = TEX(_PaveMap, TILE_PAVE).rgb;
                half4 gir = TEX(_GirihMap, TILE_GIRIH);
                // бордюрный ряд по краю мощения: светлые камни 25 см
                float edge = (plan.r - 0.5) * 1.2;
                float curb = step(0, edge) * (1 - smoothstep(0.24 - px, 0.24 + px, edge)) * (1 - wGir);
                float2 cs2 = abs(frac(p / 0.5) - 0.5);
                float seam = smoothstep(0.47, 0.49, max(cs2.x, cs2.y)) * saturate(1 - px * 25);
                pave = lerp(pave, half3(0.62, 0.55, 0.45) * lerp(0.9, 1.08, H21(floor(p / 0.5))) * (1 - seam * 0.35), curb);

                half3 col = earth * (1 - wPave - wGir) + pave * wPave + gir.rgb * wGir;
                col = lerp(col, lawn, wLawn);
                // пыль по краям мощения и натоптанные дорожки
                float dust = saturate(1 - abs(edge) * 1.7) * wPave * (0.35 + rag);
                col = lerp(col, earth * 1.05, saturate(dust) * 0.45);
                float wear = plan.a;
                col *= lerp(1, 0.8 + 0.12 * VN(p * 3.1), wear);
                half4 lit = SAMPLE_TEXTURE2D(_LitterMap, sampler_BaseMap, p / TILE_LITTER);
                float litK = lit.a * smoothstep(0.25, 0.75, wear + VN(p * 0.9) * 0.5 - 0.3);
                col = lerp(col, lit.rgb, litK);
                // крупные пятна тона
                half macro = SAMPLE_TEXTURE2D(_Macro, sampler_BaseMap, p / 57.0).r * 2;
                col *= lerp(1, macro, 0.65);
                col *= lerp(0.8, 1.0, saturate(h * 1.6)) * _BaseColor.rgb;

                // вертикальные грани площадок рядов — тёсаный бордюр (план на них растянулся бы полосами)
                float wall = 1 - smoothstep(0.35, 0.6, abs(normalize(i.n).y));
                col = lerp(col, half3(0.58, 0.52, 0.44) * lerp(0.8, 1.05, VN(float2(p.x + p.y, P.y * 4) * 3)), wall);

                // --- нормаль из высоты
                const float e = 0.008;
                float hx = HeightL(layer, q + float2(e, 0), dx, dy) - HeightL(layer, q - float2(e, 0), dx, dy);
                float hz = HeightL(layer, q + float2(0, e), dx, dy) - HeightL(layer, q - float2(0, e), dx, dy);
                float k2 = depth / (2 * e) * lerp(0.35, 1.0, fade) * (1 - wLawn * 0.6);
                half3 N = normalize(i.n);
                float up = saturate(N.y * 4 - 3);                              // только горизонтальные поверхности
                N = normalize(N + float3(-hx * k2, 0, -hz * k2) * up);

                SurfaceData s = (SurfaceData)0;
                s.albedo = col;
                s.alpha = 1;
                s.metallic = _Metallic;
                s.smoothness = saturate(_Smoothness + wPave * 0.06 + wGir * (0.12 + gir.a * 0.35) - wLawn * 0.1 - wear * 0.05);
                s.occlusion = lerp(0.55, 1.0, saturate(h * 1.25));
                s.normalTS = half3(0, 0, 1);

                InputData d = (InputData)0;
                d.positionWS = P;
                d.normalWS = N;
                d.viewDirectionWS = view;
                d.shadowCoord = TransformWorldToShadowCoord(P);
                d.normalizedScreenSpaceUV = GetNormalizedScreenSpaceUV(i.cs);
                d.fogCoord = InitializeInputDataFog(float4(P, 1), i.fog);
                d.shadowMask = half4(1, 1, 1, 1);
            #if !defined(LIGHTMAP_ON) && (defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2))
                d.bakedGI = SAMPLE_GI(i.vertexSH, GetAbsolutePositionWS(P), N, view, i.cs.xy, i.probeOcclusion, d.shadowMask);
            #else
                d.bakedGI = SampleSHPixel(i.vertexSH, N);
            #endif
                half4 c = UniversalFragmentPBR(d, s);
                c.rgb = MixFog(c.rgb, d.fogCoord);
                return half4(c.rgb, 1);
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
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Shadows.hlsl"
            float3 _LightDirection;
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A i) : SV_POSITION
            {
                UNITY_SETUP_INSTANCE_ID(i);
                return ApplyShadowClamping(TransformWorldToHClip(ApplyShadowBias(TransformObjectToWorld(i.pos.xyz), TransformObjectToWorldNormal(i.n), _LightDirection)));
            }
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
            #pragma multi_compile_instancing
            struct A { float4 pos : POSITION; UNITY_VERTEX_INPUT_INSTANCE_ID };
            float4 vert(A i) : SV_POSITION { UNITY_SETUP_INSTANCE_ID(i); return TransformObjectToHClip(i.pos.xyz); }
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
            #pragma multi_compile_instancing
            #pragma multi_compile_fragment _ _GBUFFER_NORMALS_OCT
            struct A { float4 pos : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 cs : SV_POSITION; half3 n : TEXCOORD0; };
            V vert(A i) { V o; UNITY_SETUP_INSTANCE_ID(i); o.cs = TransformObjectToHClip(i.pos.xyz); o.n = TransformObjectToWorldNormal(i.n); return o; }
            half4 frag(V i) : SV_Target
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
