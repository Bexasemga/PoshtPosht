// Небо Чорсу одной функцией: её зовут и само небо (Posht/SkyClouds), и вода с лужами (PoshtReflect.hlsl) — в отражении те же облака,
// звёзды и молнии, что над головой. До подключения: Core.hlsl и макрос POSHT_SKY_NOISE — имя текстуры T_CloudNoise в этом шейдере.
#ifndef POSHT_SKY_INCLUDED
#define POSHT_SKY_INCLUDED
#include "PoshtClouds.hlsl"

// глобальные (DayCycle)
float4 _PoshtSunDir, _PoshtSunColor, _PoshtZenith, _PoshtHorizon, _PoshtGround, _PoshtCloudLit, _PoshtCloudShade;
float4 _PoshtCloud; // xy — смещение облаков, z — облачность, w — время
float _PoshtNight;   // 0 день … 1 ночь (DayCycle)
float4 _PoshtMoonDir;

// карты облаков (CloudSky): прошлая и свежая, между ними плавный переход
TEXTURE2D(_PoshtCloudMapA); TEXTURE2D(_PoshtCloudMapB);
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
    float bend = SAMPLE_TEXTURE2D_LOD(POSHT_SKY_NOISE, sampler_LinearRepeat, q * 0.09 + o * 0.6, 0).r - 0.5;
    q.y += bend * 0.9;
    float a = SAMPLE_TEXTURE2D_LOD(POSHT_SKY_NOISE, sampler_LinearRepeat, q * float2(0.10, 0.62) + float2(-o, 0), 0).r;
    float b = SAMPLE_TEXTURE2D_LOD(POSHT_SKY_NOISE, sampler_LinearRepeat, q * float2(0.22, 1.9) + float2(-o * 1.7, bend * 0.3), 0).g;
    float c = SAMPLE_TEXTURE2D_LOD(POSHT_SKY_NOISE, sampler_LinearRepeat, q * 0.13 + float2(-o * 0.8, 0.37), 0).r;
    float v = saturate((a * 0.62 + b * 0.38 - 0.36) * 1.9) * smoothstep(0.32, 0.72, c);
    return v * smoothstep(0.03, 0.30, d.y) * _PoshtCloudMix.z;
}

// молния (CloudSky): где, сколько света и какая ветвь
TEXTURE2D(_PoshtBoltMap);        // R, G — свет двух разрядов внутри туч по всему небу
float4 _PoshtBolt;               // x, y — вспышки двух разрядов, z — яркость ветви до земли, w — её рисунок
float4 _PoshtBoltAt;             // xy — направление на ветвь, z — расстояние, м, w — низ туч над глазом, м

// ломаная разряда: крупные изгибы и мелкие зубцы
float BoltN(float x, float s) { return frac(sin(floor(x) * 12.9898 + s) * 43758.5453); }
float BoltW(float x, float s) { return lerp(BoltN(x, s), BoltN(x + 1.0, s), frac(x)) - 0.5; }
float BoltPath(float y, float s) { return BoltW(y / 150.0, s) * 120.0 + BoltW(y / 52.0, s + 3.1) * 44.0 + BoltW(y / 17.0, s + 7.7) * 13.0 + BoltW(y / 6.0, s + 9.3) * 4.0; }
half3 BoltChannel(float3 d)
{
    float2 f = _PoshtBoltAt.xy;
    float c = dot(d.xz, f), top = _PoshtBoltAt.w, D = _PoshtBoltAt.z, s = _PoshtBolt.w, px = D * 0.0011;
    if (c < 0.2) return 0;
    float t = D / c, y = d.y * t, x = dot(d.xz, float2(f.y, -f.x)) * t;
    if (y > top * 1.25) return 0;
    float a = BoltPath(y, s), k = (BoltPath(y + 2.0, s) - a) * 0.5, r = abs(x - a) / sqrt(1.0 + k * k) / px;
    float v = exp(-r * r * 0.9) * 3.2 + exp(-r * 0.30) * 0.30 + exp(-r * 0.055) * 0.07;
    [loop] for (int i = 0; i < 4; i++)                                 // боковые ветви: уходят в стороны и гаснут
    {
        float hb = top * (0.92 - 0.2 * i), q = (hb - y) / (top * (0.42 - 0.05 * i)), side = (i % 2) ? -1.0 : 1.0, s2 = s + 21.0 * (i + 1);
        if (q <= 0.0 || q >= 1.0) continue;
        r = abs(x - BoltPath(hb, s) - side * (hb - y) * (0.45 + 0.35 * BoltN(i, s)) - (BoltPath(y, s2) - BoltPath(hb, s2)) * 0.55) / px;
        v += (exp(-r * r * 2.2) * 1.3 + exp(-r * 0.35) * 0.12) * (1.0 - q);
    }
    return half3(0.80, 0.86, 1.10) * min(v * smoothstep(top * 1.22, top * 0.96, y) * _PoshtBolt.z, 6.0);
}

