// Лужа / мокрый асфальт: тёмная гладкая вода, отражение настоящего неба с облаками и того, что на экране (PoshtReflect.hlsl), френель,
// бегущая рябь, блик солнца. Края мягкие (тёмное мокрое пятно вокруг). Профиль: _PoshtPuddleQuality (0 — без ряби).
// HIGH/ULTRA (_PoshtWaterDepth = 1, есть буферы глубины и цвета): короткий экранный трассинг — в луже видны
// купол, дома и люди; вне экрана — запечённая проба.
Shader "Posht/Puddle"
{
    Properties
    {
        _Noise ("Шум ряби", 2D) = "gray" {}
        _Wet ("Мокрый край", Color) = (0.13, 0.11, 0.09, 0.6)
        _Water ("Вода", Color) = (0.03, 0.04, 0.05, 1)
        _Clear ("Прозрачность: 0 — тёмная вода, 1 — тонкий слой, видна плитка", Range(0, 1)) = 0
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-60" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Offset -1, -1
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial) float4 _Noise_ST; half4 _Wet, _Water; half _Clear; CBUFFER_END
            float _PoshtPuddleQuality, _PoshtWet, _PoshtRain;
            #define POSHT_SKY_NOISE _Noise
            #include "PoshtReflect.hlsl"
            #include "PoshtCloudShadow.hlsl"
            #include "PoshtSeason.hlsl"
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; float3 w : TEXCOORD1; float fog : TEXCOORD2; };
            V vert(A i)
            {
                V o;
                o.w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(o.w);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                // после дождя лужи разливаются шире (_PoshtWet 0..1)
                float r = length(i.uv * 2 - 1) / (0.8 + 0.35 * _PoshtWet);
                // неровный край лужи из шума
                half edgeN = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, i.w.xz * 0.35).r;
                float water = smoothstep(0.78, 0.68, r + (edgeN - 0.5) * 0.35);
                float wet = smoothstep(1.0, 0.75, r + (edgeN - 0.5) * 0.25);

                float t = _Time.y;
                float2 n = 0;
                if (_PoshtPuddleQuality > 0.5)
                {
                    n.x = SAMPLE_TEXTURE2D_BIAS(_Noise, sampler_Noise, i.w.xz * 0.9 + float2(t * 0.03, t * 0.02), 2.5).g - 0.5;
                    n.y = SAMPLE_TEXTURE2D_BIAS(_Noise, sampler_Noise, i.w.xz * 1.1 - float2(t * 0.025, -t * 0.03), 2.5).b - 0.5;
                }
                n *= 0.30 + 0.5 * saturate(_PoshtRain) + 0.25 * saturate(_PoshtWind.y);            // в тишину — зеркало, порыв и дождь его рябят
                // капли дождя: расходящиеся круги в случайных ячейках
                if (_PoshtRain > 0.01 && _PoshtPuddleQuality > 0.5)
                {
                    float2 g = i.w.xz * 3.0;
                    float2 c = floor(g), f = frac(g) - 0.5;
                    float rnd = frac(sin(dot(c, float2(12.9898, 78.233))) * 43758.5453);
                    float ph = frac(t * 1.3 + rnd);
                    float2 dv = f - (float2(rnd, frac(rnd * 7.13)) - 0.5) * 0.5;
                    float d = length(dv);
                    float ring = sin((d - ph * 0.45) * 70) * saturate(1 - abs(d - ph * 0.45) * 14) * (1 - ph) * _PoshtRain;
                    n += normalize(dv + 1e-4) * ring * 2.5;
                }
                float3 N = normalize(float3(n.x * 0.12, 1, n.y * 0.12));
                float3 Vd = normalize(_WorldSpaceCameraPos - i.w);
                float3 R = reflect(-Vd, N);
                // пробы отражений запечены днём: ночью небо в луже не должно светиться белым пятном
                half3 env = GlossyEnvironmentReflection(R, i.w, 0.02h, 1.0h) * lerp(1.0, 0.16, saturate(_PoshtNight));
                if (water > 0.01) env = PoshtWaterReflection(i.w, R, env, i.pos.xy);
                // вода — почти зеркало: френель с подъёмом, чтобы отражение читалось и сверху
                float fres = 0.18 + 0.82 * pow(1 - saturate(dot(N, Vd)), 4);
                float3 s = normalize(_PoshtSunDir.xyz);
                half spec = pow(saturate(dot(R, s)), 600) * 12 * PoshtCloudShadow(i.w);
                half3 wc = _Water.rgb * (1 - fres) + env * fres * 0.95 + _PoshtSunColor.rgb * spec;
                half3 col = lerp(_Wet.rgb, wc, water);
                half a = max(water, wet * _Wet.a) * (0.7 + 0.3 * _PoshtWet);
                // тонкий слой воды на плитке: отражение в полную силу, а пол под ним виден — чуть темнее сухого
                half3 mirror = env * fres * 0.95 + _PoshtSunColor.rgb * spec;
                half ca = saturate(fres * 0.9 + 0.3);
                half3 cc = (mirror + _Water.rgb * 0.3) / ca;
                col = lerp(col, lerp(_Wet.rgb, cc, water), _Clear);
                a = lerp(a, lerp(wet * _Wet.a, ca, water), _Clear);
                // мороз: лужа застыла — мутный лёд с белыми прожилками и трещинами, отражение размыто; в оттепель снова вода
                float ice = saturate(_PoshtSeason.w * 1.3 - 0.2) * (1 - _PoshtThaw.x) * water;
                if (ice > 0.01)
                {
                    half n1 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, i.w.xz * 0.9).r, n2 = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, i.w.xz * 3.1 + n1 * 0.4).g;
                    half crack = 1 - smoothstep(0.0, 0.035, abs(n2 - 0.5)) ;
                    half3 blur = GlossyEnvironmentReflection(reflect(-Vd, float3(0, 1, 0)), i.w, 0.32h, 1.0h) * lerp(1.0, 0.16, saturate(_PoshtNight));
                    half3 body = lerp(half3(0.20, 0.25, 0.29), half3(0.56, 0.63, 0.70), saturate(n1 * 0.8 + crack * 0.45)) * (blur * 0.6 + 0.12);
                    half3 frozen = body + blur * (0.1 + 0.6 * fres) + _PoshtSunColor.rgb * pow(saturate(dot(reflect(-Vd, float3(0, 1, 0)), s)), 90) * 0.7;
                    col = lerp(col, frozen, ice); a = lerp(a, 0.9 * water, ice);
                }
                a *= 1 - _PoshtCover.x * 0.75 * smoothstep(0.42, 0.66, edgeN + 0.12);                       // зимой лужи под снегом, открыты лишь проталины
                col = MixFog(col, i.fog);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
