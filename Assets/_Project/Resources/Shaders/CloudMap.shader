// Рисует облака не на экран, а в карты (CloudSky): 0 — слой объёмного шума (один раз при запуске), 1 — карта облаков всего неба, 2 — тень облаков на земле, 3 — свет молнии внутри туч.
// Карта неба хранит не цвет, а свет: R — солнечный, G — рассеянный, B — расстояние (дымка), A — непрозрачность. Красит их Posht/SkyClouds.
Shader "Hidden/Posht/CloudMap"
{
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" }
        ZTest Always ZWrite Off Cull Off Blend Off

        HLSLINCLUDE
        #pragma target 3.5
        #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
        #include "Assets/_Project/Art/Shaders/PoshtClouds.hlsl"

        float4 vert(uint id : SV_VertexID) : SV_POSITION { return GetFullScreenTriangleVertexPosition(id); }
        ENDHLSL

        Pass
        {
            Name "Noise"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _CloudSlice;   // x — глубина слоя 0..1, y — размер карты

            float3 H3(int3 c, int per, uint seed)
            {
                uint3 v = uint3(((c % per) + per) % per) + uint3(seed, seed * 7u, seed * 13u);
                v = v * 1664525u + 1013904223u;
                v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
                v ^= v >> 16u;
                v.x += v.y * v.z; v.y += v.z * v.x; v.z += v.x * v.y;
                return float3(v & 0xffffu) / 65535.0;
            }
            float G(int3 c, int per, uint s, float3 f) { return dot(normalize(H3(c, per, s) * 2.0 - 1.0 + 1e-4), f); }
            float Perlin(float3 p, int per, uint s)
            {
                p *= per; int3 i = int3(floor(p)); float3 f = p - i, u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);
                float4 a = float4(G(i, per, s, f), G(i + int3(1, 0, 0), per, s, f - float3(1, 0, 0)), G(i + int3(0, 1, 0), per, s, f - float3(0, 1, 0)), G(i + int3(1, 1, 0), per, s, f - float3(1, 1, 0)));
                float4 b = float4(G(i + int3(0, 0, 1), per, s, f - float3(0, 0, 1)), G(i + int3(1, 0, 1), per, s, f - float3(1, 0, 1)), G(i + int3(0, 1, 1), per, s, f - float3(0, 1, 1)), G(i + int3(1, 1, 1), per, s, f - float3(1, 1, 1)));
                float4 z = lerp(a, b, u.z); float2 y = lerp(z.xy, z.zw, u.y);
                return lerp(y.x, y.y, u.x);
            }
            float PFbm(float3 p, int per, int oct, uint s)
            {
                float r = 0, a = 1, n = 0;
                for (int k = 0; k < oct; k++) { r += Perlin(p, per, s + (uint)k * 31u) * a; n += a; a *= 0.5; per *= 2; }
                return saturate(0.5 + r / n * 1.05);
            }
            float Worley(float3 p, int per, uint s)
            {
                p *= per; int3 i = int3(floor(p)); float3 f = p - i; float m = 1.0;
                for (int z = -1; z <= 1; z++) for (int y = -1; y <= 1; y++) for (int x = -1; x <= 1; x++)
                {
                    int3 o = int3(x, y, z); float3 q = float3(o) + H3(i + o, per, s) - f;
                    m = min(m, dot(q, q));
                }
                return 1.0 - sqrt(m);
            }
            float WFbm(float3 p, int per, uint s) { return saturate(Worley(p, per, s) * 0.625 + Worley(p, per * 2, s + 5u) * 0.25 + Worley(p, per * 4, s + 9u) * 0.125); }

            float4 frag(float4 sp : SV_POSITION) : SV_Target
            {
                float3 p = float3(sp.xy / _CloudSlice.y, _CloudSlice.x);
                float w = WFbm(p, 4, 11u), pf = PFbm(p, 4, 5, 3u);
                float billow = saturate((pf - (w - 1.0) * 0.45) / (1.0 - (w - 1.0) * 0.45));
                billow = saturate((lerp(billow, w, 0.45) - 0.28) * 1.75);
                float place = saturate((PFbm(p, 3, 4, 71u) - 0.5) * 1.9 + 0.5);
                return float4(billow, WFbm(p, 6, 23u), WFbm(p, 12, 37u), place);
            }
            ENDHLSL
        }

        Pass
        {
            Name "Sky"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _CloudMapSize;    // x — размер, y — сдвиг шума шага
            float4 _CloudSunDir;

            float SunDepth(float3 p, float3 L)
            {
                float tau = 0, s = 14.0, at = 0;
                for (int k = 0; k < 6; k++) { at += s; tau += CloudDensity(p + L * (at - s * 0.4), k < 2) * s; s *= 1.55; }
                return tau * _PoshtCloudSky.z;
            }

            float4 frag(float4 sp : SV_POSITION) : SV_Target
            {
                float3 d = CloudDecode(sp.xy / _CloudMapSize.x);
                float lo = _PoshtCloudLayer.x - _PoshtCloudEye.y;
                float t0 = CloudHit(d, lo), t1 = min(CloudHit(d, lo + _PoshtCloudLayer.y), 11000.0);
                int n = (int)(_PoshtCloudSky.w * lerp(1.7, 1.0, saturate(d.y * 2.0)));
                float ds = (t1 - t0) / (n * 1.9), big = ds * 3.0;      // по пустоте — крупно, внутри облака — мелко
                float ign = frac(52.9829189 * frac(dot(floor(sp.xy), float2(0.06711056, 0.00583715))) + _CloudMapSize.y);
                float3 L = normalize(float3(_CloudSunDir.x, max(_CloudSunDir.y, 0.10), _CloudSunDir.z));
                float T = 1, sun = 0, amb = 0, dist = 0, t = t0 + ds * ign;
                int inside = 0;
                for (int k = 0; k < 190 && t < t1 && T > 0.015; k++, t += ds)
                {
                    float3 p = _PoshtCloudEye.xyz + d * t;
                    if (inside == 0)
                    {
                        if (CloudDensity(p, false) <= 0.0) { t += big - ds; continue; }
                        inside = 6; t = max(t - big, t0) ; continue;
                    }
                    float den = CloudDensity(p, true);
                    if (den <= 0.001) { inside--; continue; }
                    inside = 6;
                    den = saturate(den * 1.7);                                                // край плотный, а не ватный
                    float dT = exp(-den * _PoshtCloudSky.z * ds), w = T * (1.0 - dT), h = saturate(CloudHeight(p));
                    float tau = SunDepth(p, L);
                    // свет, рассеянный много раз, проходит глубже прямого
                    float s = 0.62 * exp(-tau) + 0.28 * exp(-tau * 0.28) + 0.10 * exp(-tau * 0.07);
                    s *= lerp(1.0, 1.0 - exp(-den * 7.0 - 0.35), 0.45);                       // тонкие края темнее ядра — видны складки
                    sun += w * s;
                    amb += w * lerp(0.42, 1.0, saturate(h * 1.9)) * lerp(1.0, 0.72, saturate(den * 1.3));
                    dist += w * t;
                    T *= dT;
                }
                float a = 1.0 - T;
                float fade = smoothstep(0.0, 0.045, d.y);
                return float4(sun, amb, dist / 11000.0, a) * fade;
            }
            ENDHLSL
        }

        Pass
        {
            Name "Shadow"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _CloudShadowO, _CloudShadowR, _CloudShadowU, _CloudShadowL;   // центр (w — размер карты), оси со сторонами окна, направление на свет (w — сила)

            float4 frag(float4 sp : SV_POSITION) : SV_Target
            {
                float2 q = sp.xy / _CloudShadowO.w - 0.5;
                float3 P = _CloudShadowO.xyz + _CloudShadowR.xyz * q.x + _CloudShadowU.xyz * q.y, L = _CloudShadowL.xyz;
                float t0 = (_PoshtCloudLayer.x - P.y) / L.y;
                float2 r = P.xz + L.xz * t0 - _PoshtCloudEye.xz;
                t0 -= dot(r, r) / (2.0 * _PoshtCloudLayer.w) / L.y;
                float ds = min(_PoshtCloudLayer.y / L.y, 1600.0) / 12.0, tau = 0;
                for (int k = 0; k < 12; k++) tau += CloudDensity(P + L * (t0 + ds * (k + 0.5)), false);
                float T = exp(-tau * ds * _PoshtCloudSky.z * 0.55);
                float edge = 1.0 - smoothstep(0.40, 0.495, max(abs(q.x), abs(q.y)));
                return lerp(1.0, T, _CloudShadowL.w * edge).xxxx;
            }
            ENDHLSL
        }

        // Молния: два точечных разряда внутри туч. Луч идёт сквозь облако, как в карте неба, но свет в каждой точке — от разряда:
        // слабеет с расстоянием и гаснет в толще, поэтому на небе проступают складки, а не ровное пятно.
        Pass
        {
            Name "Bolt"
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            float4 _CloudBoltA, _CloudBoltB;   // xyz — разряд, w — размер карты / радиус света, м

            float Glow(float3 p, float3 b, float R)
            {
                float3 v = b - p; float r = length(v), tau = 0;
                [loop] for (int k = 0; k < 3; k++) tau += CloudDensity(p + v * ((k + 0.5) / 3.0), false);
                tau *= min(r, 420.0) / 3.0 * _PoshtCloudSky.z;
                return (0.70 * exp(-tau * 0.40) + 0.30 * exp(-tau * 0.09)) / (1.0 + r * r / (R * R)) * exp(-r / (R * 5.0));
            }

            float4 frag(float4 sp : SV_POSITION) : SV_Target
            {
                float3 d = CloudDecode(sp.xy / _CloudBoltA.w);
                float lo = _PoshtCloudLayer.x - _PoshtCloudEye.y, R = _CloudBoltB.w;
                float t0 = CloudHit(d, lo), t1 = min(CloudHit(d, lo + _PoshtCloudLayer.y), 7000.0);
                float ds = (t1 - t0) / 40.0, T = 1;
                float t = t0 + ds * frac(52.9829189 * frac(dot(floor(sp.xy), float2(0.06711056, 0.00583715))));
                float2 sum = 0;
                [loop] for (int k = 0; k < 40 && T > 0.02; k++, t += ds)
                {
                    float3 p = _PoshtCloudEye.xyz + d * t;
                    float den = CloudDensity(p, true);
                    if (den <= 0.001) continue;
                    den = saturate(den * 1.7);
                    float dT = exp(-den * _PoshtCloudSky.z * ds), w = T * (1.0 - dT);
                    sum += w * float2(Glow(p, _CloudBoltA.xyz, R), Glow(p, _CloudBoltB.xyz, R));
                    T *= dT;
                }
                return float4(sum * smoothstep(0.0, 0.03, d.y), 0, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
