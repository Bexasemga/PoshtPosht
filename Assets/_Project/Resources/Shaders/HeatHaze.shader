Shader "Posht/HeatHaze"
{
    // Марево: прямоугольник над мангалом/тандыром/асфальтом, внутри него картинка позади дрожит (сдвиг непрозрачной сцены шумом).
    Properties { _Strength("Сила", Range(0, 0.03)) = 0.008 _Speed("Скорость", Float) = 1.1 _Scale("Масштаб", Float) = 5 }
    SubShader
    {
        Tags { "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent-20" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off Cull Off
            HLSLPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareOpaqueTexture.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/DeclareDepthTexture.hlsl"
            CBUFFER_START(UnityPerMaterial) float _Strength, _Speed, _Scale; CBUFFER_END
            struct A { float4 p : POSITION; float2 uv : TEXCOORD0; };
            struct V { float4 p : SV_POSITION; float2 uv : TEXCOORD0; float eye : TEXCOORD1; float seed : TEXCOORD2; };
            V Vert(A i)
            {
                V o; float3 w = TransformObjectToWorld(i.p.xyz);
                o.p = TransformWorldToHClip(w); o.uv = i.uv; o.eye = -TransformWorldToView(w).z;
                o.seed = dot(TransformObjectToWorld(float3(0, 0, 0)).xz, float2(0.37, 0.71));
                return o;
            }
            float H(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float N(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(H(i), H(i + float2(1, 0)), f.x), lerp(H(i + float2(0, 1)), H(i + 1), f.x), f.y);
            }
            half4 Frag(V i) : SV_Target
            {
                float t = _Time.y * _Speed + i.seed;
                float2 q = float2(i.uv.x * _Scale, i.uv.y * _Scale - t * 1.6);
                float2 n = float2(N(q) + 0.5 * N(q * 2.3 + 7), N(q + 31) + 0.5 * N(q * 2.1 + 19)) - 0.75;
                float edge = smoothstep(0, 0.3, i.uv.x) * smoothstep(1, 0.7, i.uv.x) * smoothstep(0, 0.12, i.uv.y) * smoothstep(1, 0.45, i.uv.y);
                float2 s = GetNormalizedScreenSpaceUV(i.p);
                float2 d = n * _Strength * edge * saturate(8.0 / max(i.eye, 1));
                // не тянуть в марево то, что стоит ближе него
                float z = LinearEyeDepth(SampleSceneDepth(s + d), _ZBufferParams);
                if (z < i.eye) d = 0;
                return half4(SampleSceneColor(s + d), edge);
            }
            ENDHLSL
        }
    }
}
