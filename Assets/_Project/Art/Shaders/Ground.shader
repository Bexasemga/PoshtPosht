// Земля с глубиной (2026-12-17): плитка, асфальт, утоптанная земля и накладки (ямы, заплатки, трещины, мусор).
// Parallax Occlusion Mapping по карте высот _ParallaxMap (1 — верх поверхности, 0 — дно) + самозатенение от солнца:
// швы плитки, просевшие плиты, ямы и трещины уходят вглубь и смещаются при движении камеры, как настоящий рельеф.
// Геометрия плоская — физика, колёса и NavMesh не меняются.
// _Parallax — глубина рельефа в МЕТРАХ (масштаб UV берётся из производных: работает на любом тайлинге и размере накладки).
// _BumpScale — сила нормали из высоты. Шаги — глобальный _PoshtPomSteps (по профилю графики; 0 = простой сдвиг).
// Свойства — как у URP Lit (тот же CBUFFER: SRP Batcher; тень/глубина — UsePass Lit).
Shader "Posht/Ground"
{
    Properties
    {
        [MainTexture] _BaseMap("Цвет", 2D) = "white" {}
        [MainColor] _BaseColor("Оттенок", Color) = (1,1,1,1)
        _BumpMap("Нормаль (для SSAO)", 2D) = "bump" {}
        _BumpScale("Сила нормали из высоты", Float) = 1
        _ParallaxMap("Высота", 2D) = "white" {}
        _Parallax("Глубина, м", Range(0, 0.2)) = 0.02
        _DetailAlbedoMap("Крупные пятна (x2)", 2D) = "linearGrey" {}
        _DetailAlbedoMapScale("Сила пятен", Float) = 1
        _Smoothness("Smoothness", Range(0,1)) = 0.2
        _Metallic("Metallic", Range(0,1)) = 0
        _Cutoff("Cutoff", Range(0,1)) = 0.5
        [HideInInspector] _AlphaClip("", Float) = 0
        [HideInInspector] _Surface("", Float) = 0
        [HideInInspector] _Cull("", Float) = 2
        [HideInInspector] _SmoothnessTextureChannel("", Float) = 0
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
            #pragma target 3.0
            #pragma vertex LitPassVertex
            #pragma fragment GroundFrag
            #pragma shader_feature_local_fragment _ALPHATEST_ON
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile _ _ADDITIONAL_LIGHTS_VERTEX _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _ADDITIONAL_LIGHT_SHADOWS
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            // всегда: касательные + вид в касательном пространстве + крупные пятна
            #define _NORMALMAP 1
            #define _PARALLAXMAP 1
            #define _DETAIL_MULX2 1
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            float _PoshtPomSteps;

            float HeightAt(float2 uv, float2 dx, float2 dy)
            {
                return SAMPLE_TEXTURE2D_GRAD(_ParallaxMap, sampler_ParallaxMap, uv, dx, dy).r;
            }

            void GroundFrag(Varyings input, out half4 outColor : SV_Target0)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);

                float2 uv = input.uv;
                float2 dx = ddx(uv), dy = ddy(uv);
                float3 P = input.positionWS;
                // метров на единицу UV (по производным: тайлинг и размер накладки — любые)
                float mpu = 0.5 * (length(ddx(P)) / max(length(dx), 1e-7) + length(ddy(P)) / max(length(dy), 1e-7));
                float dist = distance(P, _WorldSpaceCameraPos);
                float fade = saturate(1.0 - (dist - 18.0) / 22.0);     // дальше 40 м — плоско
                float depthUv = _Parallax / max(mpu, 1e-4) * fade;      // глубина в единицах UV

                float3 v = normalize(input.viewDirTS);
                float2 dir = -v.xy / max(v.z, 0.25) * depthUv;          // сдвиг UV на всю глубину
                float hHit = 1;
                float steps = _PoshtPomSteps;
                if (fade > 0.001 && depthUv > 1e-6)
                {
                    if (steps < 1)
                    {
                        // Low: один шаг (как у Lit), чтобы хоть швы «сели»
                        float h = HeightAt(uv, dx, dy);
                        uv += dir * (1 - h) * 0.5;
                        hHit = h;
                    }
                    else
                    {
                        // больше шагов при скользящем взгляде
                        float n = lerp(steps, max(4, steps * 0.4), v.z);
                        float layer = 1.0 / n;
                        float rayH = 1, prevRay = 1;
                        float2 cur = uv, prevUv = uv;
                        float h = HeightAt(cur, dx, dy), prevH = h;
                        [loop] for (int i = 0; i < 32; i++)
                        {
                            if (i >= n || h >= rayH) break;
                            prevUv = cur; prevRay = rayH; prevH = h;
                            rayH -= layer;
                            cur += dir * layer;
                            h = HeightAt(cur, dx, dy);
                        }
                        // уточнение: пересечение отрезков луча и рельефа
                        float a = h - rayH, b = prevH - prevRay;
                        float t = saturate(a / max(a - b, 1e-5));
                        uv = lerp(cur, prevUv, t);
                        hHit = lerp(h, prevH, t);
                    }
                }

                SurfaceData s;
                InitializeStandardLitSurfaceData(uv, s);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif

                // нормаль из высоты в той же точке (метрическая: глубина в метрах / шаг в метрах)
                float2 ts = float2(1.0 / 1024.0, 1.0 / 1024.0); // шаг ~1 тексель (карты высот 512–1024); _TexelSize вне CBUFFER сломал бы SRP Batcher
                float hl = HeightAt(uv - float2(ts.x, 0), dx, dy), hr = HeightAt(uv + float2(ts.x, 0), dx, dy);
                float hd = HeightAt(uv - float2(0, ts.y), dx, dy), hu = HeightAt(uv + float2(0, ts.y), dx, dy);
                float k = _Parallax / max(mpu, 1e-4) * _BumpScale * lerp(0.35, 1.0, fade);
                float3 nTS = normalize(float3(-(hr - hl) / (2 * ts.x) * k, -(hu - hd) / (2 * ts.y) * k, 1));
                s.normalTS = nTS;
                // впадины темнее: пыль, влага, меньше неба
                s.occlusion = lerp(0.55, 1.0, saturate(hHit * 1.25));
                s.albedo *= lerp(0.8, 1.0, saturate(hHit * 1.6));

                InputData d;
                InitializeInputData(input, s.normalTS, d);
                InitializeBakedGIData(input, d);

                // самозатенение от солнца: луч из точки попадания к свету по карте высот
                if (steps >= 1 && fade > 0.001 && depthUv > 1e-6)
                {
                    Light L = GetMainLight();
                    float3 T = input.tangentWS.xyz;
                    float3 N0 = normalize(input.normalWS);
                    float3 B = input.tangentWS.w * cross(N0, T);
                    float3 l = float3(dot(L.direction, T), dot(L.direction, B), dot(L.direction, N0));
                    if (l.z > 0.05)
                    {
                        float2 ldir = l.xy / max(l.z, 0.2) * depthUv;
                        float sh = 0;
                        float lh = hHit;
                        [loop] for (int j = 1; j <= 8; j++)
                        {
                            float tj = j / 8.0 * (1 - hHit);
                            float hh = HeightAt(uv + ldir * tj, dx, dy);
                            sh = max(sh, (hh - (hHit + tj)) * 6.0);
                        }
                        // occlusion в URP гасит только рассеянный свет — тень от солнца кладём в цвет
                        s.albedo *= 1 - saturate(sh) * 0.6 * saturate(l.z * 4);
                    }
                }

                half4 color = UniversalFragmentPBR(d, s);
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
