// Покров времени года: снег (зима), опавшие листья (осень), лепестки урюка (весна). Экранный проход после непрозрачных предметов:
// по глубине и нормали находит поверхность, по карте крыш (_PoshtRoof, RoofMap) — открыта ли она небу, и кладёт покров с обычным
// светом URP: солнце с тенями, фонари, пробы, SSAO. Поэтому под навесами и куполом сухо, а материалы сцены менять не нужно.
// Люди, тачка и машины в карту крыш не входят — они выше неё, и снег на них не ложится.
Shader "Hidden/Posht/SeasonCover"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off
        Blend SrcAlpha OneMinusSrcAlpha, Zero One
        Pass
        {
            Name "SeasonCover"
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile _ _ADDITIONAL_LIGHTS
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #pragma multi_compile_fragment _ _SCREEN_SPACE_OCCLUSION
            #pragma multi_compile_fragment _ _LIGHT_COOKIES
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fragment _ FOG_LINEAR FOG_EXP FOG_EXP2
            #include_with_pragmas "Packages/com.unity.render-pipelines.universal/ShaderLibrary/ProbeVolumeVariants.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareNormalsTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.core/Runtime/Utilities/Blit.hlsl"
            #include "PoshtCloudShadow.hlsl"

            TEXTURE2D(_PoshtRoof);  SAMPLER(sampler_PoshtRoof);      // высота верхней поверхности, м
            TEXTURE2D(_PoshtTrees); SAMPLER(sampler_PoshtTrees);     // густота деревьев 0..1
            TEXTURE2D(_PoshtPlanTex); SAMPLER(sampler_PoshtPlanTex); // план земли: A — натоптанность
            float4 _PoshtRoofParams;     // x — полуразмер, y — размер текстуры, z — карта готова, w — размер плана земли
            float4 _PoshtCover;          // x — снег, y — листья, z — лепестки
            float4 _PoshtThaw;           // x — снег тает
            float _PoshtWet;
            TEXTURE2D(_PoshtTracks); SAMPLER(sampler_PoshtTracks);   // примятость 0..1, по кругу
            float4 _PoshtTrackParams;    // x — 1/размер, yz — середина, w — включено
            float _PoshtNight;
            float Track(float2 xz) { return SAMPLE_TEXTURE2D_LOD(_PoshtTracks, sampler_PoshtTracks, xz * _PoshtTrackParams.x, 0).r; }

            float H21(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
            float VN(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(H21(i), H21(i + float2(1, 0)), f.x), lerp(H21(i + float2(0, 1)), H21(i + 1), f.x), f.y);
            }
            float Fbm(float2 p) { return VN(p) * 0.55 + VN(p * 2.13 + 7.1) * 0.3 + VN(p * 4.37 + 3.3) * 0.15; }

            // объёмный шум: на крутых скатах плоский шум по xz тянется полосами вниз
            float VN3(float3 p)
            {
                float z = floor(p.y), f = p.y - z; f = f * f * (3 - 2 * f);
                return lerp(VN(p.xz + z * 19.19), VN(p.xz + (z + 1) * 19.19), f);
            }

            float RoofAt(float2 xz)
            {
                float2 uv = (xz + _PoshtRoofParams.x) / (2 * _PoshtRoofParams.x);
                if (any(uv < 0.001) || any(uv > 0.999)) return -100;      // за краем карты всё под открытым небом
                return SAMPLE_TEXTURE2D_LOD(_PoshtRoof, sampler_PoshtRoof, uv, 0).r;
            }
            // 1 — над точкой небо. Край рваный: выборка сдвинута шумом, 5 проб сглаживают клетку карты
            float Open(float3 P)
            {
                float2 j = float2(VN(P.xz * 5.3), VN(P.xz * 5.3 + 31.7)) - 0.5;
                float s = 0;
                float2 o[5] = { float2(0, 0), float2(0.2, 0.08), float2(-0.08, 0.2), float2(-0.2, -0.08), float2(0.08, -0.2) };
                for (int k = 0; k < 5; k++)
                {
                    float top = RoofAt(P.xz + j * 0.3 + o[k]);
                    float d = P.y - top;
                    // ниже крыши — укрыто; заметно выше всего неподвижного — подвижный предмет
                    s += smoothstep(-0.95, -0.35, d) * (top < -50 ? 1 : 1 - smoothstep(0.3, 0.45, d));
                }
                return s / 5;
            }

            // --- лист: возвращает маску; q — координаты от середины, L — длина
            float Leaf(float2 q, float L, float lobes, out float vein)
            {
                float x = q.x / L;                                       // −0.5 черешок … 0.5 кончик
                float w = (0.25 - x * x) * (1.35 - 0.7 * x);
                w *= lobes > 0.5 ? 0.75 + 0.5 * abs(sin((x + 0.5) * 9.4)) : 0.8;
                vein = 1 - smoothstep(0.0, 0.035, abs(q.y / L));
                return 1 - smoothstep(w - 0.03, w + 0.03, abs(q.y / L));
            }
            half3 LeafColor(float r)
            {
                half3 a = half3(0.72, 0.42, 0.08), b = half3(0.62, 0.2, 0.05), c = half3(0.78, 0.58, 0.14), d = half3(0.36, 0.2, 0.09);
                return r < 0.35 ? a : r < 0.6 ? b : r < 0.85 ? c : d;
            }

            half4 frag(Varyings i) : SV_Target
            {
                float2 uv = i.texcoord;
                float depth = SampleSceneDepth(uv);
            #if UNITY_REVERSED_Z
                if (depth < 1e-6) discard;
            #else
                if (depth > 0.99999) discard;
                depth = lerp(UNITY_NEAR_CLIP_VALUE, 1, depth);
            #endif
                float3 P = ComputeWorldSpacePosition(uv, depth, UNITY_MATRIX_I_VP);
                float3 N = SampleSceneNormals(uv);
                if (N.y < 0.12 || P.y < -1.2) discard;
                float dist = distance(P, _WorldSpaceCameraPos);
                float px = dist * 0.0011 + 0.0008;
                float open = _PoshtRoofParams.z > 0.5 ? Open(P) : (length(P.xz) > 37 ? 1 : 0);
                if (open < 0.02) discard;

                SurfaceData s = (SurfaceData)0;
                s.alpha = 1; s.occlusion = 1; s.normalTS = half3(0, 0, 1);
                float a = 0;
                half3 extra = 0;

                // следы ног и колёс вокруг камеры
                float trodFade = saturate((22.5 - max(abs(P.x - _PoshtTrackParams.y), abs(P.z - _PoshtTrackParams.z))) / 3);
                float trod = _PoshtTrackParams.w > 0.5 && trodFade > 0 ? Track(P.xz) * trodFade * (1 - smoothstep(0.2, 0.4, P.y)) : 0;
                {
                    bool petals = _PoshtCover.z > _PoshtCover.y;
                    float k = petals ? _PoshtCover.z : _PoshtCover.y;
                    if (k > 0.01 && N.y > 0.55 && P.y < 7)
                    {
                    float2 tuv = (P.xz + _PoshtRoofParams.x) / (2 * _PoshtRoofParams.x);
                    float trees = all(tuv > 0) && all(tuv < 1) ? SAMPLE_TEXTURE2D_LOD(_PoshtTrees, sampler_PoshtTrees, tuv, 0).r : 0.2;
                    float drift = smoothstep(0.42, 0.78, VN(P.xz * 0.45) * 0.65 + VN(P.xz * 1.7) * 0.35);
                    float dens = petals ? trees * (0.06 + 0.60 * drift * drift) : saturate(trees * (0.4 + 0.8 * drift) + 0.10 * drift + 0.015);
                    dens *= k * open * (1 - 0.85 * trod);                       // под ногами и колёсами листву размело
                    float cell = petals ? 0.055 : 0.17;
                    half3 col = 0; float cov = 0; float3 Nl = N;
                    float seen = saturate(1.6 - px / (cell * 0.35));        // мельче пикселя — ровный средний тон
                    if (seen > 0.01)
                        for (int l = 0; l < 3; l++)
                        {
                            float c1 = cell * (1 + l * 0.23);
                            float2 q = P.xz / c1 + l * 17.3 + P.y;
                            q = float2(q.x * 0.8 - q.y * 0.6, q.x * 0.6 + q.y * 0.8);
                            float2 id = floor(q), f = frac(q) - 0.5;
                            float r1 = H21(id + l), r2 = H21(id + 7.7), r3 = H21(id * 1.3 + 3.9);
                            if (r1 > dens * 1.25) continue;
                            f -= (float2(r2, r3) - 0.5) * 0.35;
                            float an = r3 * 6.283, sn, cn; sincos(an, sn, cn);
                            f = float2(f.x * cn - f.y * sn, f.x * sn + f.y * cn);
                            float v, m = Leaf(f, petals ? 0.62 : lerp(0.6, 0.9, r2), petals ? 0 : step(0.72, r2), v);
                            half3 lc = petals ? lerp(half3(0.95, 0.80, 0.82), half3(0.97, 0.93, 0.92), r2) : LeafColor(H21(id + 11.1)) * lerp(0.75, 1.2, r2) * (1 - v * 0.28);
                            col = lerp(col, lc, m); cov = max(cov, m);
                            Nl = normalize(lerp(Nl, N + float3(cn, 0, sn) * (r2 - 0.5) * 0.9, m));
                        }
                    float avg = petals ? dens * 0.5 : saturate(dens * 0.85);
                    half3 mean = petals ? half3(0.95, 0.86, 0.87) : half3(0.56, 0.35, 0.10);
                    s.albedo = lerp(mean, cov > 0 ? col : mean, seen);
                    a = lerp(avg, cov, seen);
                    s.smoothness = lerp(petals ? 0.3 : 0.22, 0.72, _PoshtWet);
                    s.albedo *= lerp(1, 0.62, _PoshtWet * (petals ? 0.4 : 1));   // мокрый лист темнее и блестит
                    N = Nl;
                    }
                }
                float snowA = 0;
                float snow = _PoshtCover.x; half3 under = s.albedo; float underA = a, underS = s.smoothness; float3 underN = N;
                if (snow > 0.01)
                {
                    float n = Fbm(P.xz * 0.55), fine = N.y > 0.9 ? Fbm(P.xz * 3.1) : VN3(P * 2.7) * 0.6 + VN3(P * 6.3 + 11) * 0.4;
                    // круче 45° снег держится плохо; порог рваный
                    float hold = smoothstep(0.38, 0.62, N.y + (fine - 0.5) * 0.34);
                    float amount = saturate(snow * 1.5 - (1 - n) * 0.35);
                    a = hold * smoothstep(0.12, 0.42, open * amount);
                    // столы, скамьи и прилавки люди обмели: на высоте 0.38–1.2 м почти пусто
                    a *= 1 - 0.92 * smoothstep(0.36, 0.44, P.y) * (1 - smoothstep(1.15, 1.35, P.y));
                    // тропы и дороги: снег утоптан и подтаял
                    float ground = 1 - smoothstep(0.12, 0.3, P.y);
                    float4 plan = SAMPLE_TEXTURE2D_LOD(_PoshtPlanTex, sampler_PoshtPlanTex, P.xz / max(_PoshtRoofParams.w, 1) + 0.5, 0);
                    float worn = saturate(plan.a * 1.15 + (VN(P.xz * 0.23 + 5) - 0.62) * 0.9) * ground;
                    // колеи: две улицы по краю базара (оси z = 135 и x = 135, полосы ±1.75, колёса ±0.75)
                    float2 rd = abs(float2(P.z - 135, P.x - 135));
                    float r0 = min(rd.x, rd.y);
                    float onRoad = 1 - smoothstep(3.3, 3.6, r0);
                    float rut = abs(abs(r0 - 1.75) - 0.75);
                    float tracks = onRoad * (1 - smoothstep(0.16, 0.42, rut + (fine - 0.5) * 0.3));
                    worn = max(worn, max(tracks, onRoad * 0.45) * ground);
                    float thaw = _PoshtThaw.x;
                    worn = max(worn, max(thaw * (0.35 + 0.65 * fine), trod * 0.62) * ground);
                    float2 e = float2(0.045, 0);
                    #define SH(q) (Fbm((q) * 0.9) * 0.16 + VN((q) * 4.7) * 0.028 + VN((q) * 15.0) * 0.006)
                    float h0 = SH(P.xz), hx = SH(P.xz + e.xy), hz = SH(P.xz + e.yx);
                    // след: ямка с валиком по краю; солнце показывает её тенью
                    float th = _PoshtTrackParams.w * ground * trodFade;
                    h0 -= trod * 0.085; hx -= Track(P.xz + e.xy) * th * 0.085; hz -= Track(P.xz + e.yx) * th * 0.085;
                    float bump = saturate(1.4 - dist / 45) * (1 + worn * 0.8);
                    float3 Ns = normalize(lerp(N, float3(0, 1, 0), 0.45) + float3(h0 - hx, 0, h0 - hz) / e.x * 0.75 * bump);
                    half3 white = lerp(half3(0.62, 0.68, 0.77), half3(0.74, 0.78, 0.83), saturate(n * 1.3));
                    half3 slush = half3(0.42, 0.40, 0.385) * lerp(0.75, 1.15, fine);
                    s.albedo = lerp(white, slush, smoothstep(0.35, 0.95, worn) * 0.85);
                    s.albedo = lerp(s.albedo, s.albedo * half3(0.70, 0.76, 0.86), trod * (1 - worn * 0.5));
                    s.smoothness = lerp(0.28, 0.5, worn) + 0.3 * thaw * worn;
                    a *= 1 - thaw * ground * smoothstep(0.3, 0.75, VN(P.xz * 0.8 + 9)) * 0.85;      // проталины
                    a *= 1 - tracks * ground * 0.75 * smoothstep(0.35, 0.6, VN(P.xz * 1.9) + 0.25);
                    N = Ns;
                    // искры: редкие кристаллы, видны вблизи и на солнце
                    float2 g = floor(P.xz * 130);
                    float3 V = GetWorldSpaceNormalizeViewDir(P);
                    float tw = frac(H21(g) * 17.3 + dot(V, float3(7.1, 5.3, 6.7)) * 1.4);
                    extra = step(0.993, H21(g + 3.1)) * step(0.72, tw) * saturate(1 - dist / 14) * (1 - worn) * 2.2;
                    snowA = a;
                    // снег ложится поверх листвы
                    s.albedo = lerp(under, s.albedo, a); s.smoothness = lerp(underS, s.smoothness, a); N = normalize(lerp(underN, N, a));
                    a = a + underA * (1 - a);
                }
                if (a < 0.01) discard;

                InputData d = (InputData)0;
                d.positionWS = P;
                d.normalWS = N;
                d.viewDirectionWS = GetWorldSpaceNormalizeViewDir(P);
                d.shadowCoord = TransformWorldToShadowCoord(P);
                d.normalizedScreenSpaceUV = uv;
                d.fogCoord = InitializeInputDataFog(float4(P, 1), 0);
                d.shadowMask = half4(1, 1, 1, 1);
                float4 occ = 1;
            #if defined(PROBE_VOLUMES_L1) || defined(PROBE_VOLUMES_L2)
                d.bakedGI = SAMPLE_GI(half3(0, 0, 0), GetAbsolutePositionWS(P), N, d.viewDirectionWS, i.positionCS.xy, occ, d.shadowMask);
            #else
                d.bakedGI = SampleSH(N);
            #endif
                // запечённый свет несёт тепло летней плитки: под снегом её нет, рассеянный свет на нём — от неба
                half sn = saturate(snow) * saturate(snowA);
                half gl = dot(d.bakedGI, half3(0.2126, 0.7152, 0.0722));
                d.bakedGI = lerp(d.bakedGI, gl * half3(0.88, 0.99, 1.17), 0.9 * sn);
                half4 c = UniversalFragmentPBR(d, s);
                half cl = dot(c.rgb, half3(0.2126, 0.7152, 0.0722));
                c.rgb = lerp(c.rgb, cl * half3(0.985, 1.0, 1.03), 0.5 * sn * (1 - _PoshtNight));      // белое остаётся белым и под низким солнцем
                Light sun = GetMainLight(d.shadowCoord); sun.color *= PoshtCloudShadow(d.positionWS);
                c.rgb += extra * sun.color * sun.shadowAttenuation * saturate(sun.direction.y * 3) * 0.6;
                c.rgb = MixFog(c.rgb, d.fogCoord);
                return half4(c.rgb, saturate(a));
            }
            ENDHLSL
        }
    }
    FallBack Off
}
