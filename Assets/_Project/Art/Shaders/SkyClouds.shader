// Небо Чорсу: градиент зенит → горизонт, солнечный диск с ореолом, высокие перистые облака и объёмные кучевые из карты CloudSky,
// дымка у горизонта. Пока карты нет (видеокарта не умеет, материал сам по себе) — прежние плоские облака из шума T_CloudNoise.
// Цвета и солнце задаёт DayCycle глобальными переменными _Posht* (без DayCycle — значения материала).
Shader "Posht/SkyClouds"
{
    Properties
    {
        _CloudNoise ("Шум облаков", 2D) = "white" {}
        _Zenith ("Зенит", Color) = (0.30, 0.52, 0.86, 1)
        _Horizon ("Горизонт", Color) = (0.86, 0.84, 0.80, 1)
        _Ground ("Земля", Color) = (0.62, 0.56, 0.48, 1)
        _SunColorM ("Солнце", Color) = (1.6, 1.3, 1.0, 1)
        _SunDirM ("Направление на солнце", Vector) = (0.35, 0.37, 0.86, 0)
        _CloudLit ("Освещённые облака", Color) = (1.25, 1.18, 1.08, 1)
        _CloudShade ("Тень облаков", Color) = (0.62, 0.66, 0.74, 1)
        _Cover ("Облачность", Range(0, 1)) = 0.45
        _Exposure ("Экспозиция", Float) = 1
    }
    SubShader
    {
        Tags { "Queue" = "Background" "RenderType" = "Background" "PreviewType" = "Skybox" "RenderPipeline" = "UniversalPipeline" }
        Cull Off ZWrite Off

        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            #include "PoshtClouds.hlsl"
            TEXTURE2D(_CloudNoise); SAMPLER(sampler_CloudNoise);
            CBUFFER_START(UnityPerMaterial)
                float4 _CloudNoise_ST;
                half4 _Zenith, _Horizon, _Ground, _SunColorM, _CloudLit, _CloudShade;
                float4 _SunDirM;
                half _Cover, _Exposure;
            CBUFFER_END

            // глобальные (DayCycle); _PoshtSkyOn = 0 — берём значения материала
            float _PoshtSkyOn;
            float4 _PoshtSunDir, _PoshtSunColor, _PoshtZenith, _PoshtHorizon, _PoshtGround, _PoshtCloudLit, _PoshtCloudShade;
            float4 _PoshtCloud; // xy — смещение облаков, z — облачность, w — время
            float _PoshtNight;   // 0 день … 1 ночь (DayCycle)
            float4 _PoshtMoonDir;

            // карты облаков (CloudSky): прошлая и свежая, между ними плавный переход
            TEXTURE2D(_PoshtCloudMapA); TEXTURE2D(_PoshtCloudMapB); SAMPLER(sampler_PoshtCloudMapB);
            float4 _PoshtCloudShiftA, _PoshtCloudShiftB;   // xyz — насколько уплыли глаз и ветер с момента съёмки карты
            float4 _PoshtCloudMix;                         // x — доля свежей карты, y — 1: карты готовы, z — перистые облака, w — снос перистых
            float4 _PoshtCloudLight;                       // откуда светит солнце или луна

            float4 _PoshtRainbow;  // xyz — точка против солнца, w — сила

            // спектр: 0 — красный край (снаружи), 1 — фиолетовый
            half3 Spectrum(half x)
            {
                half3 c = saturate(1 - abs(x - half3(0.12h, 0.46h, 0.78h)) * half3(3.0h, 3.3h, 3.4h));
                c.r += 0.45h * saturate(1 - abs(x - 0.97h) * 5);
                return c * c * (3 - 2 * c);
            }
            half3 Rainbow(float3 d)
            {
                float a = degrees(acos(clamp(dot(d, normalize(_PoshtRainbow.xyz)), -1, 1)));
                half x1 = (42.6 - a) / 3.6, x2 = (a - 50.5) / 5.5;
                half3 c = Spectrum(x1) * step(0, x1) * step(x1, 1.2h) + Spectrum(x2) * step(0, x2) * step(x2, 1.2h) * 0.22h;
                c += 0.07h * smoothstep(42, 34, a);                                         // внутри дуги небо светлее
                return c;
            }

            float Hash31(float3 p)
            {
                p = frac(p * 0.1031);
                p += dot(p, p.zyx + 31.32);
                return frac((p.x + p.y) * p.z);
            }

            // звёзды: ячейки на кубе направлений, в редких ячейках — точка с мерцанием
            half Stars(float3 d, float t)
            {
                float3 c = d * 210.0;
                float3 id = floor(c);
                float h = Hash31(id);
                if (h < 0.965) return 0;
                float3 f = frac(c) - 0.5 - (float3(Hash31(id + 7.1), Hash31(id + 3.3), Hash31(id + 5.7)) - 0.5) * 0.6;
                half s = saturate(1.0 - length(f) * 3.2);
                half tw = 0.65 + 0.35 * sin(t * (1.5 + h * 4.0) + h * 40.0);
                return s * s * (0.35 + (h - 0.965) * 30.0) * tw;
            }

            struct A { float4 pos : POSITION; };
            struct V { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };

            V vert(A i)
            {
                V o;
                o.pos = TransformObjectToHClip(i.pos.xyz);
                o.dir = i.pos.xyz;
                return o;
            }

            half Density(float2 uv, float2 off, half cover)
            {
                half a = SAMPLE_TEXTURE2D_LOD(_CloudNoise, sampler_CloudNoise, uv * 0.45 + off, 0).r;
                half b = SAMPLE_TEXTURE2D_LOD(_CloudNoise, sampler_CloudNoise, uv * 1.3 + off * 1.7, 0).g;
                half n = a * 0.72 + b * 0.38;
                return saturate((n - (1.0 - cover)) * 2.6);
            }

            float4 CloudMap(TEXTURE2D_PARAM(m, sm), float3 d, float3 shift)
            {
                float3 q = d * CloudHit(d, _PoshtCloudLayer.x + _PoshtCloudLayer.y * 0.22 - _PoshtCloudEye.y) + shift;
                q.y = max(q.y, 1.0);
                return SAMPLE_TEXTURE2D_LOD(m, sm, CloudEncode(q), 0);
            }

            // перистые: тонкие волокна высоко, вытянуты по ветру
            float Cirrus(float3 d)
            {
                float2 w = _PoshtCloudWind.zw, p = d.xz / (d.y + 0.16);
                float2 q = float2(dot(p, w), dot(p, float2(-w.y, w.x)));
                float o = _PoshtCloudMix.w;
                float bend = SAMPLE_TEXTURE2D_LOD(_CloudNoise, sampler_CloudNoise, q * 0.09 + o * 0.6, 0).r - 0.5;
                q.y += bend * 0.9;
                float a = SAMPLE_TEXTURE2D_LOD(_CloudNoise, sampler_CloudNoise, q * float2(0.10, 0.62) + float2(-o, 0), 0).r;
                float b = SAMPLE_TEXTURE2D_LOD(_CloudNoise, sampler_CloudNoise, q * float2(0.22, 1.9) + float2(-o * 1.7, bend * 0.3), 0).g;
                float c = SAMPLE_TEXTURE2D_LOD(_CloudNoise, sampler_CloudNoise, q * 0.13 + float2(-o * 0.8, 0.37), 0).r;
                float v = saturate((a * 0.62 + b * 0.38 - 0.36) * 1.9) * smoothstep(0.32, 0.72, c);
                return v * smoothstep(0.03, 0.30, d.y) * _PoshtCloudMix.z;
            }

            half4 frag(V i) : SV_Target
            {
                bool g = _PoshtSkyOn > 0.5;
                float3 sunDir = normalize(g ? _PoshtSunDir.xyz : _SunDirM.xyz);
                half3 sunCol = g ? _PoshtSunColor.rgb : _SunColorM.rgb;
                half3 zen = g ? _PoshtZenith.rgb : _Zenith.rgb;
                half3 hor = g ? _PoshtHorizon.rgb : _Horizon.rgb;
                half3 gnd = g ? _PoshtGround.rgb : _Ground.rgb;
                half3 lit = g ? _PoshtCloudLit.rgb : _CloudLit.rgb;
                half3 shade = g ? _PoshtCloudShade.rgb : _CloudShade.rgb;
                half cover = g ? _PoshtCloud.z : _Cover;
                float t = g ? _PoshtCloud.w : _Time.y;
                float2 off = g ? _PoshtCloud.xy : float2(t * 0.004, t * 0.0015);

                float3 d = normalize(i.dir);
                float up = d.y;

                // небо: зенит/горизонт, под горизонтом — тёплая земля в дымке
                half h = saturate(up);
                half3 sky = lerp(hor, zen, pow(h, 0.45));
                sky = lerp(sky, gnd, saturate(-up * 6.0));

                // солнце: рассеяние вокруг (Ми) + диск
                float mu = dot(d, sunDir);
                half glow = pow(saturate(mu), 8.0) * 0.35 + pow(saturate(mu), 64.0) * 0.6;
                sky += sunCol * glow * (0.6 + 0.4 * (1.0 - h));
                half disk = smoothstep(0.9993, 0.99965, mu);
                sky += sunCol * disk * 6.0;

                // ночь: звёзды (выше дымки горизонта) и луна с ореолом
                half night = g ? _PoshtNight : 0;
                half starMask = 1;
                float3 moonDir = normalize(_PoshtMoonDir.xyz + 1e-5);
                float mm = dot(d, moonDir);
                if (night > 0.001)
                {
                    half moonDisk = smoothstep(0.99925, 0.9994, mm);
                    // терминатор: тень сбоку — «растущая» луна
                    float3 side = normalize(cross(moonDir, float3(0, 1, 0)) + 1e-5);
                    half phase = smoothstep(-0.006, 0.016, dot(d - moonDir * mm, side) + 0.016);
                    // моря — тёмные пятна, лимб чуть темнее
                    float2 mp = float2(dot(d - moonDir * mm, side), d.y - moonDir.y * mm) * 26.0;
                    half seas = 0.82 + 0.18 * sin(mp.x * 5.1 + 1.3) * sin(mp.y * 6.3 + mp.x * 2.2);
                    half3 moonCol = half3(1.0, 0.97, 0.9) * (0.16 + 0.84 * phase) * seas;
                    half halo = pow(saturate(mm), 420.0) * 0.4 + pow(saturate(mm), 24.0) * 0.09;
                    sky += half3(0.55, 0.65, 0.95) * halo * night;
                    starMask = 1.0 - moonDisk;
                    sky = lerp(sky, moonCol * 2.2, moonDisk * night);
                    float tt = g ? _PoshtCloud.w : _Time.y;
                    sky += Stars(d, tt) * smoothstep(0.04, 0.3, up) * starMask * night * (1.0 - cover * 0.6) * half3(0.9, 0.95, 1.0);
                }

                if (_PoshtCloudMix.y > 0.5)
                {
                    if (up > 0.0)
                    {
                        float ml = dot(d, _PoshtCloudLight.xyz);
                        float ci = Cirrus(d);
                        sky = lerp(sky, lerp(shade, lit, 0.8) * (1.0 + 1.1 * pow(saturate(ml), 10.0)), ci * 0.62);
                        // объёмные: свет из карты, цвет и ореол — здесь
                        float4 c = lerp(CloudMap(TEXTURE2D_ARGS(_PoshtCloudMapA, sampler_PoshtCloudMapB), d, _PoshtCloudShiftA.xyz),
                                        CloudMap(TEXTURE2D_ARGS(_PoshtCloudMapB, sampler_PoshtCloudMapB), d, _PoshtCloudShiftB.xyz), _PoshtCloudMix.x);
                        float back = saturate(ml);
                        float phase = 1.14 + 0.30 * ml * ml + (1.2 * pow(back, 4.0) + 2.4 * pow(back, 18.0)) * (1.0 - 0.6 * c.a);   // серебряная кайма у солнца
                        float3 cc = lit * c.r * phase + shade * c.g * 0.92;
                        // против низкого солнца облако просвечивает его цветом, а не буреет; ночью край серебрит луна
                        cc += lit * c.g * pow(back, 3.0) * 0.22 * saturate(1.2 - _PoshtCloudLight.y * 1.6);
                        cc += half3(0.55, 0.66, 0.95) * c.r * night * (0.05 + 0.55 * pow(back, 10.0));
                        float far = c.a > 0.002 ? saturate(c.b / c.a * 1.25) : 0;
                        float haze = 1.0 - exp(-far * far * 2.6 - far * 0.5);
                        cc = lerp(cc, hor * c.a, haze);
                        sky = sky * (1.0 - c.a) + cc;
                    }
                }
                else
                // облака: проекция на купол; два слоя шума, подсветка со стороны солнца
                if (up > 0.0)
                {
                    float2 uv = d.xz / (up + 0.12) * 0.55;
                    half den = Density(uv, off, cover);
                    float2 toSun = normalize(sunDir.xz + 1e-4) * 0.06;
                    half den2 = Density(uv + toSun, off, cover);
                    half self = saturate(1.0 - (den2 - den) * 2.2 - den * 0.35);   // тень внутри облака
                    half3 cc = lerp(shade, lit, self);
                    half silver = pow(saturate(mu), 12.0) * (1.0 - den) * 2.0;       // серебряная кайма у солнца
                    cc += sunCol * silver * 0.5;
                    half fade = smoothstep(0.0, 0.22, up);                              // у горизонта облака тают в дымке
                    half a = den * fade;
                    sky = lerp(sky, cc, a * 0.92);
                    sky = lerp(sky, hor, (1.0 - fade) * den * 0.3);
                }
                if (_PoshtRainbow.w > 0.003 && up > -0.05)
                {
                    float a = degrees(acos(clamp(dot(d, normalize(_PoshtRainbow.xyz)), -1, 1)));
                    sky *= 1 - 0.10 * _PoshtRainbow.w * smoothstep(42.6, 44, a) * smoothstep(50.5, 49, a);   // тёмная полоса Александра
                    sky += Rainbow(d) * _PoshtRainbow.w * (0.34 + 0.10 * dot(sunCol, 0.333)) * smoothstep(-0.05, 0.06, up);
                }
                return half4(sky * _Exposure, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
