// Отражение для воды и луж. Сначала то, что видно на экране (трассинг по буферу глубины: колесо, мосты, люди, деревья), потом настоящее небо
// (PoshtSky) — с облаками, которые плывут прямо сейчас. Луч, который упирается в крышу или дом за кадром (карта крыш RoofMap), берёт запечённую пробу.
#ifndef POSHT_REFLECT_INCLUDED
#define POSHT_REFLECT_INCLUDED
#include "PoshtSky.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
#include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
float _PoshtWaterDepth;      // 1 — есть буферы глубины и цвета (HIGH/ULTRA)
float _PoshtSkyOn;
TEXTURE2D(_PoshtRoof);       // высота крыш, м
float4 _PoshtRoofParams;     // x — полуразмер, z — карта готова

// rgb — что отразилось, a — попал ли луч
half4 PoshtSsr(float3 w, float3 r, float2 px)
{
    float stepLen = 0.25, ign = frac(52.9829189 * frac(dot(floor(px), float2(0.06711056, 0.00583715))));
    float3 p = w + r * stepLen * ign;
    [loop] for (int k = 0; k < 30; k++)
    {
        p += r * stepLen;
        stepLen *= 1.16;
        float4 c = TransformWorldToHClip(p);
        if (c.w <= 0) return 0;
        float4 sp = ComputeScreenPos(c);
        float2 uv = sp.xy / sp.w;
        if (any(uv < 0) || any(uv > 1)) return 0;
        float behind = c.w - LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_CameraDepthTexture, uv, 0).r, _ZBufferParams);
        if (behind > 0.02 && behind < stepLen * 3 + 0.3)
        {
            float3 lo = p - r * stepLen / 1.16, hi = p;          // уточняем точку: без этого силуэты ступеньками
            [loop] for (int j = 0; j < 4; j++)
            {
                float3 m = (lo + hi) * 0.5;
                c = TransformWorldToHClip(m); sp = ComputeScreenPos(c);
                if (c.w > LinearEyeDepth(SAMPLE_TEXTURE2D_X_LOD(_CameraDepthTexture, sampler_CameraDepthTexture, sp.xy / sp.w, 0).r, _ZBufferParams)) hi = m; else lo = m;
            }
            c = TransformWorldToHClip(hi); sp = ComputeScreenPos(c); uv = sp.xy / sp.w;
            float2 e = saturate(min(uv, 1 - uv) * 8);
            half3 col = SAMPLE_TEXTURE2D_X_LOD(_CameraOpaqueTexture, sampler_CameraOpaqueTexture, uv, 0).rgb;
            return half4(col, e.x * e.y * (1 - k / 30.0 * 0.3));
        }
    }
    return 0;
}

float RoofAt(float2 xz)
{
    float2 uv = (xz + _PoshtRoofParams.x) / (2 * _PoshtRoofParams.x);
    if (any(uv < 0.001) || any(uv > 0.999)) return -100;             // за краем карты (и в парке) — открытое небо
    return SAMPLE_TEXTURE2D_LOD(_PoshtRoof, sampler_LinearClamp, uv, 0).r;
}
// 1 — луч уходит в небо, 0 — упирается в крышу или дом
float PoshtSkyOpen(float3 w, float3 r)
{
    if (_PoshtRoofParams.z < 0.5) return length(w.xz) > 37 || w.y > 28 ? 1 : 0;
    if (RoofAt(w.xz) > w.y + 1.2) return 0;                          // сама вода под навесом или в зале
    float open = 1, t = 1.5;
    [loop] for (int k = 0; k < 9; k++, t *= 1.75)
    {
        float3 p = w + r * t;
        open = min(open, saturate(1 - (RoofAt(p.xz) - p.y) / (0.3 + t * 0.03)));
    }
    return open;
}

// probe — запечённая проба с поправкой на ночь
half3 PoshtWaterReflection(float3 w, float3 r, half3 probe, float2 px)
{
    r.y = max(r.y, 0.004); r = normalize(r);
    half3 env = probe;
    if (_PoshtSkyOn > 0.5)
    {
        float open = PoshtSkyOpen(w, r);
        if (open > 0.01) env = lerp(probe, PoshtSky(r, PoshtSkyNow(), false), open);
    }
    if (_PoshtWaterDepth > 0.5) { half4 s = PoshtSsr(w + float3(0, 0.01, 0), r, px); env = lerp(env, s.rgb, s.a); }
    return env;
}
#endif
