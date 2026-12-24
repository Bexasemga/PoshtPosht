// Летящая мелочь: снежинки, опавшие листья, лепестки урюка. Атлас 2×2 (T_Flakes рисует FallField). Свет — солнце с тенью плюс небо,
// лист просвечивает против солнца. Мягко гаснет у самой камеры.
Shader "Posht/Flake"
{
    Properties { [NoScaleOffset] _MainTex ("Атлас", 2D) = "white" {} _Through ("Просвет", Range(0,2)) = 0.8 }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "IgnoreProjector" = "True" }
        Blend SrcAlpha OneMinusSrcAlpha
        ZWrite Off Cull Off
        Pass
        {
            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE
            #pragma multi_compile_fog
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            TEXTURE2D(_MainTex); SAMPLER(sampler_MainTex);
            CBUFFER_START(UnityPerMaterial) half _Through; CBUFFER_END
            float4 _PoshtHorizon;
            struct A { float4 pos : POSITION; float3 n : NORMAL; float2 uv : TEXCOORD0; half4 col : COLOR; };
            struct V { float4 pos : SV_POSITION; float2 uv : TEXCOORD0; half4 col : COLOR; float fog : TEXCOORD1; };
            V vert(A i)
            {
                V o;
                float3 w = TransformObjectToWorld(i.pos.xyz);
                o.pos = TransformWorldToHClip(w);
                o.uv = i.uv;
                Light sun = GetMainLight(TransformWorldToShadowCoord(w));
                float3 v = normalize(w - _WorldSpaceCameraPos);
                half nl = abs(dot(normalize(i.n), sun.direction));
                half back = pow(saturate(dot(v, sun.direction)), 4) * _Through;
                half3 light = sun.color * sun.shadowAttenuation * (0.35 + 0.55 * nl + back) + SampleSH(half3(0, 1, 0)) + _PoshtHorizon.rgb * 0.12;
                o.col = half4(i.col.rgb * light, i.col.a * smoothstep(0.25, 0.9, distance(w, _WorldSpaceCameraPos)));
                o.fog = ComputeFogFactor(o.pos.z);
                return o;
            }
            half4 frag(V i) : SV_Target
            {
                half4 c = SAMPLE_TEXTURE2D(_MainTex, sampler_MainTex, i.uv) * i.col;
                c.rgb = MixFog(c.rgb, i.fog);
                return c;
            }
            ENDHLSL
        }
    }
}
