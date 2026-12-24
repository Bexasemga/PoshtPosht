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
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitForwardPass.hlsl"

            #include "PoshtSeason.hlsl"
            // ткань (канал B маски): волна бежит по миру, порывы; края навесов у стоек сдвигаются на 2–3 см
            Varyings SurfVert(Attributes v)
            {
                float4 m = SAMPLE_TEXTURE2D_LOD(_MetallicGlossMap, sampler_MetallicGlossMap, v.texcoord, 0);
                if (m.b > 0.5)
                {
                    float3 w = TransformObjectToWorld(v.positionOS.xyz);
                    float ph = w.x * 0.9 + w.z * 0.7;
                    float g = sin(_Time.y * 2.3 + ph) * 0.6 + sin(_Time.y * 3.7 + ph * 1.9) * 0.4;
                    float gust = (0.55 + 0.45 * sin(_Time.y * 0.37 + w.x * 0.05 + w.z * 0.03)) * WindGain();
                    float push = WindGust(w.xz);
                    g += push * (1.2 + 1.1 * sin(_Time.y * 9.0 + ph * 3.1));
                    w.y += g * 0.035 * gust;
                    w.xz += float2(0.6, 0.3) * (g * 0.015 * gust + push * 0.05);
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
            // 1 там, где d < w; сглаживание на px метров (размер пикселя на поверхности) — без fwidth, нет полос на швах координат
            float Band(float d, float w, float px) { return 1 - smoothstep(w - px, w + px, d); }

            struct Pat { float3 col; float h; float gloss; float cav; };

            // uv — метры на плоскости проекции (y — вверх для стен), det — 0 вдали (без мелочи), wall — 1 для стен
            Pat Pattern(float2 uv, int type, float3 base, float det, float wall, float posters, float worldY, float px)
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
                else if (type == 3) // майолика: восьмиконечные звёзды-гирих (хатам) на изразцах 50 см, рельеф и износ
                {
                    const float C = 0.5;
                    float2 id = floor(uv / C), q = (frac(uv / C) - 0.5) * C;          // метры от центра изразца
                    float d1 = max(abs(q.x), abs(q.y)), d2 = (abs(q.x) + abs(q.y)) * 0.7071;
                    float star = min(d1, d2) - 0.118;                                // <0 внутри звезды
                    float oct = max(d1, d2) - 0.062;                                 // восьмиугольник в центре
                    float corner = length(abs(q) - C * 0.5) - 0.07;                  // «крест» на стыке четырёх изразцов
                    float3 turq = float3(0.13, 0.56, 0.6), white = float3(0.92, 0.9, 0.83), ochre = float3(0.86, 0.64, 0.24);
                    float3 deep = base * lerp(0.88, 1.08, H21(id));
                    float3 c = lerp(turq * lerp(0.9, 1.06, H21(id + 3.1)), deep, Band(star, 0, px));
                    c = lerp(c, white * 0.97, Band(oct, 0, px));
                    c = lerp(c, ochre, Band(length(q) - 0.025, 0, px));
                    c = lerp(c, deep * 0.9, Band(corner, 0, px));
                    // белые выпуклые контуры (резная смальта) и швы по краю изразца
                    float ol = max(Band(abs(star) - 0.011, 0, px), Band(abs(oct) - 0.008, 0, px));
                    ol = max(ol, Band(abs(corner) - 0.008, 0, px));
                    float edge = 0.5 * C - d1;
                    float grout = Band(edge - 0.006, 0, px) * det;
                    c = lerp(c, white, ol);
                    o.col = lerp(c, float3(0.6, 0.58, 0.53), grout);
                    // высота: изразец чуть выпуклый, контур выше, шов утоплен (фаски в метрах — свет ложится на несколько пикселей)
                    o.h = saturate(edge / 0.03) * (0.7 - d1 * 0.8) + saturate(0.025 - abs(star)) / 0.025 * 0.35 + (H21(id + 7.0) - 0.5) * 0.15;
                    o.gloss = lerp(0.82, 0.25, grout);
                    o.cav = grout * 0.8;
                    // износ «в отдельных местах»: гнёзда выпавших изразцов, сколы углов, выцветание
                    float cl = VN(uv * 0.55 + 31.0) * 0.65 + VN(uv * 2.1 + 5.0) * 0.35;
                    float miss = step(0.79, cl) * step(0.45, H21(id + 11.0));
                    float chip = step(H21(id + 17.0), 0.12) * Band(length(abs(q) - C * 0.5 + 0.02) - 0.06, 0, px);
                    miss = max(miss, chip) * det;
                    float fade = smoothstep(0.5, 0.85, VN(uv * 0.2 + 2.0)) * 0.55;
                    float lum = dot(o.col, float3(0.3, 0.59, 0.11));
                    o.col = lerp(o.col, lerp(lum.xxx, o.col, 0.5) * 1.08 + 0.06, fade);
                    o.gloss *= 1 - fade * 0.45;
                    float3 mortar = float3(0.62, 0.58, 0.5) * lerp(0.85, 1.05, n);
                    o.col = lerp(o.col, mortar, miss);
                    o.h = lerp(o.h, -1.3 + n * 0.4, miss);
                    o.gloss = lerp(o.gloss, 0.12, miss);
                    o.cav = max(o.cav, miss * 0.6);
                    o.h *= 4.0;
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


            // ---------------------------------------------------------------- купол Чорсу
            // Композиция по мотивам настоящего купола (1980, бирюзовая мозаика): от фонаря вниз — кобальтовые
            // «языки» с белым контуром и «глазом»-ромбом, по стыкам сегментов — тонкие кобальтовые нити с ромбиками,
            // внизу — пояс стрельчатых фестонов (кунгура) и кобальтовая кайма со звёздами. Всё — мелкая смальта 9 см.
            // Координаты — сам купол: центр (0,9,0), полуоси 36.6/20 (generate_chorsu.py: DOME_MESH_R, DOME_H).
            static const float DOME_RX = 36.6, DOME_RY = 20.0, DOME_Y0 = 9.0, DOME_PHI_TOP = 1.4338, DOME_SEGS = 16.0;

            bool OnDomeShell(float3 P, float3 N)
            {
                float2 e2 = float2(length(P.xz) / DOME_RX, (P.y - DOME_Y0) / DOME_RY);
                float e = dot(e2, e2);
                float3 en = normalize(float3(P.x / (DOME_RX * DOME_RX), (P.y - DOME_Y0) / (DOME_RY * DOME_RY), P.z / (DOME_RX * DOME_RX)));
                return P.y > DOME_Y0 + 0.05 && e > 0.93 && e < 1.03 && dot(N, en) > 0.6 && length(P.xz) > 5.6;
            }

            // стрельчатая арка фестона: высота кромки (метры по меридиану) над низом купола, uu ∈ [-0.5, 0.5]
            float FestoonY(float uu) { return 4.2 + 3.6 * pow(saturate(1 - abs(uu) * 2), 0.75); }

            // съёмка фильма (Trailer.Film): 1 — купол свежевыложенный, без крупных осыпей; в игре всегда 0
            float _PoshtPristine;

            Pat DomePattern(float3 P, float det, float px)
            {
                Pat o;
                float rh = length(P.xz);
                float th = atan2(P.x, P.z);
                float t = saturate((P.y - DOME_Y0) / DOME_RY);
                float phi = asin(t), v = phi / DOME_PHI_TOP;
                float a = th / 6.2831853 * DOME_SEGS;
                float u = frac(a + 0.5) - 0.5;                 // 0 — середина сегмента (оси порталов), ±0.5 — стык
                float seg = floor(a + 0.5);
                float segW = 6.2831853 * rh / DOME_SEGS;
                float X = u * segW;                            // метры поперёк сегмента
                float Y = phi * 29.0;                          // метры по меридиану от низа купола
                float2 m = float2(X, Y);

                const float3 COB = float3(0.06, 0.15, 0.46), TQ = float3(0.1, 0.56, 0.6), TQL = float3(0.42, 0.76, 0.74);
                const float3 WH = float3(0.93, 0.92, 0.87), MORT = float3(0.6, 0.57, 0.51);

                // --- смальта: сетка 9 см внутри сегмента, разброс тона, редкие светлые кусочки
                const float TS = 0.09;
                float2 tid = floor(m / TS), tq = frac(m / TS) - 0.5;
                float hv = H21(tid + seg * 7.13), hv2 = H21(tid * 1.7 + 3.3);
                float gw = saturate(1 - px / 0.025) * det;    // шов видно только вблизи — иначе муар
                float tgrout = Band(0.5 - max(abs(tq.x), abs(tq.y)), 0.09, 0.04) * gw;

                // --- поле
                float3 c = TQ * lerp(0.82, 1.12, hv) * lerp(0.92, 1.06, VN(m * 0.25));
                c = lerp(c, TQL, step(0.9, hv2));
                c = lerp(c, WH, step(0.985, hv2));
                float ol = 0, inl = 0;                         // белый контур (выпуклый) / кобальт (утоплен)

                // --- кайма снизу: кобальт, белые восьмиконечные звёзды через 1.8 м
                float rimTop = 2.2;
                float rim = Band(Y - rimTop, 0, px);
                float uu8 = frac(u * 8.0 + 0.5) - 0.5;
                float2 sq = float2(uu8 * segW / 8.0, Y - 1.1);
                float sd1 = max(abs(sq.x), abs(sq.y)), sd2 = (abs(sq.x) + abs(sq.y)) * 0.7071;
                float rstar = Band(min(sd1, sd2) - 0.42, 0, px) * rim;

                // --- фестоны: 4 стрельчатые арки на сегмент, под ними кобальт, внутри — бирюзовая капля
                float uu4 = frac(u * 4.0) - 0.5;
                float fy = FestoonY(uu4);
                float slope = abs(FestoonY(uu4 + 0.01) - FestoonY(uu4 - 0.01)) / (0.02 * segW / 4.0);
                float fd = (Y - fy) / sqrt(1 + slope * slope);  // ~расстояние в метрах до кромки, <0 — под ней
                float fest = Band(fd, 0, px) * (1 - rim);
                float2 dq = float2(uu4 * segW / 4.0, Y - (rimTop + 2.4));
                float drop = length(dq * float2(1.0, 0.55)) - 0.75;  // капля внутри арки
                // --- языки: от фонаря вниз, острый низ, ромб-«глаз»
                float vt = smoothstep(0.42, 0.62, v);
                float hw = lerp(0.18, 1.25, vt) * sqrt(saturate((v - 0.4) / 0.05));
                hw = min(hw, 0.3 * segW);
                float flame = (abs(X) - hw) * step(0.4, v) + (1 - step(0.4, v)) * 9.0;
                float Yc = 0.47 * DOME_PHI_TOP * 29.0;
                float2 rq = abs(float2(X, Y - Yc));
                float rhomb = (rq.x / 1.25 + rq.y / 2.3 - 1) * 1.05;
                float fl = min(flame, rhomb);
                float eye = (rq.x / 0.5 + rq.y / 0.95 - 1) * 0.45;
                // --- нити по стыкам сегментов с ромбиками
                float bx = (0.5 - abs(u)) * segW;              // метры до стыка
                float lz = 1e3;
                for (int k = 0; k < 3; k++)
                {
                    float2 lq = abs(float2(bx, Y - (0.56 + 0.13 * k) * DOME_PHI_TOP * 29.0));
                    lz = min(lz, (lq.x / 0.45 + lq.y / 0.8 - 1) * 0.4);
                }
                float thread = min(bx - 0.06, lz) + (1 - step(0.3, v)) * 9.0;

                // сборка цвета (снизу вверх по слоям)
                c = lerp(c, COB * lerp(0.85, 1.1, hv), fest);
                c = lerp(c, TQ * lerp(0.9, 1.1, hv), Band(drop, 0, px) * fest);
                c = lerp(c, COB * lerp(0.85, 1.1, hv), rim);
                c = lerp(c, WH, rstar);
                c = lerp(c, COB * lerp(0.85, 1.12, hv), Band(fl, 0, px));
                c = lerp(c, TQ, Band(eye, 0, px));
                c = lerp(c, WH, Band(eye + 0.25, 0, px));
                c = lerp(c, TQ, Band(abs(X) - 0.07, 0, px) * Band(flame, 0, px) * step(0.55, v)); // бирюзовая жилка в языке
                c = lerp(c, COB * lerp(0.85, 1.1, hv), Band(thread, 0, px));
                // белые контуры — выпуклые: кромка фестонов, языков, ромбов, каймы
                ol = max(ol, Band(abs(fd) - 0.13, 0, px) * (1 - rim));
                ol = max(ol, Band(abs(fl) - 0.11, 0, px));
                ol = max(ol, Band(abs(thread) - 0.05, 0, px));
                ol = max(ol, Band(abs(drop) - 0.07, 0, px) * fest);
                ol = max(ol, Band(abs(Y - rimTop) - 0.1, 0, px));
                c = lerp(c, WH * lerp(0.92, 1.02, hv), ol);
                inl = saturate(fest + rim + Band(fl, 0, px) + Band(thread, 0, px)) * (1 - ol);

                // рельеф (условные единицы; фаски шириной 5–10 см): контуры выпуклые, кобальт чуть утоплен, смальта бугристая
                float olH = max(max(saturate(1 - abs(fd) / 0.2) * (1 - rim), saturate(1 - abs(fl) / 0.18)),
                                max(saturate(1 - abs(thread) / 0.1), saturate(1 - abs(Y - rimTop) / 0.16)));
                o.h = olH * 1.0 - inl * 0.25 + (1 - tgrout) * 0.22 + (hv - 0.5) * 0.12 - tgrout * 0.2;
                o.gloss = lerp(0.8, 0.3, tgrout) * lerp(0.9, 1.0, hv2);
                o.cav = tgrout * 0.5;

                // --- износ: гнёзда выпавшей смальты (кучками, ~4%), выгоревший верх, потёки под кромкой
                float cl = VN(m * 0.32 + seg * 13.1) * 0.6 + VN(m * 1.6 + 4.0) * 0.4;
                float miss = step(0.79 + 0.14 * _PoshtPristine, cl) * step(0.35, H21(tid + 5.5));
                float patch = smoothstep(0.89, 0.91, VN(m * 0.12 + seg * 3.7 + 20.0)) * step(0.3, v) * (1 - _PoshtPristine); // крупная осыпь, редко
                miss = max(miss, patch * step(0.15, H21(tid + 9.1)));
                float fade = saturate(v * 0.55 + (VN(m * 0.07 + seg) - 0.5) * 0.9) * 0.55;
                float lum = dot(c, float3(0.3, 0.59, 0.11));
                c = lerp(c, lerp(lum.xxx, c, 0.55) * 1.1 + 0.05, fade);
                o.gloss *= 1 - fade * 0.4;
                float streak = pow(VN(float2(X * 1.7 + seg * 5.0, Y * 0.06)), 3.0) * saturate(1 - Y / 9.0);
                c *= 1 - streak * 0.35;
                float3 mortar = MORT * lerp(0.8, 1.05, VN(m * 3.0));
                c = lerp(c, mortar, miss * det);
                o.h = lerp(o.h, -1.0 + VN(m * 6.0) * 0.3, miss * det);
                o.gloss = lerp(o.gloss, 0.1, miss * det);
                o.cav = max(o.cav, miss * det * 0.7);
                o.col = c;
                o.h *= 1.6;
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
                    float px = dist * 0.0011 + 0.002;              // размер пикселя на поверхности, м (1080p, FOV ~60°)
                    float3 w = pow(abs(N), 6.0); w /= (w.x + w.y + w.z);
                    float wall = step(abs(N.y), 0.55) * step(-0.12, N.y);   // свод изнутри (смотрит вниз) — не «стена»: без сколов и грязи
                    Pat a, b, c;
                    a.col = 0; a.h = 0; a.gloss = 0; a.cav = 0; b = a; c = a;
                    bool dome = _Parallax < 0.5 && (type == 3 || type == 4) && OnDomeShell(P, N);
                    if (dome) { b = DomePattern(P, saturate(1 - (dist - 70.0) / 60.0), px); w = float3(0, 0, 1); }
                    else {
                    if (w.x > 0.02) a = Pattern(float2(P.z * sign(N.x), P.y), type, s.albedo, det, wall, _Parallax, P.y, px);
                    if (w.z > 0.02) b = Pattern(float2(-P.x * sign(N.z), P.y), type, s.albedo, det, wall, _Parallax, P.y, px);
                    if (w.y > 0.02) c = Pattern(P.xz, type, s.albedo, det, wall, 0, P.y, px);
                    }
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
                    N = normalize(N - g * ((dome ? 0.05 * saturate(1 - (dist - 70.0) / 60.0) * saturate(1.5 - px * 15.0) : 0.0045 * det) * _BumpScale));
                    if (dome) s.smoothness = lerp(s.smoothness, 0.45, saturate(px * 12.0));   // вдали плитки мельче пикселя — средний блеск
                    // разброс нормалей внутри пикселя → шероховатость (иначе верх купола искрит белым)
                    float3 nx = ddx(N), ny = ddy(N);
                    float rough = 1 - s.smoothness; rough *= rough;
                    s.smoothness = 1 - sqrt(sqrt(saturate(rough * rough + min(dot(nx, nx) + dot(ny, ny), 0.25))));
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
