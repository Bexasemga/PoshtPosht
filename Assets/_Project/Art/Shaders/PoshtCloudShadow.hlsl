// Тень облаков для шейдеров, которые берут солнце без «печенья» URP (снег, трава, вода, брезент). Карту рисует CloudSky.
#ifndef POSHT_CLOUD_SHADOW_INCLUDED
#define POSHT_CLOUD_SHADOW_INCLUDED
TEXTURE2D(_PoshtCloudShadow); SAMPLER(sampler_PoshtCloudShadow);
float4 _PoshtCloudShadowX, _PoshtCloudShadowY;   // мир -> uv
float _PoshtCloudShadowOn;
half PoshtCloudShadow(float3 w)
{
    float2 uv = float2(dot(_PoshtCloudShadowX.xyz, w) + _PoshtCloudShadowX.w, dot(_PoshtCloudShadowY.xyz, w) + _PoshtCloudShadowY.w);
    return lerp(1.0h, SAMPLE_TEXTURE2D_LOD(_PoshtCloudShadow, sampler_PoshtCloudShadow, uv, 0).r, (half)_PoshtCloudShadowOn);
}
#endif
