// Автомобильное стекло (25.12.2026): своего рассеянного света нет — обычный прозрачный Lit на солнце белёсый и из салона мутный.
// Снаружи: лёгкая зелёная тонировка, отражение неба и домов по Френелю, острый блик солнца. Изнутри стекло почти невидимо.
// Сторона определяется по модели: стекло — тонкая пластина, у внутренней грани нормаль смотрит к середине салона.
Shader "Posht/CarGlass"
{
    Properties
    {
        [MainColor] _BaseColor("Тонировка (a — плотность)", Color) = (0.10,0.16,0.16,0.20)
        [HideInInspector][MainTexture] _BaseMap("", 2D) = "white" {}
        _Smoothness("Гладкость", Range(0,1)) = 0.96
        [HideInInspector] _Metallic("", Range(0,1)) = 0
        [HideInInspector] _Cutoff("", Range(0,1)) = 0.5
        [HideInInspector] _Surface("", Float) = 1
        [HideInInspector] _BumpScale("", Float) = 1
        [HideInInspector] _Parallax("", Float) = 0
        [HideInInspector] _OcclusionStrength("", Float) = 1
    }
    SubShader
    {
        Tags { "RenderType" = "Transparent" "RenderPipeline" = "UniversalPipeline" "Queue" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Name "ForwardLit"
            Tags { "LightMode" = "UniversalForward" }
            Blend One OneMinusSrcAlpha
            ZWrite Off
            Cull Back
            HLSLPROGRAM
            #pragma target 3.5
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma multi_compile _ _MAIN_LIGHT_SHADOWS _MAIN_LIGHT_SHADOWS_CASCADE _MAIN_LIGHT_SHADOWS_SCREEN
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BLENDING
            #pragma multi_compile_fragment _ _REFLECTION_PROBE_BOX_PROJECTION
            #pragma multi_compile _ _CLUSTER_LIGHT_LOOP
            #pragma multi_compile_fog
            #pragma multi_compile_instancing
            #include "Packages/com.unity.render-pipelines.universal/Shaders/LitInput.hlsl"
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Lighting.hlsl"
            #include "PoshtCloudShadow.hlsl"

            struct A { float4 p : POSITION; float3 n : NORMAL; UNITY_VERTEX_INPUT_INSTANCE_ID };
            struct V2F { float4 cs : SV_POSITION; float3 ws : TEXCOORD0; half3 n : TEXCOORD1; half4 inFog : TEXCOORD2; UNITY_VERTEX_INPUT_INSTANCE_ID UNITY_VERTEX_OUTPUT_STEREO };

            V2F Vert(A i)
            {
                V2F o = (V2F)0;
                UNITY_SETUP_INSTANCE_ID(i); UNITY_TRANSFER_INSTANCE_ID(i, o); UNITY_INITIALIZE_VERTEX_OUTPUT_STEREO(o);
                o.ws = TransformObjectToWorld(i.p.xyz);
                o.cs = TransformWorldToHClip(o.ws);
                o.n = TransformObjectToWorldNormal(i.n);
                o.inFog = half4(dot(i.n, i.p.xyz) < 0 ? 1 : 0, ComputeFogFactor(o.cs.z), 0, 0);      // pivot части — середина салона
                return o;
            }

            half4 Frag(V2F i) : SV_Target
            {
                UNITY_SETUP_INSTANCE_ID(i);
                half3 N = normalize(i.n), view = GetWorldSpaceNormalizeViewDir(i.ws);
                half nv = saturate(dot(N, view)), inside = step(0.5h, i.inFog.x);
                half fr = 0.09h + 0.91h * Pow4(1.0h - nv) * (1.0h - nv);
                float2 uv = GetNormalizedScreenSpaceUV(i.cs);
                half3 env = GlossyEnvironmentReflection(reflect(-view, N), i.ws, 0.05h, 1.0h, uv);
                Light sun = GetMainLight(TransformWorldToShadowCoord(i.ws)); sun.color *= PoshtCloudShadow(i.ws);
                half nh = saturate(dot(N, SafeNormalize(sun.direction + view)));
                half3 glint = sun.color * (sun.shadowAttenuation * (pow(nh, 1800.0h) * 14.0h + pow(nh, 90.0h) * 0.12h) * step(0.0h, dot(N, sun.direction)));
                half refl = fr * lerp(1.0h, 0.25h, inside);
                half a = lerp(_BaseColor.a, 0.03h, inside);
                half3 tint = _BaseColor.rgb * (0.25h * SampleSH(N));
                half3 c = tint * a + env * refl + glint * (1.0h - inside);
                a = saturate(a + refl);
                c = lerp(c, unity_FogColor.rgb * a, 1.0h - saturate(ComputeFogIntensity(i.inFog.y)));
                return half4(c, a);
            }
            ENDHLSL
        }
    }
}
