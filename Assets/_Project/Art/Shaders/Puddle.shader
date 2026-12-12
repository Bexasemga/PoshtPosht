// Лужа / мокрый асфальт: тёмная гладкая вода, отражение неба и рынка (запечённая проба), френель,
// бегущая рябь, блик солнца. Края мягкие (тёмное мокрое пятно вокруг). Профиль: _PoshtPuddleQuality (0 — без ряби).
Shader "Posht/Puddle"
{
    Properties
    {
        _Noise ("Шум ряби", 2D) = "gray" {}
        _Wet ("Мокрый край", Color) = (0.16, 0.15, 0.14, 0.55)
        _Water ("Вода", Color) = (0.05, 0.06, 0.07, 1)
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
            CBUFFER_START(UnityPerMaterial) float4 _Noise_ST; half4 _Wet, _Water; CBUFFER_END
            float4 _PoshtSunDir, _PoshtSunColor;
            float _PoshtPuddleQuality;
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
                float r = length(i.uv * 2 - 1);
                // неровный край лужи из шума
                half edgeN = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, i.w.xz * 0.35).r;
                float water = smoothstep(0.78, 0.68, r + (edgeN - 0.5) * 0.35);
                float wet = smoothstep(1.0, 0.75, r + (edgeN - 0.5) * 0.25);

                float t = _Time.y;
                float2 n = 0;
                if (_PoshtPuddleQuality > 0.5)
                {
                    n.x = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, i.w.xz * 1.7 + float2(t * 0.05, t * 0.03)).g - 0.5;
                    n.y = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, i.w.xz * 1.9 - float2(t * 0.04, -t * 0.05)).b - 0.5;
                }
                float3 N = normalize(float3(n.x * 0.12, 1, n.y * 0.12));
                float3 Vd = normalize(_WorldSpaceCameraPos - i.w);
                float3 R = reflect(-Vd, N);
                half3 env = GlossyEnvironmentReflection(R, i.w, 0.02h, 1.0h);
                float fres = 0.04 + 0.96 * pow(1 - saturate(dot(N, Vd)), 5);
                float3 s = normalize(_PoshtSunDir.xyz);
                half spec = pow(saturate(dot(R, s)), 600) * 12;
                half3 wc = _Water.rgb * (1 - fres) + env * fres * 1.15 + _PoshtSunColor.rgb * spec;
                half3 col = lerp(_Wet.rgb, wc, water);
                half a = max(water, wet * _Wet.a);
                col = MixFog(col, i.fog);
                return half4(col, a);
            }
            ENDHLSL
        }
    }
}
