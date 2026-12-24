// Время года и ветер — общие глобалы шейдеров Posht. Ведут Graphics/Atmosphere/Seasons.cs и Wind.cs.
// Без них (редактор, старые сцены) всё по нулям: вид как раньше, ветер обычный.
#ifndef POSHT_SEASON_INCLUDED
#define POSHT_SEASON_INCLUDED
float4 _PoshtSeason;    // x — весна, y — лето, z — осень, w — зима (сумма 1; все нули — «как было»)
float4 _PoshtPhase;     // x — цветение, y — желтизна, z — голые ветки (0.5 — листопад), w — 1, когда природу ведёт YearCycle
float4 _PoshtThaw;      // x — снег тает
float4 _PoshtCover;     // x — снег, y — листья на земле, z — лепестки
float4 _PoshtWind;      // x — добавка к силе ветра (0 — обычный, −1 — штиль), y — порыв 0..1, zw — направление
float _PoshtNoLeaves;   // 1 — съёмка карты крыш без крон

float WindGain() { return 1 + _PoshtWind.x; }
// волна порыва бежит по миру: возвращает 0..1
float WindGust(float2 xz)
{
    float a = _Time.y * 0.9 - dot(xz, float2(0.055, 0.031));
    return saturate(0.5 + 0.5 * sin(a) + 0.35 * sin(a * 2.3 + 1.7)) * _PoshtWind.y;
}
float SeasonHash(float2 p) { p = frac(p * float2(123.34, 456.21)); p += dot(p, p + 45.32); return frac(p.x * p.y); }
float SeasonNoise3(float3 p)
{
    float3 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
    float2 s = float2(37.0, 17.0) * i.z, s1 = s + float2(37.0, 17.0);
    float2 a = i.xy;
    float z0 = lerp(lerp(SeasonHash(a + s), SeasonHash(a + float2(1, 0) + s), f.x), lerp(SeasonHash(a + float2(0, 1) + s), SeasonHash(a + 1 + s), f.x), f.y);
    float z1 = lerp(lerp(SeasonHash(a + s1), SeasonHash(a + float2(1, 0) + s1), f.x), lerp(SeasonHash(a + float2(0, 1) + s1), SeasonHash(a + 1 + s1), f.x), f.y);
    return lerp(z0, z1, f.z);
}
#endif
