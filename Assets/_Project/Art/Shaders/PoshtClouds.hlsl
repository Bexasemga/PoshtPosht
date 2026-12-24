// Объёмные облака Чорсу: одна плотность на всех — её читают и небо (карта облаков), и тени на земле, поэтому тень лежит под своим облаком.
// Мир в метрах, облачный слой стоит низко (сотни метров) и мельче настоящего: на небе видно то же самое, а по рынку бегут пятна тени, а не гаснет весь квартал.
// Числа ставит CloudSky (C#).
#ifndef POSHT_CLOUDS_INCLUDED
#define POSHT_CLOUDS_INCLUDED

TEXTURE3D(_PoshtCloudVol); SAMPLER(sampler_PoshtCloudVol);   // R — клубы, G/B — мелкие клубы, A — где вообще есть облака
float4 _PoshtCloudEye;     // xyz — откуда смотрим, w — время роста, с
float4 _PoshtCloudWind;    // xy — снос ветром, м; zw — направление ветра
float4 _PoshtCloudSky;     // x — облачность, y — тип (0 слоистые … 0.5 кучевые … 1 грозовые), z — плотность (1/м), w — шагов
float4 _PoshtCloudLayer;   // x — низ слоя, y — толщина, z — размер клубов, w — радиус «земли» (кривизна к горизонту)

float CRemap(float v, float a, float b) { return saturate((v - a) / max(b - a, 1e-4)); }

// расстояние вдоль луча до высоты H над глазом с учётом кривизны
float CloudHit(float3 d, float H)
{
    float a = dot(d.xz, d.xz) / (2.0 * _PoshtCloudLayer.w);
    return 2.0 * H / max(d.y + sqrt(max(d.y * d.y + 4.0 * a * H, 0.0)), 1e-4);
}

// высота точки в слое 0..1
float CloudHeight(float3 p)
{
    float2 r = p.xz - _PoshtCloudEye.xz;
    return (p.y + dot(r, r) / (2.0 * _PoshtCloudLayer.w) - _PoshtCloudLayer.x) / _PoshtCloudLayer.y;
}

float CloudLocalCover(float2 xz)
{
    float t = _PoshtCloudEye.w;
    float a = SAMPLE_TEXTURE3D_LOD(_PoshtCloudVol, sampler_PoshtCloudVol, float3(xz.x, t * 4.0, xz.y) / 3700.0, 0).a;
    float c = _PoshtCloudSky.x;
    return smoothstep(1.0 - c - 0.16, 1.0 - c + 0.26, a);
}

float CloudDensity(float3 p, bool fine)
{
    float h = CloudHeight(p);
    if (h <= 0.0 || h >= 1.0) return 0.0;
    float t = _PoshtCloudEye.w;
    p.xz -= _PoshtCloudWind.xy + _PoshtCloudWind.zw * (h * 110.0);      // верх облака ветер уносит дальше
    float cov = CloudLocalCover(p.xz);
    if (cov <= 0.01) return 0.0;

    float type = _PoshtCloudSky.y;
    float top = lerp(lerp(0.26, 0.62, saturate(type * 2.0)), 1.0, saturate(type * 2.0 - 1.0));
    top *= lerp(1.0, 0.45 + 0.55 * cov, saturate(type * 2.0));           // маленькое облако ниже большого
    float prof = smoothstep(0.0, 0.07, h) * (1.0 - smoothstep(top * 0.45, top, h));
    if (prof <= 0.0) return 0.0;

    // клубы медленно «всплывают» сквозь облако — оно растёт и меняет форму
    float3 u = float3(p.x, p.y - t * 1.6, p.z) / _PoshtCloudLayer.z;
    float4 n = SAMPLE_TEXTURE3D_LOD(_PoshtCloudVol, sampler_PoshtCloudVol, u, 0);
    float base = CRemap(n.r, -(1.0 - (n.g * 0.65 + n.b * 0.35)) * 0.55, 1.0);
    float d = CRemap(base * prof, 1.0 - cov * 0.86, 1.0) * lerp(0.55, 1.0, cov);
    if (d <= 0.0 || !fine) return d;

    float3 v = float3(p.x, p.y - t * 3.2, p.z) / (_PoshtCloudLayer.z * 0.21);
    float2 f = SAMPLE_TEXTURE3D_LOD(_PoshtCloudVol, sampler_PoshtCloudVol, v, 0).gb;
    float e = f.x * 0.6 + f.y * 0.4;
    e = lerp(1.0 - e, e, saturate(h * 7.0));                              // внизу — клочья, наверху — цветная капуста
    return CRemap(d, (1.0 - e) * 0.62 * (1.0 - 0.7 * saturate(d * 1.5)), 1.0);
}

// полусфера <-> квадрат: горизонт — по краю карты, там у неё больше всего точек
float2 CloudEncode(float3 d)
{
    float2 p = d.xz / (abs(d.x) + abs(d.y) + abs(d.z));
    return float2(p.x + p.y, p.x - p.y) * 0.5 + 0.5;
}
float3 CloudDecode(float2 uv)
{
    float2 e = uv * 2.0 - 1.0;
    float2 p = float2(e.x + e.y, e.x - e.y) * 0.5;
    return normalize(float3(p.x, max(1.0 - abs(p.x) - abs(p.y), 0.0), p.y));
}
#endif
