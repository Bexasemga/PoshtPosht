// Стилизованная вода (арыки, фонтанчики): мягкие волны вершинами, бегущая рябь из шума, френель,
// отражение неба с облаками и всего, что на экране (PoshtReflect.hlsl), блик солнца (гаснет в тени), оттенок по глубине и пена у берега.
// Глубину по буферу глубины считаем только когда он есть (_PoshtWaterDepth = 1: HIGH/ULTRA), иначе — постоянная мелкая вода.
// Дождь (_PoshtRain) добавляет мелкую рябь. Шум — T_CloudNoise (бесшовный).
Shader "Posht/Water"
{
    Properties
    {
        _Noise ("Шум ряби", 2D) = "gray" {}
        _Shallow ("Мелко", Color) = (0.30, 0.70, 0.66, 1)
        _Deep ("Глубоко", Color) = (0.06, 0.30, 0.36, 1)
        _Foam ("Пена", Color) = (0.92, 0.96, 0.94, 1)
        _Flow ("Течение (xy, м/с)", Vector) = (0, 0.35, 0, 0)
        _DepthMeters ("Глубина без буфера, м", Float) = 0.14
        _WaveHeight ("Высота волны, м", Float) = 0.006
    }
    SubShader
    {
        Tags { "Queue" = "Transparent-50" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Pass
        {
            Name "Water"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _SHADOWS_SOFT _SHADOWS_SOFT_LOW _SHADOWS_SOFT_MEDIUM _SHADOWS_SOFT_HIGH
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "PoshtCloudShadow.hlsl"

            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                float4 _Noise_ST;
                half4 _Shallow, _Deep, _Foam;
                float4 _Flow;
                float _DepthMeters, _WaveHeight;
            CBUFFER_END
            float _PoshtRain;
            #define POSHT_SKY_NOISE _Noise
            #include "PoshtReflect.hlsl"

            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float3 w : TEXCOORD0; float4 scr : TEXCOORD1; float fog : TEXCOORD2; };

            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                float t = _Time.y;
                w.y += (sin(w.x * 3.1 + t * 1.7) + sin(w.z * 2.3 - t * 1.3)) * 0.5 * _WaveHeight;
                o.w = w;
                o.pos = TransformWorldToHClip(w);
                o.scr = ComputeScreenPos(o.pos);
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            float H(float2 p)
            {
                float t = _Time.y;
                float a = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p * 0.9 - _Flow.xy * t * 0.9).g;
                float b = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p * 1.7 + float2(t * 0.05, -t * 0.03) - _Flow.xy * t * 1.4).b;
                return a * 0.6 + b * 0.4;
            }

            half4 frag(V i) : SV_Target
            {
                // нормаль из высоты шума (три выборки)
                const float e = 0.03;
                float2 p = i.w.xz;
                float h0 = H(p), hx = H(p + float2(e, 0)), hz = H(p + float2(0, e));
                float3 Vd = _WorldSpaceCameraPos - i.w; float dist = length(Vd); Vd /= dist;
                // вдали волны мельче точки экрана: рябь гаснет, остаётся вытянутое отражение, а не серая каша
                float k = (0.24 + _PoshtRain * 0.9) * lerp(1.0, 0.25, saturate(dist / 40.0)) * lerp(0.3, 1.0, saturate(Vd.y * 2.0));
                float3 N = normalize(float3((h0 - hx) * k / e * 0.05, 1, (h0 - hz) * k / e * 0.05));

                float NdotV = saturate(dot(N, Vd));
                float fres = 0.10 + 0.90 * pow(1 - NdotV, 3.4);          // чуть зеркальнее настоящей: облака читаются и с мостика

                // глубина под водой: из буфера глубины (если есть) или постоянная
                float2 suv = i.scr.xy / i.scr.w;
                float depth = _DepthMeters;
                if (_PoshtWaterDepth > 0.5)
                {
                    float scene = LinearEyeDepth(SampleSceneDepth(suv), _ZBufferParams);
                    depth = max(0, scene - i.scr.w);
                }
                float deep = saturate(depth / 0.35);
                half3 body = lerp(_Shallow.rgb, _Deep.rgb, deep);

                // свет: солнце с тенью + рассеянный
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.w)); sun.color *= PoshtCloudShadow(i.w);
                half sh = sun.shadowAttenuation;
                half3 ambient = SampleSH(N);
                half3 lit = body * (ambient + sun.color * (0.35 + 0.65 * sh) * saturate(dot(N, sun.direction) * 0.5 + 0.5));

                float3 R = reflect(-Vd, N);
                half3 env = GlossyEnvironmentReflection(R, i.w, 0.04h, 1.0h);
                env = lerp(env, SampleSH(R) * 1.2, _PoshtNight);                      // пробы сняты днём: ночью отражается ночное небо
                env = PoshtWaterReflection(i.w, R, env, i.pos.xy);
                half3 col = lerp(lit, env, fres);

                // блик солнца: острый + мягкий ореол, только на свету
                float3 Hh = normalize(sun.direction + Vd);
                float nh = saturate(dot(N, Hh));
                half spec = (pow(nh, 900) * 9 + pow(nh, 90) * 0.35) * sh;
                col += sun.color * spec;

                // пена у берега (только с буфером глубины)
                if (_PoshtWaterDepth > 0.5)
                {
                    half foamN = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, p * 2.5 - _Flow.xy * _Time.y).r;
                    half foam = saturate(1 - depth / 0.04) * step(0.45, foamN + (1 - depth / 0.04) * 0.4);
                    col = lerp(col, _Foam.rgb * (ambient + sun.color * sh * 0.6), foam * 0.8);
                }

                half a = lerp(0.72 + deep * 0.2, 1, fres);
                col = MixFog(col, i.fog);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
    Fallback Off
}
