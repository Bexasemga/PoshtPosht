// Свет под куполом Чорсу: световые окна свода (_Mode 0) и мягкие лучи из них (_Mode 1, аддитивно).
// Днём светятся небом, ночью гаснут (_PoshtNight ставит DayCycle). Без текстур, без теней — дёшево и на телефоне.
Shader "Posht/Skylight"
{
    Properties
    {
        [HDR] _Color("Цвет", Color) = (1.6, 1.65, 1.7, 1)
        _Mode("Режим (0 окно, 1 луч)", Float) = 0
        [Enum(UnityEngine.Rendering.BlendMode)] _Src("Src", Float) = 1
        [Enum(UnityEngine.Rendering.BlendMode)] _Dst("Dst", Float) = 0
        _ZWrite("ZWrite", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Opaque" "RenderPipeline" = "UniversalPipeline" "Queue" = "Geometry" }
        Pass
        {
            Name "Skylight"
            Tags { "LightMode" = "UniversalForward" }
            Blend [_Src] [_Dst]
            ZWrite [_ZWrite]
            Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _Color;
                float _Mode, _Src, _Dst, _ZWrite;
            CBUFFER_END
            float _PoshtNight;
            float4 _PoshtSunColor;

            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V { float4 pos : SV_POSITION; float3 n : TEXCOORD0; float3 vd : TEXCOORD1; float2 uv : TEXCOORD2; float fog : TEXCOORD3; };

            V Vert(A i)
            {
                UNITY_SETUP_INSTANCE_ID(i);
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.n = TransformObjectToWorldNormal(i.n);
                o.vd = GetWorldSpaceViewDir(w);
                o.uv = i.uv;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 Frag(V i) : SV_Target
            {
                float day = 1 - saturate(_PoshtNight);
                // тёплый оттенок солнца в окнах и лучах (вечером — золотистые)
                float3 sun = _PoshtSunColor.rgb / max(max(_PoshtSunColor.r, _PoshtSunColor.g), max(_PoshtSunColor.b, 1e-3));
                float3 tint = lerp(float3(1, 1, 1), sun, 0.35);
                if (_Mode < 0.5)
                {
                    // окно: ярче в центре (uv.x — 0 в центре, 1 на кромке), ночью — тёмно-синее
                    float3 c = _Color.rgb * tint * lerp(1.0, 0.75, i.uv.x * i.uv.x);
                    c = lerp(float3(0.02, 0.03, 0.06), c, day);
                    c = MixFog(c, i.fog);
                    return half4(c, 1);
                }
                // луч: виден по оси (кромка конуса тает), гаснет к низу, тает у самого окна
                float3 n = normalize(i.n), vd = normalize(i.vd);
                float e = abs(dot(n, vd));
                e *= e;
                float along = i.uv.y;  // 0 — у окна, 1 — внизу
                float fall = (1 - along) * (1 - along) * smoothstep(0.0, 0.12, along);
                float a = e * fall * _Color.a * day;
                float3 c = _Color.rgb * tint * a;
                c = MixFogColor(c, float3(0, 0, 0), i.fog);
                return half4(c, 1);
            }
            ENDHLSL
        }
    }
}
