// Струи фонтана: трубки и завесы, по которым бежит вытянутый шум. К концу струя рвётся на капли, по краям прозрачна (френель наоборот).
// Свет — солнце на просвет и рассеянный, ночью подхватывает цвет неба. uv: x — вокруг, y — вдоль 0..1, z — длина в метрах, w — «разорванность».
Shader "Posht/WaterJet"
{
    Properties
    {
        _Noise ("Шум", 2D) = "gray" {}
        _Color ("Цвет воды", Color) = (0.86, 0.95, 1.0, 0.85)
        _Speed ("Скорость, м/с", Float) = 2.6
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off
        Cull Off
        Pass
        {
            Name "Jet"
            Tags { "LightMode" = "UniversalForward" }
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_Noise); SAMPLER(sampler_Noise);
            CBUFFER_START(UnityPerMaterial)
                float4 _Noise_ST;
                half4 _Color;
                float _Speed;
            CBUFFER_END
            struct A { float4 pos : POSITION; float3 n : NORMAL; float4 uv : TEXCOORD0; };
            struct V { float4 pos : SV_POSITION; float4 uv : TEXCOORD0; float3 w : TEXCOORD1; float3 n : TEXCOORD2; float fog : TEXCOORD3; };

            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                float t = _Time.y;
                w.xz += (float2(sin(t * 5.1 + i.uv.y * 9), cos(t * 4.3 + i.uv.y * 7)) * 0.018) * i.uv.y;    // струю качает
                o.w = w; o.uv = i.uv; o.n = TransformObjectToWorldNormal(i.n);
                o.pos = TransformWorldToHClip(w); o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }

            half4 frag(V i) : SV_Target
            {
                float run = i.uv.y * i.uv.z - _Time.y * _Speed;
                half a = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, float2(i.uv.x * 0.9, run * 0.22)).g;
                half b = SAMPLE_TEXTURE2D(_Noise, sampler_Noise, float2(i.uv.x * 2.3 + 0.4, run * 0.55)).b;
                half s = a * 0.55 + b * 0.45;
                half torn = lerp(0.30, 0.56, saturate(i.uv.w));
                half body = smoothstep(torn, torn + 0.16, s);
                float3 Vd = normalize(_WorldSpaceCameraPos - i.w);
                half edge = saturate(abs(dot(normalize(i.n), Vd)));
                half alpha = _Color.a * body * smoothstep(0.0, 0.55, edge) * smoothstep(0.0, 0.04, i.uv.y) * (1 - smoothstep(0.93, 1.0, i.uv.y));
                Light sun = GetMainLight();
                half through = pow(saturate(dot(-Vd, sun.direction) * 0.5 + 0.5), 4);              // против солнца вода светится
                half glint = smoothstep(0.62, 0.80, b);
                half3 col = _Color.rgb * (SampleSH(float3(0, 1, 0)) * 1.05 + sun.color * (0.30 + 0.75 * through)) + sun.color * glint * 0.55;
                return half4(MixFog(col, i.fog), saturate(alpha));
            }
            ENDHLSL
        }
    }
    Fallback Off
}
