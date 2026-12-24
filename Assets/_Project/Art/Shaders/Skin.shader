// Кожа и глаза людей (2026-12-25): свет заходит за границу тени красноватой каймой, уши и ноздри просвечивают против солнца,
// два блика (матовый и жирный), мягкий пушок по краю силуэта, поры и веснушки — шумом в осях позы покоя (UV2 нет, поэтому по нормали
// объекта). Цвет вершин кладёт posht_people.paint_skin: R — румянец, G — тень складок, B — щетина или ободок радужки; белый — «ничего»,
// поэтому у моделей без цвета вершин лицо ровное. _Wet > 0 — глаз: без подповерхностного света, с острым бликом роговицы.
// Люди целиком нарисованы атласом палитры (один материал на тело): ключ _PEOPLE_ATLAS берёт цвет, металл и глянец из атласа, а _SkinMask
// говорит, где кожа (R) и где глаз или губы (G); одежда и волосы в том же материале считаются обычным Lit.
Shader "Posht/Skin"
{
    Properties
    {
        [MainColor] _BaseColor("Цвет", Color) = (1,1,1,1)
        [HideInInspector][MainTexture] _BaseMap("", 2D) = "white" {}
        _Smoothness("Гладкость", Range(0,1)) = 0.36
        _Parallax("Влажность (глаз, губы)", Range(0,1)) = 0
        _BumpScale("Просвет тени", Float) = 1
        [NoScaleOffset] _SkinMask("Маска кожи (атлас): R кожа, G влажность", 2D) = "white" {}
        [NoScaleOffset] _MetallicGlossMap("Металл и глянец (атлас)", 2D) = "white" {}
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
            #pragma vertex SkinVert
            #pragma fragment SkinFrag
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
            #pragma shader_feature_local_fragment _PEOPLE_ATLAS
            #pragma multi_compile_instancing
            #define REQUIRES_WORLD_SPACE_POS_INTERPOLATOR
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            TEXTURE2D(_SkinMask);
            half4 _PoshtSeason;      // w — зима: на морозе щёки, нос и уши краснеют

            struct SkinA { Attributes a; half4 color : COLOR; };
            struct SkinV { Varyings v; half3 paint : COLOR0; };

            SkinV SkinVert(SkinA i)
            {
                SkinV o;
                o.v = LitPassVertex(i.a);
                o.paint = 1.0h - i.color.rgb;
                return o;
            }

            void SkinFrag(SkinV i, out half4 outColor : SV_Target0)
            {
                Varyings input = i.v;
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif
                half3 paint = saturate(i.paint);
                half wet = (half)_Parallax, isSkin = 1.0h, metal = 0, gloss = _Smoothness;
                half3 base = _BaseColor.rgb;
            #ifdef _PEOPLE_ATLAS
                half2 sm = SAMPLE_TEXTURE2D(_SkinMask, sampler_BaseMap, input.uv).rg;
                half4 mg = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_BaseMap, input.uv);
                base *= SAMPLE_TEXTURE2D(_BaseMap, sampler_BaseMap, input.uv).rgb;
                isSkin = sm.r; wet = sm.g; metal = mg.r; gloss = mg.a;
                paint *= isSkin;
            #endif
                half dry = (1.0h - wet) * isSkin; wet *= isSkin;
                paint.r = saturate(paint.r * (1.0h + 0.55h * _PoshtSeason.w * dry));
                half lum = dot(base, half3(0.3h, 0.59h, 0.11h));

                half3 col = base;
                col = lerp(col, col * half3(1.10h, 0.60h, 0.54h), paint.r * 0.75h);           // румянец
                col = lerp(col, lum * half3(0.40h, 0.41h, 0.44h), paint.b * lerp(0.42h, 0.72h, wet));   // щетина; у радужки — тёмный ободок
                col = lerp(col, col * half3(0.60h, 0.44h, 0.40h), paint.g * lerp(0.75h, 0.9h, wet));   // складки: тень тёплая, а не серая

                SurfaceData s = (SurfaceData)0;
                s.albedo = col;
                s.alpha = 1;
                s.metallic = metal;
                s.smoothness = saturate(gloss * (1.0h - 0.35h * paint.g * dry) + 0.10h * paint.r * dry);
                s.normalTS = half3(0, 0, 1);
                s.occlusion = 1.0h - 0.45h * paint.g;

                InputData d;
                InitializeInputData(input, s.normalTS, d);
                InitializeBakedGIData(input, d);
                // синее небо делает светлую кожу в тени пепельной; кожа сама подкрашивает рассеянный свет теплом — возвращаем его
                half gi = dot(d.bakedGI, half3(0.2126h, 0.7152h, 0.0722h));
                d.bakedGI = lerp(d.bakedGI, gi * half3(1.16h, 0.98h, 0.86h), 0.75h * dry);
                half4 color = UniversalFragmentPBR(d, s);

                half3 N = d.normalWS, Vd = d.viewDirectionWS;
                half nv = saturate(dot(N, Vd));
                Light sun = GetMainLight(d.shadowCoord, d.positionWS, half4(1, 1, 1, 1));
                half nl = dot(N, sun.direction);
                half3 light = sun.color * sun.distanceAttenuation;
                // свет заворачивает за терминатор и краснеет: только прибавка к тому, что уже посчитал PBR
                half wrap = saturate((nl + 0.42h) / 1.42h);
                half band = saturate(wrap * wrap - saturate(nl)) ;
                half sh = lerp(sun.shadowAttenuation, 1.0h, 0.25h);
                color.rgb += col * light * half3(0.95h, 0.34h, 0.20h) * (band * sh * dry * (half)_BumpScale);
                // тонкие места на просвет: уши, ноздри, пальцы
                half thin = saturate(paint.r * 1.2h);
                half back = pow(saturate(dot(Vd, -normalize(sun.direction + N * 0.35h))), 4.0h);
                color.rgb += base * light * half3(1.0h, 0.22h, 0.10h) * (back * thin * 0.55h * sun.shadowAttenuation * dry);
                // пушок по краю: рассеянный свет неба и солнца
                half fuzz = pow(1.0h - nv, 4.0h);
                color.rgb += (d.bakedGI * 0.35h + light * saturate(nl + 0.3h) * sun.shadowAttenuation * 0.16h) * lerp(base, 1.0h, 0.35h) * (fuzz * dry);
                // роговица: острый блик и отражение неба по краю
                half3 h = normalize(sun.direction + Vd);
                half cornea = pow(saturate(dot(N, h)), 420.0h) * 5.0h;
                color.rgb += light * (cornea * sun.shadowAttenuation * wet) + d.bakedGI * (0.12h * wet * (0.25h + fuzz));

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
