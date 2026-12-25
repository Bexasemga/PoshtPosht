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

            TEXTURE2D(_CloudNoise); SAMPLER(sampler_CloudNoise);
            CBUFFER_START(UnityPerMaterial)
                float4 _CloudNoise_ST;
                half4 _Zenith, _Horizon, _Ground, _SunColorM, _CloudLit, _CloudShade;
                float4 _SunDirM;
                half _Cover, _Exposure;
            CBUFFER_END

            float _PoshtSkyOn;   // 0 — цвета берём из материала
            #define POSHT_SKY_NOISE _CloudNoise
            #include "PoshtSky.hlsl"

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

            half4 frag(V i) : SV_Target
            {
                bool g = _PoshtSkyOn > 0.5;
                PoshtSkyIn k = PoshtSkyNow();
                if (!g)
                {
                    k.sunDir = normalize(_SunDirM.xyz); k.sunCol = _SunColorM.rgb; k.zen = _Zenith.rgb; k.hor = _Horizon.rgb; k.gnd = _Ground.rgb;
                    k.lit = _CloudLit.rgb; k.shade = _CloudShade.rgb; k.cover = _Cover; k.night = 0; k.t = _Time.y;
                }
                float3 d = normalize(i.dir);
                half3 sky = PoshtSky(d, k, true);
                float up = d.y;
                if (_PoshtCloudMix.y < 0.5 && up > 0.0)      // плоские облака: проекция на купол, два слоя шума, подсветка со стороны солнца
                {
                    float mu = dot(d, k.sunDir);
                    float2 off = g ? _PoshtCloud.xy : float2(k.t * 0.004, k.t * 0.0015);
                    float2 uv = d.xz / (up + 0.12) * 0.55;
                    half den = Density(uv, off, k.cover);
                    float2 toSun = normalize(k.sunDir.xz + 1e-4) * 0.06;
                    half den2 = Density(uv + toSun, off, k.cover);
                    half self = saturate(1.0 - (den2 - den) * 2.2 - den * 0.35);   // тень внутри облака
                    half3 cc = lerp(k.shade, k.lit, self);
                    half silver = pow(saturate(mu), 12.0) * (1.0 - den) * 2.0;       // серебряная кайма у солнца
                    cc += k.sunCol * silver * 0.5;
                    half fade = smoothstep(0.0, 0.22, up);                              // у горизонта облака тают в дымке
                    half a = den * fade;
                    sky = lerp(sky, cc, a * 0.92);
                    sky = lerp(sky, k.hor, (1.0 - fade) * den * 0.3);
                }
                return half4(sky * _Exposure, 1);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
