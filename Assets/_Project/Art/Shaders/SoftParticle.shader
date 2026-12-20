// Частицы атмосферы: пар над казанами и самсой, дым мангала и тандыра (обычное смешивание),
// пылинки в солнечном свете (сложение, ярче против солнца). Цвет — цвет частицы × текстура × солнце/небо.
Shader "Posht/SoftParticle"
{
    Properties
    {
        _MainTex ("Текстура", 2D) = "white" {}
        [Enum(UnityEngine.Rendering.BlendMode)] _SrcBlend ("Src", Float) = 5
        [Enum(UnityEngine.Rendering.BlendMode)] _DstBlend ("Dst", Float) = 10
        _SunBoost ("Ярче против солнца", Float) = 0
        _Lit ("Освещённость солнцем", Range(0, 1)) = 0.6
        _Gain ("Яркость (HallLighting по времени суток)", Float) = 1
        _Tint ("Оттенок", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend [_SrcBlend] [_DstBlend]
        ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial) float4 _MainTex_ST; half _SunBoost, _Lit; half _SrcBlend, _DstBlend; half _Gain; half4 _Tint; CBUFFER_END
            float4 _PoshtSunDir, _PoshtSunColor, _PoshtHorizon;
            struct A { float4 pos : POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; float fog : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.uv = i.uv;
                float3 vd = normalize(w - _WorldSpaceCameraPos);
                half toward = pow(saturate(dot(vd, normalize(_PoshtSunDir.xyz))), 4);
                half3 light = lerp(_PoshtHorizon.rgb * 0.9 + 0.1, _PoshtSunColor.rgb * 0.75 + _PoshtHorizon.rgb * 0.35, _Lit);
                o.col = i.col;
                o.col.rgb *= light * (1 + toward * _SunBoost) * _Tint.rgb * _Gain;
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 t = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv);
                half4 c = t * i.col;
                half f = ComputeFogIntensity(i.fog);
                // сложение (пыль): гасим в дымке яркостью, смешивание (дым): прозрачностью
                if (_DstBlend < 1.5) c.rgb *= c.a * f; else c.a *= f;
                return c;
            }
            ENDHLSL
        }
    }
}
