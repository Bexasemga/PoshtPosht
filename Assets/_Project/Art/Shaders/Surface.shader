// Архитектура с рельефом и узором поверх атласа палитры (купол, дома, ворота).
// Цвет и металл/гладкость — из того же атласа, что у M_PAL_Atlas; тип поверхности — канал G маски атласа
// (PaletteMaterials.SurfaceType: 1 штукатурка, 2 кирпич, 3 майолика, 4 глазурованная черепица, 5 бетонная панель).
// Узор и рельеф процедурные, в мировых метрах (трипланарно) — UV у моделей только «клетка цвета».
// Свойства — как у URP Lit (тот же CBUFFER: SRP Batcher и проходы тени/глубины берём у Lit через UsePass).
// Своё значение у двух полей: _BumpScale — сила рельефа, _Parallax — режим: 0 памятники, 1 дома (+афиши), 2 ряды (без узора).
// Ткань (канал B маски) колышется от ветра в любом режиме.
Shader "Posht/Surface"
{
    Properties
    {
        [MainTexture] _BaseMap("Атлас", 2D) = "white" {}
        [MainColor] _BaseColor("Цвет", Color) = (1,1,1,1)
        _MetallicGlossMap("Маска (R металл, G тип, A гладкость)", 2D) = "white" {}
        _Metallic("Metallic", Range(0,1)) = 1
        _Smoothness("Smoothness", Range(0,1)) = 1
        _BumpScale("Сила рельефа", Float) = 1
        _Parallax("Режим (0 памятник, 1 дом, 2 ряды)", Float) = 0
        _Cutoff("Cutoff", Range(0,1)) = 0.5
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
            #pragma target 3.0
            #pragma vertex SurfVert
            #pragma fragment SurfFrag
            #pragma shader_feature_local_fragment _METALLICSPECGLOSSMAP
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
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            // ткань (канал B маски): волна бежит по миру, порывы; края навесов у стоек сдвигаются на 2–3 см
            Varyings SurfVert(Attributes v)
            {
                float4 m = SAMPLE_TEXTURE2D_LOD(_MetallicGlossMap, sampler_MetallicGlossMap, v.texcoord, 0);
                if (m.b > 0.5)
                {
                    float3 w = TransformObjectToWorld(v.positionOS.xyz);
                    float ph = w.x * 0.9 + w.z * 0.7;
                    float g = sin(_Time.y * 2.3 + ph) * 0.6 + sin(_Time.y * 3.7 + ph * 1.9) * 0.4;
                    float gust = 0.55 + 0.45 * sin(_Time.y * 0.37 + w.x * 0.05 + w.z * 0.03);
                    w.y += g * 0.035 * gust;
                    w.xz += float2(0.6, 0.3) * g * 0.015 * gust;
                    v.positionOS.xyz = TransformWorldToObject(w);
                }
                return LitPassVertex(v);
            }

            // ---------------------------------------------------------------- шум
            float H21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(H21(i), H21(i + float2(1, 0)), f.x), lerp(H21(i + float2(0, 1)), H21(i + 1), f.x), f.y);
            }
            float Fbm(float2 p) { return VN(p) * 0.55 + VN(p * 2.13 + 7.1) * 0.3 + VN(p * 4.37 + 3.3) * 0.15; }
            // мягкая линия: 1 на расстоянии < w (сглажено по пикселю)
            float Ln(float d, float w) { float fw = max(fwidth(d), 1e-4); return 1 - smoothstep(w - fw, w + fw, d); }

            struct Pat { float3 col; float h; float gloss; float cav; };

            // uv — метры на плоскости проекции (y — вверх для стен), det — 0 вдали (без мелочи), wall — 1 для стен
            Pat Pattern(float2 uv, int type, float3 base, float det, float wall, float posters, float worldY)
            {
                Pat o; o.col = base; o.h = 0; o.gloss = -1; o.cav = 0;
                float n = Fbm(uv * 3.1), big = Fbm(uv * 0.33 + 17.0);
                if (type == 1) // штукатурка: пятна, мелкий рельеф, редкие сколы до кирпича
                {
                    o.col = base * lerp(0.84, 1.06, big) * lerp(0.95, 1.03, n);
                    o.h = n * 0.6 + VN(uv * 15.0) * 0.4;
                    float chip = VN(uv * 2.2 + 11.0) * VN(uv * 0.7 + 3.0) + (n - 0.5) * 0.12;
                    float c = smoothstep(0.62, 0.635, chip) * wall * det;
                    float2 bq = float2(uv.x / 0.25 + floor(uv.y / 0.075) * 0.5, uv.y / 0.075);
                    float mort = Ln(min(min(frac(bq.x), 1 - frac(bq.x)) * 0.25, min(frac(bq.y), 1 - frac(bq.y)) * 0.075), 0.007);
                    float3 brick = lerp(float3(0.62, 0.36, 0.26) * lerp(0.8, 1.1, H21(floor(bq))), float3(0.7, 0.64, 0.55), mort);
                    o.col = lerp(o.col, brick, c);
                    o.h = lerp(o.h, -1.2 - mort, c);
                    o.cav = c * 0.5;
                }
                else if (type == 2) // кирпич вразбежку
                {
                    float row = floor(uv.y / 0.075);
                    float2 q = float2(uv.x / 0.25 + row * 0.5, uv.y / 0.075);
                    float2 f = frac(q);
                    float m = Ln(min(min(f.x, 1 - f.x) * 0.25, min(f.y, 1 - f.y) * 0.075), 0.007) * det;
                    float v = H21(floor(q));
                    o.col = lerp(base * lerp(0.76, 1.14, v) * lerp(0.92, 1.04, n), float3(0.72, 0.66, 0.56), m);
                    o.h = (1 - m) * 0.8 + n * 0.25;
                    o.cav = m;
                }
                else if (type == 3) // майолика: звёзды-гирих на изразцах 36 см
                {
                    float2 id = floor(uv / 0.36), q = frac(uv / 0.36) - 0.5;
                    float d1 = max(abs(q.x), abs(q.y)), d2 = (abs(q.x) + abs(q.y)) * 0.7071;
                    float s = min(d1, d2), inner = max(d1, d2);
                    float3 deep = base * lerp(0.9, 1.08, H21(id));
                    float3 turq = float3(0.16, 0.6, 0.64), white = float3(0.93, 0.9, 0.82), gold = float3(0.92, 0.7, 0.22);
                    float3 c = deep;
                    c = lerp(c, turq, step(s, 0.23));
                    c = lerp(c, white * 0.96, step(inner, 0.13));
                    c = lerp(c, gold, step(length(q), 0.05));
                    float lines = max(Ln(abs(s - 0.23), 0.011), Ln(abs(inner - 0.13), 0.009));
                    lines = max(lines, Ln(abs(abs(q.x) - abs(q.y)) * 0.7071, 0.008) * step(0.23, s)); // лучи к углам
                    c = lerp(c, white, lines * det);
                    float grout = Ln(0.5 - d1, 0.012) * det;
                    o.col = lerp(c, float3(0.62, 0.6, 0.55), grout);
                    o.h = (1 - grout) * (1 - d1 * 0.4) + lines * 0.15;
                    o.gloss = lerp(0.8, 0.3, grout);
                    o.cav = grout;
                }
                else if (type == 4) // глазурованная черепица/плитка купола
                {
                    float row = floor(uv.y / 0.28);
                    float2 q = float2(uv.x / 0.45 + row * 0.5, uv.y / 0.28);
                    float2 f = frac(q);
                    float g = Ln(min(min(f.x, 1 - f.x) * 0.45, min(f.y, 1 - f.y) * 0.28), 0.01) * det;
                    float v = H21(floor(q));
                    o.col = lerp(base * lerp(0.82, 1.1, v) * lerp(0.94, 1.03, big), base * 0.45, g);
                    o.h = (1 - g) * (0.6 + 0.4 * f.y);
                    o.gloss = lerp(0.74, 0.25, g) * lerp(0.85, 1.0, v);
                    o.cav = g;
                }
                else if (type == 5) // бетонные панели: швы, потёки, заплаты
                {
                    float2 f = frac(uv / float2(3.2, 2.9));
                    float seam = Ln(min(min(f.x, 1 - f.x) * 3.2, min(f.y, 1 - f.y) * 2.9), 0.02) * det;
                    float streak = VN(float2(uv.x * 1.7, uv.y * 0.09)) * wall;
                    o.col = base * lerp(0.82, 1.05, big) * lerp(1.0, 0.8, streak * streak) * lerp(0.94, 1.03, n);
                    o.col = lerp(o.col, base * 0.5, seam);
                    o.h = n * 0.5 - seam;
                    o.cav = seam;
                }

                // выцветшие афиши: на стенах домов, полоса 1–2.6 м
                if (posters > 0.5 && wall > 0.5 && (type == 1 || type == 5) && det > 0)
                {
                    float cx = floor(uv.x / 4.0), r = H21(float2(cx, 7.7)), r2 = H21(float2(cx, 3.1));
                    if (r < 0.5)
                    {
                        float2 p0 = float2(cx * 4.0 + 0.3 + r2 * 3.0, 1.0 + r * 0.9);
                        float2 l = (uv - p0) / float2(0.62, 0.88);
                        float edge = (VN(uv * 22.0) - 0.5) * 0.06;
                        if (all(l > edge) && all(l < 1 - edge) && !(l.x + (1 - l.y) < 0.12 + r2 * 0.2 && r2 > 0.5))
                        {
                            float k = H21(float2(cx, 9.3));
                            float3 pc = k < 0.25 ? float3(0.78, 0.38, 0.32) : k < 0.5 ? float3(0.42, 0.55, 0.72) : k < 0.75 ? float3(0.86, 0.74, 0.42) : float3(0.45, 0.66, 0.48);
                            float3 paper = lerp(float3(0.9, 0.87, 0.8), pc, 0.25);
                            float3 c = l.y > 0.68 ? pc : paper;                                     // шапка
                            float txt = step(frac(l.y * 11.0), 0.42) * step(0.12, l.x) * step(l.x, 0.88 - frac(l.y * 3.7) * 0.3) * step(0.12, l.y) * step(l.y, 0.6);
                            c = lerp(c, float3(0.3, 0.3, 0.32), txt * 0.55);
                            c = lerp(c, float3(0.9, 0.88, 0.84), 0.35 + VN(uv * 6.0) * 0.25);       // выгорело
                            o.col = c * lerp(0.9, 1.02, n);
                            o.h += 0.3; o.gloss = 0.1;
                        }
                    }
                }

                // грязь у основания стен
                if (wall > 0.5 && type != 4)
                {
                    float hgt = 0.5 + 0.4 * VN(float2(uv.x * 1.3, 2.0));
                    float w = saturate(1 - worldY / hgt); w = w * w * (0.6 + 0.4 * n);
                    o.col = lerp(o.col, o.col * float3(0.52, 0.47, 0.4), w * 0.85);
                    o.cav = max(o.cav, w * 0.4);
                    if (o.gloss >= 0) o.gloss *= 1 - w * 0.7;
                }
                return o;
            }

            void SurfFrag(Varyings input, out half4 outColor : SV_Target0)
            {
                UNITY_SETUP_INSTANCE_ID(input);
                UNITY_SETUP_STEREO_EYE_INDEX_POST_VERTEX(input);
                SurfaceData s;
                InitializeStandardLitSurfaceData(input.uv, s);
            #ifdef LOD_FADE_CROSSFADE
                LODFadeCrossFade(input.positionCS);
            #endif
                float4 mask = SAMPLE_TEXTURE2D(_MetallicGlossMap, sampler_MetallicGlossMap, input.uv);
                int type = (int)round(mask.g * 8.0);
                float3 P = input.positionWS;
                float3 N = normalize(input.normalWS);
                if (type > 0 && _Parallax < 1.5)
                {
                    float dist = distance(P, _WorldSpaceCameraPos);
                    float det = saturate(1 - (dist - 45.0) / 45.0);
                    float3 w = pow(abs(N), 6.0); w /= (w.x + w.y + w.z);
                    float wall = step(abs(N.y), 0.55);
                    Pat a, b, c;
                    a.col = 0; a.h = 0; a.gloss = 0; a.cav = 0; b = a; c = a;
                    if (w.x > 0.02) a = Pattern(float2(P.z * sign(N.x), P.y), type, s.albedo, det, wall, _Parallax, P.y);
                    if (w.z > 0.02) b = Pattern(float2(-P.x * sign(N.z), P.y), type, s.albedo, det, wall, _Parallax, P.y);
                    if (w.y > 0.02) c = Pattern(P.xz, type, s.albedo, det, wall, 0, P.y);
                    float3 col = a.col * w.x + b.col * w.z + c.col * w.y;
                    float h = a.h * w.x + b.h * w.z + c.h * w.y;
                    float cav = a.cav * w.x + b.cav * w.z + c.cav * w.y;
                    float gl = (a.gloss >= 0 ? a.gloss : s.smoothness) * w.x + (b.gloss >= 0 ? b.gloss : s.smoothness) * w.z + (c.gloss >= 0 ? c.gloss : s.smoothness) * w.y;
                    s.albedo = col;
                    s.smoothness = gl;
                    s.occlusion = 1 - cav * 0.35;
                    // рельеф: градиент поверхности по экранным производным высоты (Mikkelsen)
                    float3 dpx = ddx(P), dpy = ddy(P);
                    float dhx = ddx(h), dhy = ddy(h);
                    float3 r1 = cross(dpy, N), r2 = cross(N, dpx);
                    float dt = dot(dpx, r1);
                    float3 g = (dhx * r1 + dhy * r2) / (abs(dt) > 1e-10 ? dt : 1e-10);
                    N = normalize(N - g * (0.0045 * _BumpScale * det));
                }
                input.normalWS = N;
                InputData d;
                InitializeInputData(input, s.normalTS, d);
                InitializeBakedGIData(input, d);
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
