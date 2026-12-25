// Лак кузова (25.12.2026): под прозрачным слоем лежит краска с мелким перламутром, сам слой зеркалит небо и дома по Френелю
// (под острым углом сильнее) и даёт отдельный острый блик солнца и фонарей; лёгкая «шагрень» не даёт отражению быть стеклянным.
// Низ кузова припылён, за колёсами гуще; зимой пыль — серая соль. Высота считается от начала координат машины (оно на земле).
Shader "Posht/CarPaint"
{
    Properties
    {
        [MainColor] _BaseColor("Краска", Color) = (1,1,1,1)
        [HideInInspector][MainTexture] _BaseMap("", 2D) = "white" {}
        _Smoothness("Гладкость краски под лаком", Range(0,1)) = 0.5
        _BumpScale("Сила лака", Range(0,1)) = 1
        _Parallax("Пыль", Range(0,1)) = 0.6
        [HideInInspector] _Metallic("", Range(0,1)) = 0
        [HideInInspector] _Cutoff("", Range(0,1)) = 0.5
        [HideInInspector] _SmoothnessTextureChannel("", Float) = 0
        [HideInInspector] _Surface("", Float) = 0
        [HideInInspector] _Cull("", Float) = 2
        [HideInInspector] _AlphaClip("", Float) = 0
        [HideInInspector] _OcclusionStrength("", Float) = 1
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
            #pragma vertex LitPassVertex
            #pragma fragment PaintFrag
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
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"
            #include "PoshtSeason.hlsl"

            half CoatSpec(half3 N, half3 V, half3 L)      // GGX с шероховатостью 0.07
            {
                half3 h = SafeNormalize(L + V);
                float nh = saturate(dot(N, h)), lh = saturate(dot(L, h));
                float a2 = 0.0049 * 0.0049 * 8;
                float t = nh * nh * (a2 - 1.0) + 1.00001;
                return (half)min(a2 / (t * t * max(0.1, lh * lh) * 4.0), 60.0);
            }

            void PaintFrag(Varyings input, out half4 outColor : SV_Target0)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif
                float3 po = TransformWorldToObject(input.positionWS);
                half3 nWS = normalize(input.normalWS);
                half3 view = GetWorldSpaceNormalizeViewDir(input.positionWS);
                half nv = saturate(dot(nWS, view));

                // пыль: плотная у порогов, язычками вверх; на горизонтальном — тонкий налёт
                float n1 = SeasonNoise3(po * 5.0), n2 = SeasonNoise3(po * 23.0);
                half low = saturate(1.0 - (po.y - 0.30) / (0.16 + 0.34 * n1));
                half dust = saturate(low * low * (0.55 + 0.6 * n2) + saturate(nWS.y) * 0.10 * n1) * _Parallax;
                half3 dustCol = lerp(half3(0.42h, 0.36h, 0.28h), half3(0.55h, 0.56h, 0.58h), _PoshtSeason.w);

                half3 paint = _BaseColor.rgb;
                paint *= lerp(half3(0.93h, 0.96h, 1.0h), half3(1.0h, 0.995h, 0.98h), nv);        // перламутр: по краю холоднее

                SurfaceData s = (SurfaceData)0;
                s.albedo = lerp(paint, dustCol, dust * 0.8h);
                s.alpha = 1;
                s.smoothness = lerp(_Smoothness, 0.1h, dust);
                s.normalTS = half3(0, 0, 1);
                s.occlusion = 1;

                InputData d;
                InitializeInputData(input, s.normalTS, d);
                InitializeBakedGIData(input, d);
                // пробы запечены над тёплой плиткой: белый кузов в тени желтеет, а настоящий ловит цвет неба
                half gi = dot(d.bakedGI, half3(0.2126h, 0.7152h, 0.0722h));
                d.bakedGI = lerp(d.bakedGI, gi * half3(0.98h, 1.0h, 1.05h), 0.65h);
                half4 color = UniversalFragmentPBR(d, s);

                // лак: шагрень чуть качает нормаль, отражение и блики считаем отдельно и кладём сверху
                float3 pp = po * 90.0;
                half3 peel = half3(SeasonNoise3(pp), SeasonNoise3(pp + 17.3), SeasonNoise3(pp + 41.7)) - 0.5h;
                half3 N = normalize(nWS + peel * 0.012h);
                half coat = _BumpScale * (1.0h - 0.85h * dust);
                half fr = 0.07h + 0.93h * Pow4(1.0h - nv) * (1.0h - nv);
                half3 env = GlossyEnvironmentReflection(reflect(-view, N), input.positionWS, 0.09h, 1.0h, d.normalizedScreenSpaceUV);
                half ao = 1.0h;
            #if defined(_SCREEN_SPACE_OCCLUSION)
                ao = SampleAmbientOcclusion(d.normalizedScreenSpaceUV);
            #endif
                color.rgb = color.rgb * (1.0h - fr * coat) + env * (fr * coat * ao * saturate(0.35h + 0.65h * saturate(N.y + 0.6h)));
                Light sun = GetMainLight(d.shadowCoord, d.positionWS, half4(1, 1, 1, 1));
                color.rgb += sun.color * (sun.distanceAttenuation * sun.shadowAttenuation * saturate(dot(N, sun.direction)) * CoatSpec(N, view, sun.direction) * 0.045h * coat);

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