struct PoshtSkyIn { float3 sunDir; half3 sunCol, zen, hor, gnd, lit, shade; half cover, night; float t; };
PoshtSkyIn PoshtSkyNow()
{
    PoshtSkyIn o;
    o.sunDir = normalize(_PoshtSunDir.xyz + 1e-5); o.sunCol = _PoshtSunColor.rgb; o.zen = _PoshtZenith.rgb; o.hor = _PoshtHorizon.rgb; o.gnd = _PoshtGround.rgb;
    o.lit = _PoshtCloudLit.rgb; o.shade = _PoshtCloudShade.rgb; o.cover = _PoshtCloud.z; o.night = _PoshtNight; o.t = _PoshtCloud.w;
    return o;
}

// sunDisk — рисовать солнечный диск (в отражении блик солнца вода считает сама)
half3 PoshtSky(float3 d, PoshtSkyIn k, bool sunDisk)
{
    float3 sunDir = k.sunDir;
    half3 sunCol = k.sunCol, zen = k.zen, hor = k.hor, gnd = k.gnd, lit = k.lit, shade = k.shade;
    half cover = k.cover, night = k.night;
    float up = d.y;

    // небо: зенит/горизонт, под горизонтом — тёплая земля в дымке
    half h = saturate(up);
    half3 sky = lerp(hor, zen, pow(h, 0.45));
    sky = lerp(sky, gnd, saturate(-up * 6.0));

    // солнце: рассеяние вокруг (Ми) + диск
    float mu = dot(d, sunDir);
    half glow = pow(saturate(mu), 8.0) * 0.35 + pow(saturate(mu), 64.0) * 0.6;
    sky += sunCol * glow * (0.6 + 0.4 * (1.0 - h));
    half disk = sunDisk ? smoothstep(0.9993, 0.99965, mu) : 0;
    sky += sunCol * disk * 6.0;

    // ночь: звёзды (выше дымки горизонта) и луна с ореолом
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
        sky += Stars(d, k.t) * smoothstep(0.04, 0.3, up) * starMask * night * (1.0 - cover * 0.6) * half3(0.9, 0.95, 1.0);
    }

    if (_PoshtCloudMix.y > 0.5)
    {
        if (up > 0.0)
        {
            float ml = dot(d, _PoshtCloudLight.xyz);
            float ci = Cirrus(d);
            sky = lerp(sky, lerp(shade, lit, 0.8) * (1.0 + 1.1 * pow(saturate(ml), 10.0)), ci * 0.62);
            // объёмные: свет из карты, цвет и ореол — здесь
            float4 c = lerp(CloudMap(TEXTURE2D_ARGS(_PoshtCloudMapA, sampler_LinearClamp), d, _PoshtCloudShiftA.xyz),
                            CloudMap(TEXTURE2D_ARGS(_PoshtCloudMapB, sampler_LinearClamp), d, _PoshtCloudShiftB.xyz), _PoshtCloudMix.x);
            float back = saturate(ml);
            float phase = 1.14 + 0.30 * ml * ml + (1.2 * pow(back, 4.0) + 2.4 * pow(back, 18.0)) * (1.0 - 0.6 * c.a);   // серебряная кайма у солнца
            float3 cc = lit * c.r * phase + shade * c.g * 0.92;
            // против низкого солнца облако просвечивает его цветом, а не буреет; ночью край серебрит луна
            cc += lit * c.g * pow(back, 3.0) * 0.22 * saturate(1.2 - _PoshtCloudLight.y * 1.6);
            cc += half3(0.55, 0.66, 0.95) * c.r * night * (0.05 + 0.55 * pow(back, 10.0));
            float far = c.a > 0.002 ? saturate(c.b / c.a * 1.25) : 0;
            float haze = 1.0 - exp(-far * far * 2.6 - far * 0.5);
            cc = lerp(cc, hor * c.a, haze);
            if (_PoshtBolt.x + _PoshtBolt.y > 0.002)      // свет разряда уже рассеян по складкам туч
            {
                float bl = dot(SAMPLE_TEXTURE2D_LOD(_PoshtBoltMap, sampler_LinearClamp, CloudEncode(d), 0).rg, _PoshtBolt.xy);
                bl *= 0.30 + 1.5 * saturate(c.g / max(c.a, 0.05) * 2.2 - 0.95);                      // складки читаются и в самом свете
                bl = bl / (1.0 + 0.62 * bl);                                                      // ядро яркое, но не белая дыра
                cc += lerp(half3(0.42, 0.50, 1.00), half3(0.92, 0.96, 1.15), saturate(bl * 0.75)) * bl * (1.0 - 0.6 * haze);
            }
            sky = sky * (1.0 - c.a) + cc;
            if (_PoshtBolt.z > 0.002) sky += BoltChannel(d);
        }
    }
    if (_PoshtRainbow.w > 0.003 && up > -0.05)
    {
        float a = degrees(acos(clamp(dot(d, normalize(_PoshtRainbow.xyz)), -1, 1)));
        sky *= 1 - 0.10 * _PoshtRainbow.w * smoothstep(42.6, 44, a) * smoothstep(50.5, 49, a);   // тёмная полоса Александра
        sky += Rainbow(d) * _PoshtRainbow.w * (0.34 + 0.10 * dot(sunCol, 0.333)) * smoothstep(-0.05, 0.06, up);
    }
    return sky;
}
#endif
